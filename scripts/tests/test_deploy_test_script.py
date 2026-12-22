"""scripts/ops/deploy-test.sh driven end to end against fake docker, curl and lock-check tools.

test_shared_host_test_stand.py pins spellings; these tests pin BEHAVIOUR: what the script refuses
before touching Compose, in which order it calls the tools, what reaches the lock check, that the
public checks use strict TLS, and that the image export must match the checkout. The fake tools
record their argv to a log file and answer what the script expects, so no Docker daemon, network or
container is involved. ``DEPLOY_TEST_SCRIPT=<path>`` points the tests at a copy (mutation probes).
"""
import importlib.util
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
DEPLOY = Path(os.environ.get("DEPLOY_TEST_SCRIPT", REPO / "scripts" / "ops" / "deploy-test.sh"))
COMPOSE_FILE = REPO / "infra" / "test" / "compose.test.yaml"
TEMPLATE = REPO / "infra" / "test" / "env.test.example"

_spec = importlib.util.spec_from_file_location("_bash", HERE / "_bash.py")
_bash = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_bash)

# Every fake tool is a Python script behind a `#!/bin/sh` shim that runs the interpreter executing the
# tests, so the same files work under Git Bash on Windows and on the Linux CI runner.
SHIM = '#!/bin/sh\nexec "{python}" "{script}" "$@"\n'
PYTHON3_SHIM = '#!/bin/sh\nexec "{python}" "$@"\n'
NOOP_SLEEP_SHIM = '#!/bin/sh\nexit 0\n'

FAKE_DOCKER = '''
import json, os, sys
args = sys.argv[1:]
with open(os.environ["FAKE_LOG"], "a", encoding="utf-8") as log:
	log.write("DOCKER\\t" + json.dumps(args) + "\\n")
if "version" in args:
	sys.exit(0)
if "config" in args and "json" in args:
	services = {
		"migrate": {},
		"api": {"environment": {"AllowedHosts": os.environ.get("DUOVITA_DOMAIN"),
								"Auth__AllowSyntheticAuth": os.environ.get("AUTH_ALLOW_SYNTHETIC_AUTH", "false"),
								"Auth__AllowSyntheticAdminAuth": os.environ.get("AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH", "false"),
								"ApiRateLimit__PermitLimit": os.environ.get("API_RATE_LIMIT_PERMIT_LIMIT"),
								"ApiRateLimit__WindowSeconds": os.environ.get("API_RATE_LIMIT_WINDOW_SECONDS")},
				"ports": [{"host_ip": "127.0.0.1", "published": "8085", "target": 8080}]},
		"worker": {},
		"web": {"ports": [{"host_ip": "127.0.0.1", "published": "8084", "target": 80}]},
	}
	print(json.dumps({"name": os.environ.get("DUOVITA_PROJECT"), "services": services}))
	sys.exit(0)
if "config" in args or "logs" in args:
	sys.exit(0)
if "up" in args:
	sys.exit(int(os.environ.get("FAKE_UP_EXIT", "0")))
if "ps" in args:
	print(("fakeid-" + args[-1]) if "-q" in args else "")
	sys.exit(0)
if "inspect" in args:
	print("healthy")
sys.exit(0)
'''

