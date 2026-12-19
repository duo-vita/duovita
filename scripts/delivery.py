"""DuoVita delivery metadata: no agent launches, merge, or deploy.
Requires authenticated gh CLI. Run with Python 3.10+ from any directory.
"""
import argparse
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CFG = json.loads((ROOT / ".github/delivery.json").read_text(encoding="utf-8"))
REPO, OWNER = CFG["repository"], CFG["owner"]
STAGES = {slug: title for slug, title, _ in CFG["stages"]}

def gh(*args, json_output=False, data=None):
    cmd = ["gh", *map(str, args)]
    result = subprocess.run(cmd, input=json.dumps(data) if data is not None else None,
                            stdout=subprocess.PIPE, text=True, encoding="utf-8", check=True)
    return json.loads(result.stdout) if json_output else result.stdout.strip()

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

def setup():
    ensure_labels()
    p = find_project()
    if not p:
        p = gh("project","create","--owner",OWNER,"--title",CFG["projectTitle"],
               "--format","json",json_output=True)
        gh("project","edit",p["number"],"--owner",OWNER,"--visibility","PRIVATE")
    if p.get("public") is True:
        raise SystemExit("Existing project is public; make it private before linking private issues.")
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
    print(f"Project: https://github.com/orgs/{OWNER}/projects/{number}")
    print("In project UI select Board layout and group by Delivery Stage. See delivery.md.")

def sync(number, project_number):
    item = issue(number)
    current = stage_of(item)
    if not current:
        return
    p = gh("project","view",project_number,"--owner",OWNER,"--format","json",json_output=True)
    if p.get("public") is True or p["title"] != CFG["projectTitle"]:
        raise SystemExit("Unexpected or public project; refusing to sync.")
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

def move(number, target, evidence):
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
    for cmd in ("initialize","sync","stage"):
        p=sub.add_parser(cmd)
        p.add_argument("--issue",type=int,required=True)
        if cmd=="sync": p.add_argument("--project",type=int,required=True)
        if cmd=="stage":
            p.add_argument("--to",choices=STAGES,required=True)
            p.add_argument("--evidence",required=True)
    p=sub.add_parser("sync-all")
    p.add_argument("--project",type=int,required=True)
    a=parser.parse_args()
    if a.command=="setup": setup()
    elif a.command=="labels": ensure_labels()
    elif a.command=="initialize": initialize(a.issue)
    elif a.command=="sync": sync(a.issue,a.project)
    elif a.command=="sync-all": sync_all(a.project)
    elif a.command=="stage": move(a.issue,a.to,a.evidence)

if __name__=="__main__":
    main()
