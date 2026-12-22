"""Shared-host test stand (Issue #44): properties of the application-only Compose profile, the Caddy
site templates, the web image and the deploy script that keep the stand from touching the shared host
services or weakening the repository's deployment rules.

Pure text checks (standard library only): the properties under test are exact spellings (loopback
port bindings, the proxy targets, the synthetic-login guard), so the files are read as text.
"""
import importlib.util
import re
import subprocess
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
TEST = REPO / "infra" / "test"
COMPOSE = TEST / "compose.test.yaml"
SITE = TEST / "duovita-test.caddy"
WEB_CADDYFILE = TEST / "Caddyfile.web"
DEPLOY = REPO / "scripts" / "ops" / "deploy-test.sh"
DOCKERFILE = REPO / "apps" / "landing" / "Dockerfile"
SERVICES = ("migrate", "api", "worker", "web")

_spec = importlib.util.spec_from_file_location("_bash", Path(__file__).resolve().parent / "_bash.py")
_bash = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_bash)


def read(path):
    """Text as committed: a Windows checkout with core.autocrlf=true hands out CRLF working copies."""
    return path.read_text(encoding="utf-8").replace("\r\n", "\n")


def service_bodies(text):
    """Mapping service name -> body lines for the `services:` section of the Compose file."""
    lines = text.split("services:\n", 1)[1].split("\nvolumes:\n", 1)[0].splitlines()
    bodies, current = {}, None
    for line in lines:
        match = re.match(r"^  ([a-z][a-z0-9-]*):\s*$", line)
        if match:
            current = match.group(1)
            bodies[current] = []
        elif current is not None:
            bodies[current].append(line)
    return {name: "\n".join(body) for name, body in bodies.items()}


class SharedHostTestStandTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.compose = read(COMPOSE)
        cls.site = read(SITE)
        cls.web = read(WEB_CADDYFILE)
        cls.deploy = read(DEPLOY)
        cls.dockerfile = read(DOCKERFILE)

    def test_compose_runs_the_application_services_only(self):
        self.assertEqual(tuple(service_bodies(self.compose)), SERVICES)
        for forbidden in ("postgres:", "caddy:", "nginx:", "traefik:", "network_mode", "privileged"):
            self.assertNotIn(forbidden, self.compose)
        # No explicit networks: the project's default network provides service DNS, as the shared-host
        # guide prescribes (no joining of other projects' networks).
        self.assertNotRegex(self.compose, r"(?m)^\s*networks:\s*$")

    def test_every_published_port_is_loopback_only_and_port_8080_is_the_api_default(self):
        published = re.findall(r'(?m)^\s*-\s*"([^"]+):\d+"\s*$', self.compose)
        self.assertEqual(sorted(published), ["127.0.0.1:${API_PORT:?Set API_PORT to a free loopback port}",
                                             "127.0.0.1:${APP_PORT:?Set APP_PORT to a free loopback port}"])
        for port in (":80:", ":443:", ":5432", "0.0.0.0:"):
            self.assertNotIn(port, self.compose)

    def test_database_is_the_host_postgresql_through_host_docker_internal(self):
        self.assertIn("Host=host.docker.internal;Port=5432;Database=${DB_NAME:?Set DB_NAME}", self.compose)
        bodies = service_bodies(self.compose)
        for name in ("migrate", "api", "worker"):
            self.assertIn('"host.docker.internal:host-gateway"', bodies[name], name)
        self.assertNotIn("host.docker.internal", bodies["web"])

    def test_api_keeps_the_production_host_filter_and_guarded_test_stand_safety_values(self):
        api = service_bodies(self.compose)["api"]
        self.assertIn("AllowedHosts: ${DUOVITA_DOMAIN:?Set DUOVITA_DOMAIN}", api)
        self.assertNotIn('AllowedHosts: "*"', self.compose)
        self.assertIn("Auth__AllowSyntheticAuth: ${AUTH_ALLOW_SYNTHETIC_AUTH:-false}", api)
        self.assertIn("Auth__AllowSyntheticAdminAuth: ${AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH:-false}", api)
        self.assertIn('ApiRateLimit__PermitLimit: "${API_RATE_LIMIT_PERMIT_LIMIT:-30}"', api)
        self.assertIn('ApiRateLimit__WindowSeconds: "${API_RATE_LIMIT_WINDOW_SECONDS:-10}"', api)
        self.assertIn("ASPNETCORE_ENVIRONMENT: Production", api)
        for name in SERVICES:
            for hardening in ("read_only: true", "no-new-privileges:true", "- ALL"):
                self.assertIn(hardening, service_bodies(self.compose)[name], f"{name} lacks {hardening}")
            self.assertRegex(service_bodies(self.compose)[name], r"memory: \d+M")

    def test_images_are_immutable_references_and_never_pulled(self):
        for var in ("API_IMAGE", "WORKER_IMAGE", "MIGRATIONS_IMAGE", "WEB_IMAGE"):
            self.assertRegex(self.compose, r"\$\{" + var + r":\?Set " + var + r" to an immutable tag or digest \(no latest\)\}")
        self.assertEqual(self.compose.count("pull_policy: never"), len(SERVICES))

    def test_host_caddy_site_proxies_api_paths_to_the_api_port_and_everything_else_to_web(self):
        self.assertIn("{$DUOVITA_TEST_DOMAIN} {", self.site)
        proxies = re.findall(r"reverse_proxy 127\.0\.0\.1:\{(\$[A-Z_]+)\}", self.site)
        self.assertEqual(proxies, ["$DUOVITA_TEST_API_PORT"] * 3 + ["$DUOVITA_TEST_PORT"])
        for path in ("/health", "/api/*", "/hubs/*"):
            self.assertRegex(self.site, r"handle " + re.escape(path) + r" \{\s+reverse_proxy 127\.0\.0\.1:\{\$DUOVITA_TEST_API_PORT\}")
        self.assertNotIn("tls ", self.site)  # automatic TLS from the shared Caddy, no manual certificates
        self.assertNotIn("import ", self.site)
        self.assertNotIn("@Server", self.site)
        self.assertIn("\t-Server", self.site)

    def test_web_caddyfile_is_static_only_and_serves_the_client_like_the_dev_caddyfile(self):
        for forbidden in ("reverse_proxy", "/openapi", "/swagger"):
            self.assertNotIn(forbidden, self.web)
        block = re.compile(r"  redir /app /app/ 308\n  handle_path /app/\* \{\n(?:    .*\n)+?  \}\n")
        dev = read(REPO / "infra" / "Caddyfile")
        self.assertEqual(block.findall(self.web), block.findall(dev))
        self.assertIn("try_files {path} {path}/ /index.html", self.web)
        self.assertIn("root * /srv-app", self.web)
        self.assertIn("root * /srv", self.web)
        self.assertIn("handle_errors {", self.web)

    def test_web_image_builds_the_client_under_the_app_base_and_ships_it(self):
        self.assertIn("RUN VITE_BASE_PATH=/app/ pnpm --filter @duovita/client build", self.dockerfile)
        self.assertIn("--filter @duovita/landing... --filter @duovita/client...", self.dockerfile)
        self.assertIn("COPY apps/client/ apps/client/", self.dockerfile)
        self.assertIn("--from=build --chown=10001:10001 /source/apps/client/dist /srv-app", self.dockerfile)
        self.assertIn("/source/apps/landing/dist /srv", self.dockerfile)

    def test_deploy_script_keeps_the_repository_guards(self):
        for required in (
            'fail "refusing to deploy: set APPROVAL=yes only after explicit human approval"',
            "SYNTHETIC_AUTH_APPROVED=yes", "SYNTHETIC_AUTH_APPROVAL_REF",
            "sha256sum --quiet -c SHA256SUMS", "images_lock_check.py",
            "127.0.0.1:$API_PORT", "127.0.0.1:$APP_PORT", "--resolve",
            "is tracked by Git", "WEB_CADDYFILE not found",
            # Security review (Issue #44): canonical synthetic flag, env-file allow-list, project/domain
            # validation, role-bound image references, lock revision equals the checkout revision.
            "tr -d '[:space:]'", "export AUTH_ALLOW_SYNTHETIC_AUTH=\"$synthetic\"",
            "is not a stand variable", "^duovita-test(-[a-z0-9]+)?$",
            "must reference the $repo image", "images.lock.json was exported from",
            'if cfg.get("name") != project', 'if set(services) != expected',
            "AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH must remain false", "ApiRateLimit__PermitLimit differs",
            "public admin login must return 403", "low-volume rate limit did not return 429",
            "API rate limit did not recover after its window", "exact source revision",
            # Code review (Issue #44): unknown arguments, a dirty checkout and the public OpenAPI probe.
            "unknown argument", "modified or untracked files under infra/test or scripts/ops",
            "OpenAPI must not be exposed through the public web front", '|| on_failure "compose up did not bring the stand up"',
            # Acceptance (Issue #44, A-1): the loopback API gate must send the stand's Host header.
            'health_check "API readiness" "$api/api/health/ready" -H "Host: $DUOVITA_DOMAIN"',
        ):
            self.assertIn(required, self.deploy, required)
        # No way to switch TLS verification off (covers `curl -k`, `-ksS`, `--insecure`).
        self.assertNotRegex(self.deploy, r"(?m)(^|\s)-k[A-Za-z]*(\s|$)")
        self.assertNotIn("--insecure", self.deploy)
        # The image identity rule lives in the lock tool the script runs right before `compose up`.
        lock_check = (REPO / "scripts" / "ops" / "images_lock_check.py").read_text(encoding="utf-8")
        self.assertIn("refusing to deploy a different image", lock_check)
        self.assertIn('python3 "$LOCK_CHECK" "$IMAGES_DIR/images.lock.json"', self.deploy)
        for forbidden in ("/etc/caddy", "systemctl", "ufw", "pg_hba", "listen_addresses", "down -v", "CREATE ROLE",
                          "CREATE DATABASE", "--insecure", " -k ", "docker rm", "docker rmi"):
            self.assertNotIn(forbidden, self.deploy, forbidden)

    def test_deploy_script_is_valid_bash(self):
        bash = _bash.working_bash()
        if not bash:
            self.skipTest("no working bash is installed")
        result = subprocess.run([bash, "-n", str(DEPLOY)], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_readme_documents_the_stand_and_the_amended_login_rule(self):
        readme = read(REPO / "infra" / "README.md")
        self.assertIn("## Shared-host test stand", readme)
        self.assertIn("scripts/ops/deploy-test.sh", readme)
        self.assertIn("SYNTHETIC_AUTH_APPROVED=yes", readme)
        self.assertIn("infra/test/compose.test.yaml", readme)
        # The host guide forbids sourcing /etc/caddy/env in a shell (it expands `$` in values): the
        # documented validation must load it the way the service does.
        self.assertIn("systemd-run --wait --pipe --quiet -p EnvironmentFile=/etc/caddy/env caddy validate", readme)
        self.assertNotIn("set -a; . /etc/caddy/env", readme)
        self.assertNotIn("set -a; . /etc/caddy/env", self.site)
        example = read(TEST / "env.test.example")
        self.assertIn("AUTH_ALLOW_SYNTHETIC_AUTH=false", example)
        self.assertIn("SYNTHETIC_AUTH_APPROVAL_REF=", example)
        self.assertIn("AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH=false", example)
        self.assertIn("API_RATE_LIMIT_PERMIT_LIMIT=30", example)
        self.assertIn("API_RATE_LIMIT_WINDOW_SECONDS=10", example)
        self.assertIn("**Updates and rollback.**", readme)
        self.assertIn("public admin login returns 403", readme)
        self.assertIn("429 with `Retry-After`", readme)
        # Compose resolves a relative bind-mount source against the Compose file directory (infra/test/):
        # ./infra/test/Caddyfile.web would become infra/test/infra/test/Caddyfile.web (an empty directory).
        self.assertIn("WEB_CADDYFILE=./Caddyfile.web", example)
        self.assertNotIn("WEB_CADDYFILE=./infra/test/", example)


if __name__ == "__main__":
    unittest.main()