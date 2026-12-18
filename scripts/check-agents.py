"""Static validation of the DuoVita agent catalog. Not a runtime/acceptance test."""
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
AGENTS = ROOT / ".github" / "agents"
REQUIRED = {
    "Autonomous Delivery", "Acceptance Engineer", "Code Reviewer",
    "Fullstack Debugger", "UI Designer", "UI Reviewer",
    *("DuoVita " + role for role in (
        "ai", "architect", "backend", "ci", "database", "devops",
        "frontend", "game-content", "landing", "mobile", "orleans",
        "product", "qa", "security",
    )),
}
names = {}
errors = []
for path in sorted(AGENTS.glob("*.agent.md")):
    text = path.read_text(encoding="utf-8")
    fields = re.match(r"\A---\s*\n(.*?)\n---\s*\n", text, re.S)
    if not fields:
        errors.append(f"{path.name}: missing frontmatter")
        continue
    metadata = fields.group(1)
    name = re.search(r'^name: "([^"\n]+)"$', metadata, re.M)
    desc = re.search(r'^description: "([^"\n]+)"$', metadata, re.M)
    if not name or not desc:
        errors.append(f"{path.name}: missing name or description")
        continue
    key = name.group(1)
    if key in names:
        errors.append(f"Duplicate agent name: {key}")
    names[key] = path
    if "AGENTS.md" not in text:
        errors.append(f"{path.name}: missing shared contract reference")
for name in sorted(REQUIRED - names.keys()):
    errors.append(f"Missing agent: {name}")
if errors:
    print("\n".join(errors), file=sys.stderr)
    sys.exit(1)
print(f"Validated {len(names)} agent profiles (static only). Native delegation and acceptance require T001 runtime evidence.")