FAKE_CURL = '''
import json, os, sys
from pathlib import Path
from urllib.parse import urlsplit
args = sys.argv[1:]
with open(os.environ["FAKE_LOG"], "a", encoding="utf-8") as log:
	log.write("CURL\\t" + json.dumps(args) + "\\n")
url = urlsplit(args[-1])
headers = [args[i + 1] for i, arg in enumerate(args) if arg == "-H"]
host_values = [h.split(":", 1)[1].strip().lower() for h in headers if h.lower().startswith("host:")]
host = host_values[-1] if host_values else None
# Model the API's host filtering (AllowedHosts = the stand domain).
if url.hostname == "127.0.0.1" and url.port == int(os.environ.get("API_PORT", "8085")) \
		and host != os.environ.get("DUOVITA_DOMAIN", "").lower():
	status = 400
else:
	data = args[args.index("--data") + 1] if "--data" in args else ""
	state_file = Path(os.environ["FAKE_RATE_STATE"])
	if url.path == "/api/auth/login" and '\"admin\"' in data:
		status = 403
	elif url.path == "/api/auth/login":
		status = 204
	elif url.path == "/api/catalog":
		count = int(state_file.read_text(encoding="utf-8")) if state_file.exists() else 0
		limit = int(os.environ["API_RATE_LIMIT_PERMIT_LIMIT"])
		if count >= limit:
			status = 429
			state_file.write_text("0", encoding="utf-8")
		else:
			status = 200
			state_file.write_text(str(count + 1), encoding="utf-8")
	elif "openapi" in url.path:
		status = 404
	else:
		status = 200
if status == 429 and "-D" in args:
	Path(args[args.index("-D") + 1]).write_text("HTTP/1.1 429 Too Many Requests\\r\\nRetry-After: 1\\r\\n\\r\\n", encoding="utf-8")
if "-o" in args and args[args.index("-o") + 1] != "/dev/null":
	Path(args[args.index("-o") + 1]).write_text("problem" if status >= 400 else "{}", encoding="utf-8")
if "-w" in args:
	print(status)
elif "-f" not in args and "-fS" not in args and "-fsS" not in args:
	print("{}")
else:
	print("404" if status == 404 else '<div id="root"></div>')
if status >= 400 and any(arg in ("-f", "-fS", "-fsS") for arg in args):
	sys.exit(22)
'''

FAKE_LOCK_CHECK = '''
import json, os, sys
with open(os.environ["FAKE_LOG"], "a", encoding="utf-8") as log:
	log.write("LOCKCHECK\\t" + json.dumps(sys.argv[1:]) + "\\n")
sys.exit(int(os.environ.get("FAKE_LOCK_EXIT", "0")))
'''

# The documented env file without its comment lines (every key is a stand variable).
ENV_TEXT = "\n".join(line for line in TEMPLATE.read_text(encoding="utf-8").replace("\r\n", "\n").splitlines()
					 if line.strip() and not line.startswith("#")) + "\n"
LOCKED = ["API_IMAGE=duovita-api:000000000000", "WORKER_IMAGE=duovita-worker:000000000000",
		  "MIGRATIONS_IMAGE=duovita-migrations:000000000000", "WEB_IMAGE=duovita-landing:000000000000"]


def write_shim(directory, name, text):
	shim = directory / name
	shim.write_text(text, encoding="utf-8", newline="\n")
	if os.name != "nt":
		shim.chmod(0o755)
	return shim


