"""Offline policy checks for .github/dependabot.yml (Issue #34); no network, no GitHub, no PyYAML.

The suite must run with the plain uv-managed Python 3.12 used for every other script check, so the
configuration is read by a small block-style YAML reader instead of PyYAML. The reader supports only what
this file uses (comments, nested mappings, sequences of mappings/scalars, quoted scalars) and raises on
anything else, so a syntax it does not understand fails the test instead of passing silently. The
SchemaStore schema is validated only when DEPENDABOT_SCHEMA points to a downloaded copy, because a
downloaded artefact must not become a dependency of the suite.
"""
import json
import os
import re
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
CONFIG = REPO / ".github" / "dependabot.yml"
GROUP_ID = re.compile(r"^[A-Za-z][A-Za-z0-9|_\-]*[A-Za-z]$|^[A-Za-z]$")
PINNED_DIRECTORIES = {
    "github-actions": {"/"},
    "npm": {"/"},
    "nuget": {"/"},
    "docker": {"/src/DuoVita.Api", "/src/DuoVita.Worker", "/src/DuoVita.Migrations", "/apps/landing", "/infra/caddy"},
    "docker-compose": {"/"},
}
LIMITS = {"github-actions": 3, "npm": 4, "nuget": 5, "docker": 3, "docker-compose": 1}
SECURITY_ECOSYSTEMS = {"github-actions", "npm", "nuget"}  # Docker/Compose have no Dependabot security updates
MAJOR_ONLY = [{"dependency-name": "*", "update-types": ["version-update:semver-major"]}]


def split_key(text):
    """Split `key: value` at the first colon followed by a space or the end (values may contain colons)."""
    match = re.match(r'^([^:]+?):(?:\s+(.*))?$', text)
    if not match:
        raise ValueError(f"not a key/value line: {text!r}")
    return match.group(1).strip(), (match.group(2) or "").strip()


def scalar(text):
    """Quoted strings stay strings; a plain token is returned as int when it is a decimal integer."""
    if text.startswith('"') and text.endswith('"') and len(text) >= 2:
        return text[1:-1]
    if text and not set(text) & set("{}[]&*!|>'\"%@`#,"):
        return int(text) if re.fullmatch(r"-?\d+", text) else text
    raise ValueError(f"unsupported scalar: {text!r}")


def strip_comment(raw):
    """Drop a trailing `# comment`; a `#` inside a quoted scalar (for example `"a # b"`) is kept."""
    quoted = False
    for index, char in enumerate(raw):
        if char == '"':
            quoted = not quoted
        elif char == "#" and not quoted and (index == 0 or raw[index - 1] in " \t"):
            return raw[:index]
    return raw


def parse(text):
    """Parse the subset of block YAML used by dependabot.yml into plain Python structures."""
    lines = []
    for raw in text.splitlines():
        stripped = strip_comment(raw).rstrip()
        if stripped.strip():
            if "\t" in stripped:
                raise ValueError("tabs are not allowed in YAML")
            lines.append((len(stripped) - len(stripped.lstrip(" ")), stripped.strip()))
    pos = 0

    def value_after(indent, key):
        nonlocal pos
        if pos < len(lines) and lines[pos][0] > indent:
            return block(lines[pos][0])
        if pos < len(lines) and lines[pos][0] == indent and lines[pos][1].startswith("- "):
            return block(indent)
        raise ValueError(f"{key!r}: value expected")

    def block(indent):
        nonlocal pos
        if pos >= len(lines):
            raise ValueError("unexpected end of file")
        if lines[pos][1].startswith("- "):
            return sequence(indent)
        return mapping(indent)

    def sequence(indent):
        nonlocal pos
        items = []
        while pos < len(lines) and lines[pos][0] == indent and lines[pos][1].startswith("- "):
            head = lines[pos][1][2:]
            pos += 1
            if not head.startswith('"') and re.match(r"^[^:]+?:(\s|$)", head):
                key, value = split_key(head)
                item = {key: scalar(value)}
                child = lines[pos][0] if pos < len(lines) else -1
                if child > indent + 1:
                    item.update(mapping(child))
                items.append(item)
            else:
                items.append(scalar(head))
        return items

    def mapping(indent):
        nonlocal pos
        result = {}
        while pos < len(lines) and lines[pos][0] == indent:
            key, value = split_key(lines[pos][1])
            pos += 1
            if key in result:
                raise ValueError(f"duplicate key {key!r}")
            result[key] = scalar(value.strip()) if value.strip() else value_after(indent, key)
        return result

    document = block(0)
    if not isinstance(document, dict):
        raise ValueError("the document must be a mapping")
    return document


