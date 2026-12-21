#!/usr/bin/env python3
"""Verify local Docker images against the CI export lock (images.lock.json).

scripts/ops/ci-docker-export.sh records, for every exported image, the tag it was saved under and
the exact image ID. This tool refuses anything else: a requested reference must resolve to a lock
entry - by its exact tag, by a digest suffix, or because the image present locally has a locked
image ID (the image may have been retagged after ``docker load``) - and the local image ID must
equal the recorded one. It never pulls, retags or removes anything.

Usage::

    images_lock_check.py LOCK.json VAR=REF [VAR=REF ...]

Image stores name the same image differently: the CI runner's containerd store recorded the OCI
*manifest* digest as the image ID, the classic store (``overlay2``) reports the *config* digest
after ``docker load``. When the local image ID is not a lock ``imageId``, the image is accepted only
through the export archive that lies next to the lock file: the tarball must hash to the locked
``sha256``, its OCI ``index.json`` must carry the manifest whose digest is the locked ``imageId``, that
manifest's ``config`` digest must be the local image ID, and the manifest and config blobs must hash
to their digests. Legacy ``docker save`` archives (``manifest.json``) and locks whose ``imageId`` is an
image *index* digest (containerd setups with buildx attestations) cannot be proven that way and stay
refused.

Exit status 0 when every image matches, 1 otherwise (one ``ERROR:`` line per problem on stderr).
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import subprocess
import sys
import tarfile

MANIFEST_MEDIA_TYPES = {
    "application/vnd.oci.image.manifest.v1+json",
    "application/vnd.docker.distribution.manifest.v2+json",
}
CONFIG_MEDIA_TYPES = {
    "application/vnd.oci.image.config.v1+json",
    "application/vnd.docker.container.image.v1+json",
}
_SHA256_HEX = re.compile(r"(?:sha256:)?[0-9a-f]{64}")
_DIGEST = re.compile(r"sha256:[0-9a-f]{64}")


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


def repository_of(ref):
    """Repository part of a reference (digest and tag removed; a registry port is kept)."""
    name = ref.split("@")[0]
    head, sep, tail = name.rpartition("/")
    if ":" in tail:
        tail = tail.split(":", 1)[0]
        name = (head + sep + tail) if sep else tail
    return name


def _sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return "sha256:" + digest.hexdigest()


def _blob(archive, members, digest):
    """Content of the blob addressed by ``digest`` inside an OCI-layout tarfile."""
    hexdigest = digest.split(":", 1)[1]
    for name in (f"blobs/sha256/{hexdigest}", f"blobs/sha-256/{hexdigest}"):
        if name in members:
            return archive.extractfile(members[name]).read()
    raise LookupError(f"blob {digest} is not in the archive")


def archive_proof(entry, local_id, archive_dir):
    """Prove through the export archive that ``local_id`` is the image of ``entry``.

    Returns ``(proof, error)``: exactly one of them is None. The archive is trusted only after it
    hashes to the locked ``sha256``; the OCI index must address the locked ``imageId`` with its
    manifest, the manifest's config must be the local image ID, and both blobs must hash to their
    digests.
    """
    tarball = entry.get("tarball")
    locked_sha = entry.get("sha256")
    locked_id = entry.get("imageId")
    if not tarball or not locked_sha or not archive_dir:
        return None, "no export archive to prove the image through"
    if not _DIGEST.fullmatch(local_id or ""):
        return None, f"local image ID {local_id!r} is not a sha256 digest"
    if not (isinstance(locked_id, str) and _DIGEST.fullmatch(locked_id)):
        return None, f"lock entry has no sha256 imageId (got {locked_id!r})"
    if not (isinstance(locked_sha, str) and _SHA256_HEX.fullmatch(locked_sha)):
        return None, f"lock entry has no sha256 for the archive (got {locked_sha!r})"
    if not (isinstance(tarball, str) and tarball and os.path.basename(tarball) == tarball):
        return None, f"lock entry tarball {tarball!r} is not a plain file name"
    path = os.path.join(archive_dir, tarball)
    if not os.path.isfile(path):
        return None, f"export archive {tarball} is not next to the lock file"
    actual_sha = _sha256_file(path)
    # CI exports the lock's sha256 exactly as SHA256SUMS spells it (bare hex); a ``sha256:`` prefix is tolerated.
    if actual_sha.split(":", 1)[-1] != locked_sha.split(":", 1)[-1]:
        return None, f"export archive {tarball} hashes to {actual_sha} != locked {locked_sha}"
    try:
        with tarfile.open(path, "r:*") as archive:
            # Member names as written (``./``-prefixed names are normalised for lookup only).
            members = {}
            for member in archive.getmembers():
                if member.isfile():
                    members[member.name[2:] if member.name.startswith("./") else member.name] = member.name
            if "index.json" not in members:
                return None, (f"export archive {tarball} has no OCI index (legacy docker archive): "
                              "cannot prove the image across image stores")
            index = json.load(archive.extractfile(members["index.json"]))
            if not isinstance(index, dict) or not isinstance(index.get("manifests"), list):
                return None, f"export archive {tarball} has a malformed OCI index"
            manifests = [m for m in index["manifests"]
                         if isinstance(m, dict) and m.get("mediaType") in MANIFEST_MEDIA_TYPES]
            manifest_desc = next((m for m in manifests if m.get("digest") == locked_id), None)
            if manifest_desc is None:
                return None, (f"export archive {tarball} does not contain the locked manifest {locked_id} "
                              f"(manifests: {[m.get('digest') for m in manifests]}; image-index or "
                              "non-manifest IDs cannot be proven)")
            raw_manifest = _blob(archive, members, locked_id)
            if "sha256:" + hashlib.sha256(raw_manifest).hexdigest() != locked_id:
                return None, f"manifest blob in {tarball} does not hash to {locked_id}"
            manifest = json.loads(raw_manifest)
            config_desc = manifest.get("config") if isinstance(manifest, dict) else None
            if not isinstance(config_desc, dict):
                return None, f"manifest in {tarball} has no config descriptor"
            if config_desc.get("mediaType") not in CONFIG_MEDIA_TYPES:
                return None, (f"manifest config media type in {tarball} is {config_desc.get('mediaType')!r}, "
                              "not an image config")
            config_digest = config_desc.get("digest")
            if config_digest != local_id:
                return None, (f"export archive {tarball} config is {config_digest} but the local image ID "
                              f"is {local_id}")
            raw_config = _blob(archive, members, local_id)
            if "sha256:" + hashlib.sha256(raw_config).hexdigest() != local_id:
                return None, f"config blob in {tarball} does not hash to {local_id}"
            return {"kind": "archive", "tarball": tarball, "manifest": locked_id, "config": local_id}, None
    except (tarfile.TarError, EOFError, OSError, ValueError, LookupError, KeyError, AttributeError, TypeError) as exc:
        return None, f"export archive {tarball} cannot be read: {exc}"


def check(lock, refs, inspect, archive_dir=None):
    """Return ``(matches, errors)`` for ``refs`` (mapping VAR -> reference).

    ``inspect(ref)`` returns the local image as a dict with an ``Id`` key, or None when the image
    is absent. The image content decides: the local image ID must be one recorded in the lock. A
    reference that itself addresses an entry (by tag or digest) must address exactly that entry,
    so a tag that was moved to another locked image is refused as well. Images retagged after
    ``docker load`` (a revision tag that is not in the lock) match through their image ID. When
    ``archive_dir`` is given and the local image ID is no lock ``imageId`` (the other image store's
    naming), the image matches only through ``archive_proof`` against the entry the reference
    addresses, or - for a tag that is not in the lock - against every entry of the same repository.
    A match is ``(var, ref, entry, proof)`` with ``proof`` None for a direct image-ID match.
    """
    matches, errors = [], []
    for var, ref in refs.items():
        addressed = entry_for_ref(lock, ref)
        image = inspect(ref)
        if image is None:
            errors.append(f"{var}={ref} is not present locally")
            continue
        # A broken or hostile ``docker`` could answer anything; only a string ID is an ID.
        local_id = image.get("Id") if isinstance(image.get("Id"), str) else ""
        by_content = entry_for_image_id(lock, local_id)
        if by_content is None and archive_dir:
            candidates = [addressed] if addressed is not None else [
                e for e in lock.get("images", [])
                if e.get("tarball") and repository_of(e.get("tag", "")) == repository_of(ref)]
            proofs = []
            for candidate in candidates:
                proof, problem = archive_proof(candidate, local_id, archive_dir)
                proofs.append(problem)
                if proof is not None:
                    by_content = candidate
                    break
            if by_content is not None:
                matches.append((var, ref, by_content, proof))
                continue
            if not proofs:
                proofs = [f"the lock has no export archive for repository {repository_of(ref)}"]
            if addressed is not None:
                errors.append(f"{var}={ref}: local image ID {local_id} != locked {addressed.get('imageId')} "
                              f"(refusing to deploy a different image; archive proof failed: {proofs[0]})")
            else:
                errors.append(f"{var}={ref}: image ID {local_id} is not among the locked images "
                              f"(matched by tag, digest suffix, image ID or the export archive; "
                              f"archive proof failed: {'; '.join(p for p in proofs if p)})")
        elif by_content is None:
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
            matches.append((var, ref, by_content, None))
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
    # Export archives are looked up next to the lock file (the CI export directory).
    archive_dir = os.path.dirname(os.path.abspath(args[0]))
    matches, errors = check(lock, refs, docker_inspect, archive_dir)
    for var, ref, entry, proof in matches:
        if proof is None:
            print(f"{var}={ref} image ID matches the lock ({entry.get('imageId')}; exported tag {entry.get('tag')})")
        else:
            print(f"{var}={ref} image ID matches the lock through the verified export archive "
                  f"{proof['tarball']} (locked manifest {entry.get('imageId')}, local config {proof['config']}; "
                  f"exported tag {entry.get('tag')})")
    for error in errors:
        print("ERROR: " + error, file=sys.stderr)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))