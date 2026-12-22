"""scripts/ops/images_lock_check.py: the image lock rule used by scripts/ops/deploy-test.sh."""
import hashlib
import importlib.util
import io
import json
import tarfile
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location(
    "images_lock_check", Path(__file__).resolve().parents[1] / "ops" / "images_lock_check.py")
lock_check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lock_check)

LOCK = {
    "sourceRevision": "0ca56a38f9e2add31af2803ee521ccb7042e4928",
    "images": [
        {"tag": "duovita-api:ci", "imageId": "sha256:aaaa", "repoDigests": ["duovita-api@sha256:aaaa"],
         "localRepoDigests": [], "tarball": "duovita-api-ci.tar.gz"},
        {"tag": "duovita-worker:ci", "imageId": "sha256:bbbb", "repoDigests": [], "localRepoDigests": [],
         "tarball": "duovita-worker-ci.tar.gz"},
        {"tag": "postgres:17.12-alpine@sha256:8496", "imageId": "sha256:cccc",
         "repoDigests": ["postgres@sha256:8496"], "localRepoDigests": [], "tarball": None},
    ],
}


def local(images):
    """Inspector that knows the given mapping reference -> image ID."""
    return lambda ref: {"Id": images[ref]} if ref in images else None


OCI_MANIFEST = "application/vnd.oci.image.manifest.v1+json"
OCI_CONFIG = "application/vnd.oci.image.config.v1+json"
OCI_LAYER = "application/vnd.oci.image.layer.v1.tar+gzip"


def _digest(data):
    return "sha256:" + hashlib.sha256(data).hexdigest()


def write_oci_archive(directory, name, config=b'{"architecture":"amd64","os":"linux"}', layers=(b"layer-a", b"layer-b"),
                      tamper=None, legacy=False, extra_manifest=None, config_media_type=OCI_CONFIG, dotted=False,
                      nested_index=False):
    """Write an OCI-layout tarball like scripts/ops/ci-docker-export.sh does and return its lock entry.

    ``tamper`` names a blob ("config" or "manifest") whose bytes are replaced after the digests were
    computed; ``legacy`` writes a legacy ``docker save`` archive (manifest.json) instead; ``dotted``
    prefixes every member with ``./``; ``nested_index`` adds an image-index entry (buildx attestations
    style) wrapping the image manifest and returns *its* digest as the entry's ``imageId``.
    """
    blobs = {}

    def put(data):
        blobs[_digest(data)] = data
        return _digest(data)

    config_digest = put(config)
    layer_digests = [put(layer) for layer in layers]
    manifest = json.dumps({
        "schemaVersion": 2, "mediaType": OCI_MANIFEST,
        "config": {"mediaType": config_media_type, "digest": config_digest, "size": len(config)},
        "layers": [{"mediaType": OCI_LAYER, "digest": d, "size": len(blobs[d])} for d in layer_digests],
    }).encode()
    manifest_digest = put(manifest)
    entries = [{"mediaType": OCI_MANIFEST, "digest": manifest_digest, "size": len(manifest),
                "annotations": {"io.containerd.image.name": "docker.io/library/duovita-api:ci", "org.opencontainers.image.ref.name": "ci"}}]
    image_id = manifest_digest
    if nested_index:
        nested = json.dumps({"schemaVersion": 2, "mediaType": "application/vnd.oci.image.index.v1+json",
                             "manifests": [dict(entries[0], platform={"architecture": "amd64", "os": "linux"})]}).encode()
        image_id = put(nested)
        entries = [{"mediaType": "application/vnd.oci.image.index.v1+json", "digest": image_id, "size": len(nested)}]
    if extra_manifest is not None:
        entries.append(extra_manifest)
    path = Path(directory) / name
    prefix = "./" if dotted else ""
    with tarfile.open(path, "w:gz") as archive:
        if legacy:
            body = json.dumps([{"Config": config_digest.split(":")[1] + ".json", "RepoTags": ["duovita-api:ci"],
                                "Layers": ["layer-a/layer.tar"]}]).encode()
            for member, data in (("manifest.json", body), (config_digest.split(":")[1] + ".json", config)):
                info = tarfile.TarInfo(prefix + member)
                info.size = len(data)
                archive.addfile(info, io.BytesIO(data))
        else:
            index = json.dumps({"schemaVersion": 2, "mediaType": "application/vnd.oci.image.index.v1+json",
                                "manifests": entries}).encode()
            layout = b'{"imageLayoutVersion":"1.0.0"}'
            for member, data in (("oci-layout", layout), ("index.json", index)):
                info = tarfile.TarInfo(prefix + member)
                info.size = len(data)
                archive.addfile(info, io.BytesIO(data))
            for digest, data in blobs.items():
                if tamper == "config" and digest == config_digest:
                    data = data + b" "
                if tamper == "manifest" and digest == manifest_digest:
                    data = data + b" "
                info = tarfile.TarInfo(prefix + "blobs/sha256/" + digest.split(":")[1])
                info.size = len(data)
                archive.addfile(info, io.BytesIO(data))
    return {"tag": "duovita-api:ci", "imageId": image_id, "repoDigests": ["duovita-api@" + image_id],
            "localRepoDigests": ["duovita-api@" + image_id], "digestSource": "local", "os": "linux",
            "architecture": "amd64", "tarball": name, "sha256": _digest(path.read_bytes()).split(":", 1)[1],
            "archiveFormat": "oci-layout" if not legacy else "docker", "dockerfile": "src/DuoVita.Api/Dockerfile"}, config_digest


