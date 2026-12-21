"""DuoVita delivery metadata: no agent launches, merge, or deploy.
Requires authenticated gh CLI. Run with Python 3.10+ from any directory.
"""
import argparse
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CFG = json.loads((ROOT / ".github/delivery.json").read_text(encoding="utf-8"))
REPO, OWNER = CFG["repository"], CFG["owner"]
STAGES = {slug: title for slug, title, _ in CFG["stages"]}

def gh(*args, json_output=False, data=None):
    # Every failure exits with an actionable message instead of a traceback (see docs/engineering/delivery.md).
    cmd = ["gh", *map(str, args)]
    shown = " ".join(cmd)
    try:
        result = subprocess.run(cmd, input=json.dumps(data) if data is not None else None,
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
                                encoding="utf-8", check=True)
    except FileNotFoundError:
        raise SystemExit(f"'{shown}': gh (GitHub CLI) was not found on PATH. Install it from "
                         "https://cli.github.com or add its directory to PATH, then retry.") from None
    except subprocess.CalledProcessError as exc:
        raise SystemExit(f"'{shown}' failed with exit code {exc.returncode}.\n"
                         f"{(exc.stderr or '').strip()}") from None
    if result.stderr:
        # gh warnings printed by successful calls stay visible.
        sys.stderr.write(result.stderr)
    if not json_output:
        return result.stdout.strip()
    try:
        return json.loads(result.stdout)
    except json.JSONDecodeError as exc:
        raise SystemExit(f"'{shown}' did not return JSON ({exc}). Output:\n{result.stdout.strip()[:1000]}") from None

def ensure_labels():
    existing = {x["name"] for x in gh("label","list","--repo",REPO,"--limit",1000,
                                     "--json","name",json_output=True)}
    desired = [(f"stage:{s}", c, f"Delivery stage: {t}") for s,t,c in CFG["stages"]]
    desired += [(f"priority:{p}",c,f"Delivery priority {p}") for p,c in
                zip(CFG["priorities"],["b60205","d93f0b","fbca04","c5def5"])]
    desired += [(f"type:{t}","1d76db",f"Work type: {t}") for t in CFG["types"]]
    desired += [(f"area:{a}","bfdadc",f"Product area: {a}") for a in CFG["areas"]]
    desired += [("flag:blocked","b60205","Blocked; do not claim until resolved")]
    for name,color,desc in desired:
        if name not in existing:
            gh("label","create",name,"--repo",REPO,"--color",color,"--description",desc)
    print("Delivery labels ensured.")

def issue(number):
    return gh("issue","view",number,"--repo",REPO,"--json","number,url,state,labels",json_output=True)

def labels(item):
    return [x["name"] for x in item["labels"]]

def replace_labels(number, names):
    # Atomic replacement of stage labels; retain other labels from latest read.
    gh("api","--method","PUT",f"repos/{REPO}/issues/{number}/labels","--input","-",
       data={"labels":sorted(set(names))})

def stage_of(item):
    values = [n[6:] for n in labels(item) if n.startswith("stage:")]
    if len(values) > 1 or any(v not in STAGES for v in values):
        raise SystemExit(f"Issue #{item['number']}: invalid stage labels {values}; resolve manually.")
    return values[0] if values else None

def initialize(number):
    item = issue(number)
    if item["state"] == "OPEN" and stage_of(item) is None:
        gh("issue","edit",number,"--repo",REPO,"--add-label","stage:ideas")

def find_project():
    projects = gh("project","list","--owner",OWNER,"--limit",100,"--format","json",json_output=True)["projects"]
    matches = [p for p in projects if p["title"] == CFG["projectTitle"] and not p.get("closed",False)]
    if len(matches) > 1:
        raise SystemExit("Multiple matching delivery projects; resolve manually.")
    return matches[0] if matches else None

def field(number, name, options, create=False):
    fields = gh("project","field-list",number,"--owner",OWNER,"--limit",100,
                "--format","json",json_output=True)["fields"]
    matches = [f for f in fields if f["name"] == name]
    if not matches and create:
        gh("project","field-create",number,"--owner",OWNER,"--name",name,
           "--data-type","SINGLE_SELECT","--single-select-options",",".join(options))
        return field(number,name,options)
    if len(matches) != 1 or not set(options).issubset({o["name"] for o in matches[0].get("options",[])}):
        raise SystemExit(f"Project field {name!r} missing or incompatible; do not overwrite existing data.")
    return matches[0]

BOARD_FILTER = "is:open"
BOARD_VISIBLE_FIELDS = ("Labels", "Assignees", "Linked pull requests")

def graphql(query, **variables):
    return gh("api", "graphql", "--input", "-", data={"query": query, "variables": variables}, json_output=True)

def require_private_delivery_project(project, action):
    # Fail closed: only a project whose visibility gh reports as private may be used.
    if project.get("public") is not False or project["title"] != CFG["projectTitle"]:
        raise SystemExit(f"Unexpected or public project; refusing to {action}.")