def load():
    text = CONFIG.read_text(encoding="utf-8")
    try:
        import yaml
        return yaml.safe_load(text)
    except ImportError:
        return parse(text)


def directories(entry):
    return set(entry["directories"]) if "directories" in entry else {entry["directory"]}


class DependabotPolicyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.doc = load()
        cls.entries = cls.doc["updates"]
        cls.by_ecosystem = {}
        for entry in cls.entries:
            cls.by_ecosystem.setdefault(entry["package-ecosystem"], []).append(entry)

    def test_reader_agrees_with_pyyaml_when_available(self):
        try:
            import yaml
        except ImportError:
            self.skipTest("PyYAML not installed in this interpreter")
        self.assertEqual(parse(CONFIG.read_text(encoding="utf-8")), yaml.safe_load(CONFIG.read_text(encoding="utf-8")))

    def test_every_dockerfile_directory_is_monitored_and_nothing_inert(self):
        skip = {"node_modules", "bin", "obj", ".git"}
        dockerfiles = {"/" + p.parent.relative_to(REPO).as_posix() for p in REPO.rglob("Dockerfile*")
                       if p.is_file() and not skip & set(p.parts)}
        self.assertEqual(directories(self.by_ecosystem["docker"][0]), dockerfiles)
        for path in directories(self.by_ecosystem["docker"][0]):
            self.assertTrue((REPO / path.lstrip("/")).is_dir(), f"{path} must exist")
        compose_roots = {"/" + p.parent.relative_to(REPO).as_posix().replace(".", "") for p in REPO.glob("*compose*.y*ml")}
        self.assertEqual(directories(self.by_ecosystem["docker-compose"][0]), compose_roots)

    def test_routine_checks_are_monthly_and_limited(self):
        self.assertEqual(set(self.by_ecosystem), set(LIMITS))
        for ecosystem, entries in self.by_ecosystem.items():
            self.assertEqual(len(entries), 1, f"{ecosystem}: exactly one entry expected")
            self.assertEqual(entries[0]["schedule"]["interval"], "monthly")
            self.assertEqual(entries[0]["open-pull-requests-limit"], LIMITS[ecosystem])
            self.assertEqual(directories(entries[0]), PINNED_DIRECTORIES[ecosystem])

    def test_major_version_updates_are_blocked_without_versions_rules(self):
        for entry in self.entries:
            # Major action versions stay individual, fully verified pull requests (no ignore entry); every
            # other ecosystem blocks them. None may use ignore.versions: it also suppresses security updates.
            if entry["package-ecosystem"] == "github-actions":
                self.assertNotIn("ignore", entry)
                continue
            self.assertEqual(entry.get("ignore"), MAJOR_ONLY, entry["package-ecosystem"])
        self.assertNotRegex(CONFIG.read_text(encoding="utf-8"), r"(?m)^\s*versions:")

    def test_version_update_groups_only_bundle_minor_and_patch(self):
        for entry in self.entries:
            if entry["package-ecosystem"] == "docker-compose":
                self.assertNotIn("groups", entry)
                continue
            groups = entry["groups"]
            names = list(groups)
            self.assertEqual(len(names), len(set(names)), "group names must be unique inside an entry")
            for name in names:
                self.assertRegex(name, GROUP_ID)
            version_groups = [g for g in groups.values() if g.get("applies-to", "version-updates") == "version-updates"]
            self.assertTrue(version_groups, f"{entry['package-ecosystem']}: a version-update group is required")
            for group in groups.values():
                self.assertIn(group.get("applies-to"), ("version-updates", "security-updates"))
                self.assertTrue(group.get("patterns") or group.get("dependency-type"), "a group needs a selector")
                self.assertTrue(set(group["update-types"]) <= {"minor", "patch"}, "a major update is never grouped")
            security = [g for g in groups.values() if g["applies-to"] == "security-updates"]
            if entry["package-ecosystem"] in SECURITY_ECOSYSTEMS:
                self.assertEqual(len(security), 1, "exactly one security-update group per ecosystem")
                self.assertEqual(security[0]["update-types"], ["patch", "minor"], "a major security fix is an individual PR")
                self.assertEqual(security[0]["patterns"], ["*"])
            else:
                # Docker images have no Dependabot security updates; Trivy in CI is the image vulnerability gate.
                self.assertEqual(security, [], f"{entry['package-ecosystem']} has no security updates to group")
            # Every minor/patch update must land in a group: either one `patterns: ["*"]` catch-all or, where
            # dependency-type is supported, the complete production/development pair.
            catch_all = [g for g in version_groups if g.get("patterns") == ["*"]]
            by_type = {g.get("dependency-type") for g in version_groups if "dependency-type" in g}
            if by_type:
                self.assertEqual(by_type, {"production", "development"}, "dependency-type groups must cover both kinds")
                self.assertEqual(catch_all, [])
                for group in version_groups:
                    if "dependency-type" in group:
                        self.assertNotIn("patterns", group, "a dependency-type group must not be narrowed by patterns")
            else:
                self.assertEqual(len(catch_all), 1, f"{entry['package-ecosystem']}: exactly one catch-all version group")
                self.assertEqual(catch_all[0]["update-types"], ["minor", "patch"])

    def test_coordinated_nuget_groups_exist_and_precede_the_catch_all(self):
        groups = self.by_ecosystem["nuget"][0]["groups"]
        expected = {
            "microsoft-extensions": ["Microsoft.Extensions.*"],
            "ef-core-npgsql": ["Microsoft.EntityFrameworkCore*", "Npgsql*"],
            "orleans": ["Microsoft.Orleans.*"],
            "microsoft-aspnetcore-packages": ["Microsoft.AspNetCore.*"],
            "aspire": ["Aspire.*"],
        }
        order = list(groups)
        for name, patterns in expected.items():
            self.assertEqual(groups[name]["patterns"], patterns)
            self.assertEqual(groups[name]["applies-to"], "version-updates")
            self.assertLess(order.index(name), order.index("nuget-minor-patch"))
        npm_groups = self.by_ecosystem["npm"][0]["groups"]
        self.assertEqual({npm_groups["npm-production"]["dependency-type"], npm_groups["npm-development"]["dependency-type"]},
                         {"production", "development"})

    def test_pinned_packages_match_the_central_versions(self):
        props = (REPO / "Directory.Packages.props").read_text(encoding="utf-8")
        names = set(re.findall(r'Include="([^"]+)"', props))
        for prefix in ("Microsoft.Extensions.", "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.Orleans.", "Aspire."):
            self.assertTrue(any(n.startswith(prefix) for n in names), f"{prefix}* must be a central package")
        self.assertFalse({"Microsoft.AspNetCore.App", "Microsoft.NETCore.App"} & names,
                         "shared frameworks are not NuGet packages and must not be listed")

    def test_no_auto_merge_or_automatic_agent_options(self):
        text = CONFIG.read_text(encoding="utf-8")
        for forbidden in ("reviewers:", "assignees:", "open-pull-requests-limit: 0", "cooldown:"):
            self.assertNotIn(forbidden, text)
        workflow = (REPO / ".github" / "workflows" / "delivery-metadata.yml").read_text(encoding="utf-8")
        self.assertNotIn("copilot", workflow.lower())

    def test_schema_when_available(self):
        schema_path = Path(os.environ.get("DEPENDABOT_SCHEMA", ""))
        if not schema_path.is_file():
            self.skipTest("DEPENDABOT_SCHEMA not set (SchemaStore dependabot-2.0.json not downloaded)")
        try:
            import jsonschema
        except ImportError:
            self.skipTest("jsonschema not installed in this interpreter")
        jsonschema.Draft7Validator(json.loads(schema_path.read_text(encoding="utf-8"))).validate(self.doc)


if __name__ == "__main__":
    unittest.main()