class ImagesLockCheckTests(unittest.TestCase):
    def test_exact_tag_with_the_recorded_image_id_matches(self):
        matches, errors = lock_check.check(LOCK, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": "sha256:aaaa"}))
        self.assertEqual(errors, [])
        self.assertEqual([m[2]["tag"] for m in matches], ["duovita-api:ci"])

    def test_retagged_revision_tag_matches_by_image_id(self):
        matches, errors = lock_check.check(
            LOCK, {"API_IMAGE": "duovita-api:0ca56a38f9e2"}, local({"duovita-api:0ca56a38f9e2": "sha256:aaaa"}))
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][2]["imageId"], "sha256:aaaa")

    def test_tag_moved_to_another_locked_image_is_refused(self):
        _, errors = lock_check.check(LOCK, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": "sha256:bbbb"}))
        self.assertEqual(len(errors), 1)
        self.assertIn("addresses locked image sha256:aaaa", errors[0])
        self.assertIn("local image is sha256:bbbb (tag moved to another image)", errors[0])

    def test_tag_pointing_to_an_unlocked_image_is_refused(self):
        _, errors = lock_check.check(LOCK, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": "sha256:dddd"}))
        self.assertEqual(len(errors), 1)
        self.assertIn("!= locked sha256:aaaa", errors[0])

    def test_unknown_reference_and_missing_image_are_reported(self):
        _, errors = lock_check.check(LOCK, {"X": "duovita-api:9.9.9"}, local({}))
        self.assertEqual(errors, ["X=duovita-api:9.9.9 is not present locally"])
        _, errors = lock_check.check(LOCK, {"X": "other/tool:1.0"}, local({"other/tool:1.0": "sha256:dddd"}))
        self.assertIn("is not among the locked images", errors[0])
        _, errors = lock_check.check(LOCK, {"X": "duovita-api:ci"}, local({}))
        self.assertEqual(errors, ["X=duovita-api:ci is not present locally"])

    def test_digest_suffix_and_bare_image_id_references(self):
        ref = "postgres:17.12-alpine@sha256:8496"
        matches, errors = lock_check.check(LOCK, {"POSTGRES_IMAGE": ref}, local({ref: "sha256:cccc"}))
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][2]["imageId"], "sha256:cccc")
        matches, errors = lock_check.check(LOCK, {"X": "sha256:cccc"}, local({"sha256:cccc": "sha256:cccc"}))
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][2]["tag"], "postgres:17.12-alpine@sha256:8496")

    def test_every_variable_is_checked_and_all_problems_reported(self):
        images = {"duovita-api:ci": "sha256:aaaa", "duovita-worker:ci": "sha256:zzzz"}
        matches, errors = lock_check.check(
            LOCK, {"API_IMAGE": "duovita-api:ci", "WORKER_IMAGE": "duovita-worker:ci", "WEB_IMAGE": "x:1"}, local(images))
        self.assertEqual(len(matches), 1)
        self.assertEqual(len(errors), 2)
        self.assertIn("WORKER_IMAGE", errors[0])
        self.assertIn("WEB_IMAGE", errors[1])

    def test_direct_image_id_match_has_no_proof_even_with_an_archive_dir(self):
        with tempfile.TemporaryDirectory() as directory:
            matches, errors = lock_check.check(
                LOCK, {"API_IMAGE": "duovita-api:0ca56a38f9e2"}, local({"duovita-api:0ca56a38f9e2": "sha256:aaaa"}), directory)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][3], None)

    def test_repository_of_keeps_registry_ports_and_strips_tags_and_digests(self):
        self.assertEqual(lock_check.repository_of("duovita-api:2f06bc01f0e2"), "duovita-api")
        self.assertEqual(lock_check.repository_of("postgres:17.12-alpine@sha256:8496"), "postgres")
        self.assertEqual(lock_check.repository_of("docker.io/library/duovita-api:ci"), "docker.io/library/duovita-api")
        self.assertEqual(lock_check.repository_of("registry:5000/team/duovita-api:ci"), "registry:5000/team/duovita-api")
        self.assertEqual(lock_check.repository_of("sha256:cccc"), "sha256")