def board_view(number):
    """Create the Kanban view unless it exists; never reconfigures an existing view.

    Choosing Delivery Stage as the column field has no API input (the view configuration accepts
    visible fields only) and stays a manual step in the project UI, as does making the view the
    default one.
    Run setup once at a time: concurrent runs could both create the view.
    """
    project = gh("project", "view", number, "--owner", OWNER, "--format", "json", json_output=True)
    require_private_delivery_project(project, "configure project views")
    title = CFG.get("boardViewTitle")
    if not title:
        raise SystemExit(".github/delivery.json: boardViewTitle (name of the Kanban view) is missing; do not continue.")
    views = graphql("query($id:ID!){ node(id:$id){ ... on ProjectV2 { views(first:100){ totalCount nodes{ name } } } } }",
                    id=project["id"])["data"]["node"]["views"]
    names = [view["name"].lower() for view in views["nodes"]]
    if views["totalCount"] > len(names):
        raise SystemExit("Project has more than 100 views; create the board view manually.")
    if title.lower() in names:
        return None
    fields = gh("project", "field-list", number, "--owner", OWNER, "--limit", 100, "--format", "json", json_output=True)["fields"]
    by_name = {field["name"]: field["id"] for field in fields}
    wanted = ("Title", CFG["stageField"], CFG["priorityField"], *BOARD_VISIBLE_FIELDS)
    missing = [name for name in wanted if name not in by_name]
    if missing:
        raise SystemExit(f"Project fields missing for the board view: {missing}; do not continue.")
    view = graphql(
        "mutation($input:CreateProjectV2ViewInput!){ createProjectV2View(input:$input){ projectV2View{ id } } }",
        input={"projectId": project["id"], "name": title, "layout": "BOARD_LAYOUT",
               "configuration": {"visibleFieldIds": [by_name[name] for name in wanted]}}
    )["data"]["createProjectV2View"]["projectV2View"]
    try:
        # The create input has no filter field (schema), so it is a second mutation.
        graphql("mutation($input:UpdateProjectV2ViewInput!){ updateProjectV2View(input:$input){ projectV2View{ id } } }",
                input={"viewId": view["id"], "filter": BOARD_FILTER})
    except BaseException as failure:
        # Roll back the half-configured view so that the next run creates it again instead of
        # leaving an unfiltered board behind; then surface the original failure.
        try:
            graphql("mutation($input:DeleteProjectV2ViewInput!){ deleteProjectV2View(input:$input){ clientMutationId } }",
                    input={"viewId": view["id"]})
        except BaseException:
            raise SystemExit(f"Project view {title!r} ({view['id']}) was created without its filter ({failure}) and "
                             "could not be removed; delete it in the project UI before rerunning setup.") from None
        raise
    print(f"Created project view {title!r} (board layout, open items).")
    return view["id"]

def migrate_stages():
    """Move legacy engineering-acceptance labels back to development, never forward."""
    ensure_labels()
    legacy = "stage:engineering-acceptance"
    existing = {x["name"] for x in gh("label","list","--repo",REPO,"--limit",1000,
                                     "--json","name",json_output=True)}
    if legacy not in existing:
        print("Legacy stage label already absent.")
        return
    pages = gh("api","--method","GET",f"repos/{REPO}/issues","-f","state=all",
               "-f","labels="+legacy,"-f","per_page=100","--paginate","--slurp",json_output=True)
    for page in pages:
        for entry in page:
            current = gh("api",f"repos/{REPO}/issues/{entry['number']}",json_output=True)
            names = [x["name"] for x in current["labels"]]
            if legacy not in names:
                continue
            other = [n for n in names if n.startswith("stage:") and n != legacy]
            if other and other != ["stage:in-development"]:
                raise SystemExit(f"#{entry['number']}: conflicting stage {other}; resolve manually.")
            replace_labels(entry["number"],[n for n in names if n != legacy]+["stage:in-development"])
    remaining = gh("api","--method","GET",f"repos/{REPO}/issues","-f","state=all",
                   "-f","labels="+legacy,"-f","per_page=1",json_output=True)
    if remaining:
        raise SystemExit("Legacy label still assigned; resolve before removing it.")
    gh("label","delete",legacy,"--repo",REPO,"--yes")
    print("Legacy label removed. Sync project, then remove only obsolete Engineering Acceptance option in Project UI.")

def setup():
    ensure_labels()
    p = find_project()
    if not p:
        p = gh("project","create","--owner",OWNER,"--title",CFG["projectTitle"],
               "--format","json",json_output=True)
        gh("project","edit",p["number"],"--owner",OWNER,"--visibility","PRIVATE")
        p = gh("project","view",p["number"],"--owner",OWNER,"--format","json",json_output=True)
    require_private_delivery_project(p, "link it to this repository (make the project private first)")
    number = p["number"]
    gh("project","link",number,"--owner",OWNER,"--repo",REPO)
    field(number,CFG["stageField"],list(STAGES.values()),create=True)
    field(number,CFG["priorityField"],CFG["priorities"],create=True)
    gh("variable","set","DUOVITA_PROJECT_NUMBER","--repo",REPO,"--body",number)
    first = issue(1)
    names = labels(first)
    if stage_of(first) is None and first["state"] == "OPEN":
        names += ["stage:specification"]
    if not any(n.startswith("priority:") for n in names):
        names += ["priority:P0"]
    names += ["type:engineering","area:platform"]
    replace_labels(1,names)
    sync_all(number)
    board_view(number)
    print(f"Project: https://github.com/orgs/{OWNER}/projects/{number}")
    print(f"In the project UI open view {CFG.get('boardViewTitle')!r}: View -> Column field -> Delivery Stage (no API for the column field); "
          "optionally set it as the default view. See delivery.md.")

