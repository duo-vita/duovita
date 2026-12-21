"""scripts/ops/images_lock_check.py: the image lock rule used by scripts/ops/deploy-test.sh."""
import importlib.util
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


if __name__ == "__main__":
    unittest.main()