class DeployTestScriptTests(unittest.TestCase):
	"""Runs the real script with fake tools; nothing is started and no network is used."""

	def setUp(self):
		self.bash = _bash.working_bash()
		if not self.bash:
			self.skipTest("no working bash is installed")
		self.tmp = Path(tempfile.mkdtemp(prefix="duovita-deploy-test-"))
		self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
		self.log = self.tmp / "calls.log"
		self.images = self.tmp / "images"
		self.images.mkdir()
		tools = self.tmp / "bin"
		tools.mkdir()
		for name, source in (("docker", FAKE_DOCKER), ("curl", FAKE_CURL)):
			script = self.tmp / f"fake_{name}.py"
			script.write_text(source, encoding="utf-8", newline="\n")
			write_shim(tools, name, SHIM.format(python=sys.executable, script=script.as_posix()))
		self.lock_check = self.tmp / "fake_lock_check.py"
		self.lock_check.write_text(FAKE_LOCK_CHECK, encoding="utf-8", newline="\n")
		write_shim(tools, "python3", PYTHON3_SHIM.format(python=sys.executable))
		write_shim(tools, "sleep", NOOP_SLEEP_SHIM)
		self.rate_state = self.tmp / "rate-state"
		self.rate_state.write_text("0", encoding="utf-8")
		self.env_file = self.tmp / "deploy.env"
		self.env_file.write_text(ENV_TEXT, encoding="utf-8", newline="\n")
		# A copy of the deployed configuration files: the script locates the Git repository from the
		# Compose file's directory upwards, so the tests never touch the real checkout's Git state.
		self.compose_file = self.make_checkout(self.tmp / "checkout")
		excluded = ("APPROVAL", "ENV_FILE", "COMPOSE_FILE", "IMAGES_DIR", "LOAD_IMAGES", "CHECK_PUBLIC", "LOCK_CHECK",
					"FAKE_LOG", "FAKE_LOCK_EXIT", "FAKE_UP_EXIT", "SYNTHETIC_AUTH_APPROVED")
		self.base_env = {k: v for k, v in os.environ.items() if k not in excluded}
		# The fake tools come first; then the directory of the bash in use (its dirname/seq/sleep helpers on
		# Windows), so the launcher-independent PATH order is fully controlled here.
		self.base_env["PATH"] = os.pathsep.join([str(tools), str(Path(self.bash).parent), self.base_env.get("PATH", "")])
		self.base_env["FAKE_RATE_STATE"] = self.rate_state.as_posix()

	def make_checkout(self, root):
		"""Copy of the two files the script reads from a checkout (compose file and web Caddyfile)."""
		target = root / "infra" / "test"
		target.mkdir(parents=True)
		for name in ("compose.test.yaml", "Caddyfile.web"):
			shutil.copyfile(REPO / "infra" / "test" / name, target / name)
		return target / "compose.test.yaml"

	def write_lock(self, revision="0" * 40):
		(self.images / "images.lock.json").write_text(
			json.dumps({"sourceRevision": revision, "images": []}), encoding="utf-8")

	def run_deploy(self, approval=None, check_public="no", extra_env=None, args=(), cwd=None, env_text=None,
				   compose_file=None):
		if env_text is not None:
			self.env_file.write_text(env_text, encoding="utf-8", newline="\n")
		env = dict(self.base_env)
		if approval is not None:
			env["APPROVAL"] = approval
		env.update({"ENV_FILE": self.env_file.as_posix(), "COMPOSE_FILE": (compose_file or self.compose_file).as_posix(),
					"IMAGES_DIR": self.images.as_posix(), "LOCK_CHECK": self.lock_check.as_posix(),
					"CHECK_PUBLIC": check_public, "FAKE_LOG": self.log.as_posix()})
		env.update(extra_env or {})
		self.log.write_text("", encoding="utf-8")
		self.rate_state.write_text("0", encoding="utf-8")
		return subprocess.run([self.bash, DEPLOY.as_posix(), *args], cwd=str(cwd or self.tmp), env=env,
							  capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)

	def entries(self):
		"""All recorded tool calls as (kind, argv) in execution order."""
		found = []
		for line in self.log.read_text(encoding="utf-8").splitlines():
			kind, _, payload = line.partition("\t")
			found.append((kind, json.loads(payload)))
		return found

	def calls(self, kind):
		return [argv for k, argv in self.entries() if k == kind]

	def docker_call(self, flag):
		for argv in self.calls("DOCKER"):
			if flag in argv:
				return argv
		self.fail(f"docker was never called with {flag!r}: {self.calls('DOCKER')}")

	def assert_no_insecure_curl(self):
		for argv in self.calls("CURL"):
			for arg in argv:
				self.assertIsNone(re.fullmatch(r"-[A-Za-z]*k[A-Za-z]*", arg), argv)
				self.assertNotEqual(arg, "--insecure", argv)

	def assert_nothing_started(self):
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a or "load" in a or "tag" in a], self.calls("DOCKER"))
		self.assertFalse([a for a in self.calls("CURL")], self.calls("CURL"))

	def git_repo(self):
		"""A committed checkout under TEMP: returns (root, HEAD, compose file inside it)."""
		repo = self.tmp / "repo"
		repo.mkdir()
		compose_file = self.make_checkout(repo)
		git = lambda *a: subprocess.run(["git", "-C", str(repo), *a], check=True, capture_output=True, text=True)
		git("init", "-q")
		git("add", "-A")
		git("-c", "user.email=t@example.com", "-c", "user.name=t", "commit", "-q", "-m", "init")
		head = subprocess.run(["git", "-C", str(repo), "rev-parse", "HEAD"], check=True, capture_output=True,
							  text=True).stdout.strip()
		return repo, head, compose_file

	# --- the approved deploy ---------------------------------------------------------------

	def test_full_deploy_calls_the_tools_in_order_and_starts_only_after_the_lock_check(self):
		self.write_lock()
		result = self.run_deploy(approval="yes")
		self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
		self.assertIn("TEST STAND PASS", result.stdout)
		self.assertIn("WARNING: not a Git checkout; the clean-checkout and lock-revision checks are skipped", result.stderr)
		docker = self.calls("DOCKER")
		self.assertEqual(docker[0], ["compose", "version"])
		up = self.docker_call("up")
		for flag in ("up", "-d", "--wait", "--wait-timeout", "240", "--remove-orphans"):
			self.assertIn(flag, up)
		self.assertFalse([a for a in docker if "load" in a or "tag" in a], "LOAD_IMAGES=no must not load or tag")
		order = self.entries()
		lock_at = next(i for i, (k, _) in enumerate(order) if k == "LOCKCHECK")
		up_at = next(i for i, (k, a) in enumerate(order) if k == "DOCKER" and "up" in a)
		config_at = next(i for i, (k, a) in enumerate(order) if k == "DOCKER" and "config" in a)
		self.assertLess(config_at, lock_at)
		self.assertLess(lock_at, up_at)
		lock = self.calls("LOCKCHECK")[0]
		self.assertEqual(lock[0], (self.images / "images.lock.json").as_posix())
		self.assertEqual(lock[1:], LOCKED)
		urls = [a[-1] for a in self.calls("CURL")]
		for url in ("http://127.0.0.1:8085/api/health/ready", "http://127.0.0.1:8084/", "http://127.0.0.1:8084/app/",
					"http://127.0.0.1:8084/app/some/route", "http://127.0.0.1:8084/openapi/v1/generated.json"):
			self.assertIn(url, urls)
		# The loopback API gate carries the stand's Host header: the API answers any other Host with 400.
		api_calls = [a for a in self.calls("CURL") if a[-1] == "http://127.0.0.1:8085/api/health/ready"]
		self.assertEqual(len(api_calls), 1, api_calls)
		self.assertIn("-H", api_calls[0])
		self.assertEqual(api_calls[0][api_calls[0].index("-H") + 1], "Host: test.example.com")
		self.assert_no_insecure_curl()

	def test_public_check_uses_strict_tls_and_verifies_admin_and_rate_limit_safety(self):
		self.write_lock()
		result = self.run_deploy(approval="yes", check_public="yes")
		self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
		public = [a for a in self.calls("CURL") if "--resolve" in a]
		self.assertTrue(public, self.calls("CURL"))
		for argv in public:
			self.assertEqual(argv[argv.index("--resolve") + 1], "test.example.com:443:127.0.0.1")
		urls = [a[-1] for a in public]
		for url in ("https://test.example.com/api/health/ready", "https://test.example.com/",
					"https://test.example.com/app/", "https://test.example.com/openapi/v1/generated.json",
					"https://test.example.com/api/auth/login", "https://test.example.com/api/catalog"):
			self.assertIn(url, urls)
		admin = next(a for a in public if a[-1].endswith("/api/auth/login") and '"admin"' in a[a.index("--data") + 1])
		self.assertIn("--data", admin)
		self.assertGreaterEqual(sum(a[-1].endswith("/api/catalog") for a in public), 7)
		self.assertIn("public synthetic admin login: HTTP 403", result.stdout)
		self.assertIn("public API rate limit: HTTP 429", result.stdout)
		self.assertIn("public API rate-limit recovery: HTTP 200", result.stdout)
		self.assert_no_insecure_curl()

	def test_check_only_verifies_the_candidate_and_health_without_starting_anything(self):
		self.write_lock()
		result = self.run_deploy(approval="yes", args=["--check"])
		self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
		self.assertIn("TEST STAND PASS", result.stdout)
		self.assertIn("exact source revision", result.stdout)
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a or "load" in a or "tag" in a])
		self.assertEqual(len(self.calls("LOCKCHECK")), 1)
		self.assertTrue(self.calls("CURL"))

	def test_lock_check_failure_stops_before_compose_up(self):
		self.write_lock()
		result = self.run_deploy(approval="yes", extra_env={"FAKE_LOCK_EXIT": "1"})
		self.assertEqual(result.returncode, 1)
		self.assertIn("not the ones the CI exported", result.stderr)
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a])
		self.assertEqual(len(self.calls("LOCKCHECK")), 1)

	def test_failed_compose_up_prints_the_compose_state_and_logs(self):
		self.write_lock()
		result = self.run_deploy(approval="yes", extra_env={"FAKE_UP_EXIT": "1"})
		self.assertEqual(result.returncode, 1)
		self.assertIn("compose up did not bring the stand up", result.stderr)
		docker = self.calls("DOCKER")
		up_at = next(i for i, a in enumerate(docker) if "up" in a)
		self.assertTrue(any("ps" in a for a in docker[up_at + 1:]), docker)
		self.assertTrue(any("logs" in a for a in docker[up_at + 1:]), docker)
		self.assertFalse([a for a in docker[up_at + 1:] if "inspect" in a], "no health polling after a failed up")

	# --- refusals before anything is touched ------------------------------------------------

	def test_refuses_without_approval(self):
		self.write_lock()
		result = self.run_deploy(approval=None)
		self.assertEqual(result.returncode, 1)
		self.assertIn("refusing to deploy", result.stderr)
		self.assert_nothing_started()

	def test_refuses_the_synthetic_login_without_the_operator_approval(self):
		self.write_lock()
		for value in ("true", '" true"', "TRUE", " True "):
			result = self.run_deploy(approval="yes", env_text=ENV_TEXT.replace(
				"AUTH_ALLOW_SYNTHETIC_AUTH=false", f"AUTH_ALLOW_SYNTHETIC_AUTH={value}"))
			self.assertEqual(result.returncode, 1, value)
			self.assertIn("needs SYNTHETIC_AUTH_APPROVED=yes", result.stderr, value)
			self.assert_nothing_started()

	def test_synthetic_login_with_the_full_approval_passes_the_canonical_value(self):
		self.write_lock()
		env_text = ENV_TEXT.replace("AUTH_ALLOW_SYNTHETIC_AUTH=false", 'AUTH_ALLOW_SYNTHETIC_AUTH=" True "') \
						   .replace("SYNTHETIC_AUTH_APPROVAL_REF=", "SYNTHETIC_AUTH_APPROVAL_REF=owner decision, issue 44")
		result = self.run_deploy(approval="yes", env_text=env_text, extra_env={"SYNTHETIC_AUTH_APPROVED": "yes"})
		self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
		self.assertIn("effective Auth__AllowSyntheticAuth=true", result.stdout)

	def test_refuses_public_synthetic_admin_and_non_positive_rate_limits(self):
		self.write_lock()
		for old, new, message in (
			("AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH=false", "AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH=true", "must remain false"),
			("API_RATE_LIMIT_PERMIT_LIMIT=30", "API_RATE_LIMIT_PERMIT_LIMIT=0", "must be a positive integer"),
			("API_RATE_LIMIT_WINDOW_SECONDS=10", "API_RATE_LIMIT_WINDOW_SECONDS=-1", "must be a positive integer"),
		):
			result = self.run_deploy(approval="yes", env_text=ENV_TEXT.replace(old, new))
			self.assertEqual(result.returncode, 1, new)
			self.assertIn(message, result.stderr, new)
			self.assert_nothing_started()

	def test_refuses_keys_that_are_not_stand_variables(self):
		self.write_lock()
		for key in ("LOCK_CHECK=/tmp/evil.py", "PATH=/tmp", "DOCKER_HOST=tcp://x", "APPROVAL=yes"):
			result = self.run_deploy(approval="yes", env_text=ENV_TEXT + key + "\n")
			self.assertEqual(result.returncode, 1, key)
			self.assertRegex(result.stderr, r"is (an operator variable|not a stand variable)", key)
			self.assert_nothing_started()

	def test_refuses_a_project_name_or_domain_that_could_reach_another_project(self):
		self.write_lock()
		for key, value in (("DUOVITA_PROJECT", "other-site"), ("DUOVITA_PROJECT", "duovita"),
						   ("DUOVITA_DOMAIN", "*"), ("DUOVITA_DOMAIN", "a;b")):
			env_text = "\n".join(f"{key}={value}" if line.startswith(key + "=") else line
								 for line in ENV_TEXT.splitlines()) + "\n"
			result = self.run_deploy(approval="yes", env_text=env_text)
			self.assertEqual(result.returncode, 1, f"{key}={value}")
			self.assertIn(key, result.stderr)
			self.assert_nothing_started()

	def test_refuses_an_image_reference_of_another_role(self):
		self.write_lock()
		env_text = ENV_TEXT.replace("API_IMAGE=duovita-api:000000000000", "API_IMAGE=duovita-landing:000000000000")
		result = self.run_deploy(approval="yes", env_text=env_text)
		self.assertEqual(result.returncode, 1)
		self.assertIn("API_IMAGE must reference the duovita-api image", result.stderr)
		self.assert_nothing_started()

	def test_refuses_unknown_arguments(self):
		self.write_lock()
		for args in (["--check", "extra"], ["--dry-run"], ["deploy"]):
			result = self.run_deploy(approval="yes", args=args)
			self.assertEqual(result.returncode, 1, args)
			self.assertIn("unknown argument", result.stderr, args)
			self.assertEqual(self.calls("DOCKER"), [], args)

	# --- the export must belong to the deployed revision ------------------------------------

	def test_image_export_must_match_the_checkout_revision(self):
		repo, head, compose_file = self.git_repo()
		self.write_lock("f" * 40)
		result = self.run_deploy(approval="yes", cwd=repo, compose_file=compose_file)
		self.assertEqual(result.returncode, 1)
		self.assertIn("images.lock.json was exported from", result.stderr)
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a])
		self.write_lock(head)
		result = self.run_deploy(approval="yes", cwd=repo, compose_file=compose_file)
		self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

	def test_check_only_refuses_an_image_export_from_another_revision(self):
		repo, _, compose_file = self.git_repo()
		self.write_lock("f" * 40)
		result = self.run_deploy(approval=None, args=["--check"], cwd=repo, compose_file=compose_file)
		self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
		self.assertIn("images.lock.json was exported from", result.stderr)
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a])

	def test_refuses_a_dirty_checkout_of_the_deployed_configuration(self):
		repo, head, compose_file = self.git_repo()
		self.write_lock(head)
		(repo / "infra" / "test" / "compose.test.yaml").write_text("services: {}\n", encoding="utf-8")
		result = self.run_deploy(approval="yes", cwd=repo, compose_file=compose_file)
		self.assertEqual(result.returncode, 1)
		self.assertIn("modified or untracked files under infra/test or scripts/ops", result.stderr)
		self.assertIn("infra/test/compose.test.yaml", result.stderr)
		self.assertNotIn("\\n", result.stderr)
		self.assert_nothing_started()

	def test_dirty_checkout_is_detected_from_any_directory(self):
		# The repository is located from the Compose file's directory, not from the CWD.
		repo, head, compose_file = self.git_repo()
		self.write_lock(head)
		(repo / "infra" / "test" / "junk.yaml").write_text("services: {}\n", encoding="utf-8")
		result = self.run_deploy(approval="yes", cwd=self.tmp, compose_file=compose_file)
		self.assertEqual(result.returncode, 1)
		self.assertIn("modified or untracked files under infra/test or scripts/ops", result.stderr)
		self.assert_nothing_started()

	def test_unreadable_lock_is_an_error_not_a_traceback(self):
		repo, head, compose_file = self.git_repo()
		(self.images / "images.lock.json").write_text("{not json", encoding="utf-8")
		result = self.run_deploy(approval="yes", cwd=repo, compose_file=compose_file)
		self.assertEqual(result.returncode, 1)
		self.assertIn("ERROR: cannot read", result.stderr)
		self.assertIn("(not valid JSON)", result.stderr)
		self.assertNotIn("Traceback", result.stderr)
		self.assertFalse([a for a in self.calls("DOCKER") if "up" in a])

	def test_refuses_a_checkout_that_git_cannot_read(self):
		# A .git that exists but cannot be read must not silently skip the committed-state and revision
		# checks - wherever the script is invoked from inside that checkout.
		broken = self.tmp / "broken-checkout"
		compose_file = self.make_checkout(broken)
		(broken / ".git").mkdir()
		(broken / ".git" / "HEAD").write_text("garbage\n", encoding="utf-8")
		(broken / "scripts" / "ops").mkdir(parents=True)
		self.write_lock("f" * 40)
		for cwd in (broken, broken / "scripts" / "ops"):
			result = self.run_deploy(approval="yes", cwd=cwd, compose_file=compose_file)
			self.assertEqual(result.returncode, 1, cwd)
			self.assertIn("but Git cannot read it", result.stderr, cwd)
			self.assert_nothing_started()


if __name__ == "__main__":
	unittest.main()