def sync(number, project_number):
    item = issue(number)
    current = stage_of(item)
    if not current:
        return
    p = gh("project","view",project_number,"--owner",OWNER,"--format","json",json_output=True)
    require_private_delivery_project(p, "sync")
    fields = [(field(project_number,CFG["stageField"],list(STAGES.values())),STAGES[current])]
    prios = [n[9:] for n in labels(item) if n.startswith("priority:")]
    if len(prios)>1 or any(v not in CFG["priorities"] for v in prios):
        raise SystemExit(f"Issue #{number}: invalid priority labels {prios}")
    priority_field = field(project_number,CFG["priorityField"],CFG["priorities"])
    items = gh("project","item-list",project_number,"--owner",OWNER,"--limit",1000,
               "--format","json",json_output=True)["items"]
    existing = [i for i in items if i.get("content",{}).get("url")==item["url"]]
    if existing:
        item_id = existing[0]["id"]
    else:
        item_id = gh("project","item-add",project_number,"--owner",OWNER,"--url",item["url"],
                     "--format","json",json_output=True)["id"]
    if prios:
        fields.append((priority_field,prios[0]))
    else:
        gh("project","item-edit","--id",item_id,"--project-id",p["id"],"--field-id",priority_field["id"],"--clear")
    for f,value in fields:
        option = next(o["id"] for o in f["options"] if o["name"] == value)
        gh("project","item-edit","--id",item_id,"--project-id",p["id"],"--field-id",f["id"],"--single-select-option-id",option)
    print(f"Synced #{number}: {STAGES[current]}")

def sync_all(project_number):
    issues = gh("issue","list","--repo",REPO,"--state","all","--limit",1000,
                "--json","number",json_output=True)
    for item in issues:
        sync(item["number"],project_number)

def move(number, target, evidence, candidate=None, engineering_report=None):
    item = issue(number)
    if item["state"] != "OPEN":
        raise SystemExit("Reopen the issue explicitly before changing its delivery stage.")
    current = stage_of(item) or "ideas"
    if target == current:
        print("Already at requested stage.")
        return
    if target not in CFG["transitions"][current]:
        raise SystemExit(f"Disallowed transition {current} -> {target}")
    if target == "in-development" and "flag:blocked" in labels(item):
        raise SystemExit("Blocked issue; resolve blocker before claiming.")
    if not evidence.strip():
        raise SystemExit("Evidence / approval reference required.")
    if target == "product-acceptance" and current == "in-development":
        if not candidate or not re.fullmatch(r"[0-9a-f]{40}", candidate):
            raise SystemExit("Accepted candidate commit SHA required for product handoff.")
        if not engineering_report or not engineering_report.startswith(f"https://github.com/{REPO}/"):
            raise SystemExit("Independent engineering acceptance report URL required.")
        evidence += f"\nCandidate: {candidate}\nEngineering acceptance: {engineering_report}"
    # Human approval and acceptance semantics are verified by the actors, not by a label.
    gh("issue","comment",number,"--repo",REPO,"--body",
       f"Delivery transition: {current} -> {target}\n\nEvidence / approval: {evidence}")
    latest = issue(number)
    if (stage_of(latest) or "ideas") != current or latest["state"] != "OPEN":
        raise SystemExit("Issue changed concurrently; transition not applied.")
    replace_labels(number,[n for n in labels(latest) if not n.startswith("stage:")]+["stage:"+target])
    print(f"Issue #{number}: {current} -> {target}")

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command",required=True)
    sub.add_parser("setup")
    sub.add_parser("labels")
    sub.add_parser("migrate-stages")
    for cmd in ("initialize","sync","stage"):
        p=sub.add_parser(cmd)
        p.add_argument("--issue",type=int,required=True)
        if cmd=="sync": p.add_argument("--project",type=int,required=True)
        if cmd=="stage":
            p.add_argument("--to",choices=STAGES,required=True)
            p.add_argument("--evidence",required=True)
            p.add_argument("--candidate")
            p.add_argument("--engineering-report")
    p=sub.add_parser("sync-all")
    p.add_argument("--project",type=int,required=True)
    a=parser.parse_args()
    if a.command=="setup": setup()
    elif a.command=="labels": ensure_labels()
    elif a.command=="migrate-stages": migrate_stages()
    elif a.command=="initialize": initialize(a.issue)
    elif a.command=="sync": sync(a.issue,a.project)
    elif a.command=="sync-all": sync_all(a.project)
    elif a.command=="stage": move(a.issue,a.to,a.evidence,a.candidate,a.engineering_report)

if __name__=="__main__":
    main()
