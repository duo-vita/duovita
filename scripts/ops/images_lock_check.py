#!/usr/bin/env python3
"""Verify local Docker images against the CI export lock (images.lock.json).

scripts/ops/ci-docker-export.sh records, for every exported image, the tag it was saved under and
the exact image ID. This tool refuses anything else: a requested reference must resolve to a lock
entry - by its exact tag, by a digest suffix, or because the image present locally has a locked
image ID (the image may have been retagged after ``docker load``) - and the local image ID must
equal the recorded one. It never pulls, retags or removes anything.

Usage::

    images_lock_check.py LOCK.json VAR=REF [VAR=REF ...]

Exit status 0 when every image matches, 1 otherwise (one ``ERROR:`` line per problem on stderr).
"""
from __future__ import annotations

import json
import subprocess
import sys


def digest_of(ref):
    """``sha256:...`` part of a digest reference, or None for a plain tag."""
    _, _, digest = ref.partition("@")
    return digest if digest.startswith("sha256:") else None


def entry_for_ref(lock, ref):
    """Lock entry addressed by an exact tag or by a digest suffix (repoDigests/localRepoDigests or imageId)."""
    digest = digest_of(ref)
    for entry in lock.get("images", []):
        if entry.get("tag") == ref:
            return entry
        if digest and (entry.get("imageId") == digest or any(
                d.endswith("@" + digest)
                for d in (entry.get("repoDigests") or []) + (entry.get("localRepoDigests") or []))):
            return entry
    return None


def entry_for_image_id(lock, image_id):
    """Lock entry whose recorded imageId equals the given local image ID (content address)."""
    for entry in lock.get("images", []):
        if entry.get("imageId") and entry.get("imageId") == image_id:
            return entry
    return None


def check(lock, refs, inspect):
    """Return ``(matches, errors)`` for ``refs`` (mapping VAR -> reference).

    ``inspect(ref)`` returns the local image as a dict with an ``Id`` key, or None when the image
    is absent. The image content decides: the local image ID must be one recorded in the lock. A
    reference that itself addresses an entry (by tag or digest) must address exactly that entry,
    so a tag that was moved to another locked image is refused as well. Images retagged after
    ``docker load`` (a revision tag that is not in the lock) match through their image ID. A match
    is ``(var, ref, entry)``.
    """
    matches, errors = [], []
    for var, ref in refs.items():
        addressed = entry_for_ref(lock, ref)
        image = inspect(ref)
        if image is None:
            errors.append(f"{var}={ref} is not present locally")
            continue
        local_id = image.get("Id") or ""
        by_content = entry_for_image_id(lock, local_id)
        if by_content is None:
            if addressed is not None:
                errors.append(f"{var}={ref}: local image ID {local_id} != locked "
                              f"{addressed.get('imageId')} (refusing to deploy a different image)")
            else:
                errors.append(f"{var}={ref}: image ID {local_id} is not among the locked images "
                              "(matched by tag, digest suffix or image ID)")
        elif addressed is not None and addressed.get("imageId") != by_content.get("imageId"):
            errors.append(f"{var}={ref} addresses locked image {addressed.get('imageId')} but the "
                          f"local image is {local_id} (tag moved to another image)")
        else:
            matches.append((var, ref, by_content))
    return matches, errors


def docker_inspect(ref):
    proc = subprocess.run(["docker", "image", "inspect", "--format", "{{json .}}", ref],
                          capture_output=True, text=True)
    if proc.returncode != 0:
        return None
    return json.loads(proc.stdout)


def main(argv):
    args = argv[1:]
    if len(args) < 2 or not args[1].count("="):
        print(__doc__, file=sys.stderr)
        return 2
    with open(args[0], encoding="utf-8") as handle:
        lock = json.load(handle)
    if not isinstance(lock.get("images"), list):
        print("ERROR: lock file has no images list", file=sys.stderr)
        return 1
    refs = {}
    for item in args[1:]:
        var, _, ref = item.partition("=")
        if not var or not ref:
            print(f"ERROR: expected VAR=REF, got {item}", file=sys.stderr)
            return 2
        refs[var] = ref
    matches, errors = check(lock, refs, docker_inspect)
    for var, ref, entry in matches:
        print(f"{var}={ref} image ID matches the lock ({entry.get('imageId')}; exported tag {entry.get('tag')})")
    for error in errors:
        print("ERROR: " + error, file=sys.stderr)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))