class ArchiveProofTests(unittest.TestCase):
    """Cross-store naming: the CI runner (containerd store) records the manifest digest, a classic
    store reports the config digest after ``docker load``; the export archive proves the identity."""

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.entry, self.config_digest = write_oci_archive(self.directory.name, "duovita-api-ci.tar.gz")
        self.lock = {"sourceRevision": "2f06bc01f0e2ab343fbffc61caa68497f1e666ef", "images": [self.entry]}

    def test_classic_store_image_id_matches_through_the_verified_archive(self):
        matches, errors = lock_check.check(
            self.lock, {"API_IMAGE": "duovita-api:2f06bc01f0e2"},
            local({"duovita-api:2f06bc01f0e2": self.config_digest}), self.directory.name)
        self.assertEqual(errors, [])
        var, ref, entry, proof = matches[0]
        self.assertEqual((var, ref, entry["tag"]), ("API_IMAGE", "duovita-api:2f06bc01f0e2", "duovita-api:ci"))
        self.assertEqual(proof, {"kind": "archive", "tarball": "duovita-api-ci.tar.gz", "manifest": self.entry["imageId"],
                                 "config": self.config_digest})

    def test_ci_tag_on_a_classic_store_matches_through_the_archive_too(self):
        matches, errors = lock_check.check(
            self.lock, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": self.config_digest}), self.directory.name)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][2]["imageId"], self.entry["imageId"])

    def test_containerd_store_image_id_still_matches_directly(self):
        matches, errors = lock_check.check(
            self.lock, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": self.entry["imageId"]}), self.directory.name)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][3], None)

    def test_archive_whose_hash_differs_from_the_lock_is_refused(self):
        entry = dict(self.entry, sha256="0" * 64)
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": self.config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("hashes to", errors[0])
        self.assertIn("!= locked", errors[0])

    def test_lock_sha256_with_or_without_the_sha256_prefix_is_accepted(self):
        for spelling in (self.entry["sha256"], "sha256:" + self.entry["sha256"]):
            with self.subTest(spelling=spelling[:14]):
                entry = dict(self.entry, sha256=spelling)
                matches, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                                   local({"duovita-api:ci": self.config_digest}), self.directory.name)
                self.assertEqual(errors, [])
                self.assertEqual(matches[0][3]["kind"], "archive")

    def test_archive_without_the_locked_manifest_is_refused(self):
        entry = dict(self.entry, imageId="sha256:" + "1" * 64)
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": self.config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("does not contain the locked manifest", errors[0])

    def test_local_image_that_is_not_the_archive_config_is_refused(self):
        _, errors = lock_check.check(self.lock, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": "sha256:" + "2" * 64}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("!= locked", errors[0])
        self.assertIn("config is", errors[0])

    def test_tampered_blobs_are_refused(self):
        for tamper, needle in (("config", "config blob"), ("manifest", "manifest blob")):
            with self.subTest(tamper=tamper):
                directory = tempfile.TemporaryDirectory()
                self.addCleanup(directory.cleanup)
                entry, config_digest = write_oci_archive(directory.name, "duovita-api-ci.tar.gz", tamper=tamper)
                _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                             local({"duovita-api:ci": config_digest}), directory.name)
                self.assertEqual(len(errors), 1)
                self.assertIn(needle, errors[0])

    def test_legacy_docker_archive_cannot_prove_the_image(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        entry, config_digest = write_oci_archive(directory.name, "duovita-api-ci.tar.gz", legacy=True)
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": config_digest}), directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("legacy docker archive", errors[0])

    def test_attestation_manifest_in_the_index_does_not_confuse_the_proof(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        extra = {"mediaType": OCI_MANIFEST, "digest": "sha256:" + "3" * 64, "size": 1,
                 "platform": {"architecture": "unknown", "os": "unknown"},
                 "annotations": {"vnd.docker.reference.digest": "sha256:" + "4" * 64}}
        entry, config_digest = write_oci_archive(directory.name, "duovita-api-ci.tar.gz", extra_manifest=extra)
        matches, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:rev"},
                                           local({"duovita-api:rev": config_digest}), directory.name)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][3]["manifest"], entry["imageId"])

    def test_missing_archive_keeps_the_original_refusal_with_a_reason(self):
        with tempfile.TemporaryDirectory() as empty:
            _, errors = lock_check.check(self.lock, {"API_IMAGE": "duovita-api:ci"},
                                         local({"duovita-api:ci": self.config_digest}), empty)
        self.assertEqual(len(errors), 1)
        self.assertIn("!= locked", errors[0])
        self.assertIn("is not next to the lock file", errors[0])

    def test_reference_of_another_repository_is_refused_even_with_an_archive(self):
        _, errors = lock_check.check(self.lock, {"X": "duovita-worker:2f06bc01f0e2"},
                                     local({"duovita-worker:2f06bc01f0e2": self.config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("is not among the locked images", errors[0])
        self.assertIn("no export archive for repository duovita-worker", errors[0])

    def test_addressed_tag_proves_only_against_its_own_entry(self):
        # Same repository, two locked exports; the old tag now carries the new image's content.
        old_entry, old_config = write_oci_archive(self.directory.name, "duovita-api-old.tar.gz", config=b'{"os":"linux","old":true}')
        old_entry = dict(old_entry, tag="duovita-api:old")
        lock = {"images": [self.entry, old_entry]}
        _, errors = lock_check.check(lock, {"API_IMAGE": "duovita-api:old"},
                                     local({"duovita-api:old": self.config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("!= locked " + old_entry["imageId"], errors[0])
        self.assertIn("duovita-api-old.tar.gz config is " + old_config, errors[0])
        # And the same content under its own tag is accepted through its own archive.
        matches, errors = lock_check.check(lock, {"API_IMAGE": "duovita-api:old"},
                                           local({"duovita-api:old": old_config}), self.directory.name)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][3]["tarball"], "duovita-api-old.tar.gz")

    def test_image_index_typed_lock_id_is_refused(self):
        entry, config_digest = write_oci_archive(self.directory.name, "duovita-api-index.tar.gz", nested_index=True)
        self.assertNotEqual(entry["imageId"], self.entry["imageId"])
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("does not contain the locked manifest", errors[0])
        self.assertIn("image-index or non-manifest IDs cannot be proven", errors[0])

    def test_manifest_config_that_is_not_an_image_config_is_refused(self):
        entry, config_digest = write_oci_archive(self.directory.name, "duovita-api-att.tar.gz",
                                                 config_media_type="application/vnd.oci.empty.v1+json")
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("not an image config", errors[0])

    def test_malformed_lock_entries_are_refused_before_any_file_is_read(self):
        cases = [
            (dict(self.entry, tarball="../" + self.entry["tarball"]), "not a plain file name"),
            (dict(self.entry, tarball="/etc/passwd"), "not a plain file name"),
            (dict(self.entry, imageId="sha256:short"), "no sha256 imageId"),
            (dict(self.entry, imageId=42), "no sha256 imageId"),
            (dict(self.entry, sha256="not-a-hash"), "no sha256 for the archive"),
        ]
        for entry, needle in cases:
            with self.subTest(needle=needle, entry=str(entry)[:60]):
                _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                             local({"duovita-api:ci": self.config_digest}), self.directory.name)
                self.assertEqual(len(errors), 1)
                self.assertIn(needle, errors[0])

    def test_truncated_gzip_stream_is_reported_as_an_error_not_a_traceback(self):
        entry, config_digest = write_oci_archive(self.directory.name, "duovita-api-trunc.tar.gz")
        path = Path(self.directory.name) / entry["tarball"]
        data = path.read_bytes()
        path.write_bytes(data[: len(data) // 2])
        entry = dict(entry, sha256=_digest(path.read_bytes()).split(":", 1)[1])
        _, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                     local({"duovita-api:ci": config_digest}), self.directory.name)
        self.assertEqual(len(errors), 1)
        self.assertIn("cannot be read", errors[0])

    def test_dotted_member_names_are_resolved_consistently(self):
        entry, config_digest = write_oci_archive(self.directory.name, "duovita-api-dotted.tar.gz", dotted=True)
        matches, errors = lock_check.check({"images": [entry]}, {"API_IMAGE": "duovita-api:ci"},
                                           local({"duovita-api:ci": config_digest}), self.directory.name)
        self.assertEqual(errors, [])
        self.assertEqual(matches[0][3]["kind"], "archive")

    def test_non_digest_local_image_id_is_refused(self):
        for image_id in ("sha256:not-hex", 42, None, ["sha256:x"]):
            with self.subTest(image_id=image_id):
                _, errors = lock_check.check(self.lock, {"API_IMAGE": "duovita-api:ci"},
                                             local({"duovita-api:ci": image_id}), self.directory.name)
                self.assertEqual(len(errors), 1)
                self.assertIn("is not a sha256 digest", errors[0])

    def test_without_archive_dir_the_behaviour_is_unchanged(self):
        _, errors = lock_check.check(self.lock, {"API_IMAGE": "duovita-api:ci"}, local({"duovita-api:ci": self.config_digest}))
        self.assertEqual(len(errors), 1)
        self.assertIn("!= locked", errors[0])
        self.assertNotIn("archive", errors[0])

    def test_main_reports_the_archive_proof_and_exit_code(self):
        import contextlib
        import sys
        lock_path = Path(self.directory.name) / "images.lock.json"
        lock_path.write_text(json.dumps(self.lock), encoding="utf-8")
        real_run = lock_check.subprocess.run

        def fake_run(argv, capture_output, text):
            class Result:
                returncode = 0
                stdout = json.dumps({"Id": self.config_digest})
            return Result()

        lock_check.subprocess.run = fake_run
        try:
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                code = lock_check.main(["images_lock_check.py", str(lock_path), "API_IMAGE=duovita-api:2f06bc01f0e2"])
        finally:
            lock_check.subprocess.run = real_run
            sys.stderr.flush()
        self.assertEqual(code, 0)
        self.assertIn("matches the lock through the verified export archive duovita-api-ci.tar.gz", out.getvalue())
        self.assertIn("locked manifest " + self.entry["imageId"], out.getvalue())
        self.assertIn("local config " + self.config_digest, out.getvalue())


if __name__ == "__main__":
    unittest.main()