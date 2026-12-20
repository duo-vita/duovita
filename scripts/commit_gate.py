"""Local staged-tree engineering acceptance gate. Not a security boundary."""
import argparse
import json
import subprocess
from pathlib import Path

def git(*args):
    return subprocess.check_output(["git",*args],text=True).strip()

def snapshot():
    return {"tree":git("write-tree"),"base":git("rev-parse","HEAD")}

def receipt_path():
    return Path(git("rev-parse","--git-path","duovita-engineering-acceptance.json")).resolve()

def validate(receipt,current):
    return (receipt.get("tree")==current["tree"] and receipt.get("base")==current["base"]
            and receipt.get("verdict") in ("ACCEPTED","ACCEPTED WITH NON-BLOCKING FOLLOW-UPS")
            and isinstance(receipt.get("report"),str) and bool(receipt["report"].strip()))

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    sub=parser.add_subparsers(dest="command",required=True)
    sub.add_parser("snapshot")
    sub.add_parser("check")
    p=sub.add_parser("record")
    p.add_argument("--tree",required=True)
    p.add_argument("--base",required=True)
    p.add_argument("--verdict",choices=["ACCEPTED","ACCEPTED WITH NON-BLOCKING FOLLOW-UPS"],required=True)
    p.add_argument("--report-file",required=True)
    a=parser.parse_args()
    current=snapshot()
    if a.command=="snapshot":
        print(json.dumps(current))
    elif a.command=="record":
        # Only the independent Acceptance Engineer is authorized to record real acceptance.
        report=Path(a.report_file).read_text(encoding="utf-8").strip()
        receipt={"tree":a.tree,"base":a.base,"verdict":a.verdict,"report":report}
        if not validate(receipt,current):
            raise SystemExit("Rejected: empty report or staged tree/base changed since review.")
        receipt_path().write_text(json.dumps(receipt,ensure_ascii=False),encoding="utf-8")
        print("Acceptance receipt recorded for exact staged tree.")
    else:
        try:
            receipt=json.loads(receipt_path().read_text(encoding="utf-8"))
        except (OSError,ValueError):
            raise SystemExit("Commit blocked: independent engineering acceptance receipt missing.")
        if not validate(receipt,current):
            raise SystemExit("Commit blocked: acceptance is missing, invalid or stale for staged tree/base.")
        print("Staged tree matches engineering acceptance receipt.")

if __name__=="__main__":
    main()
