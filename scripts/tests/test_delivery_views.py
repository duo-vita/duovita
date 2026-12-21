"""Offline checks for the project board view automation; no network or credentials."""
import contextlib
import importlib.util
import io
import unittest
from pathlib import Path
from unittest.mock import patch

path = Path(__file__).resolve().parents[1] / "delivery.py"
spec = importlib.util.spec_from_file_location("delivery_views", path)
d = importlib.util.module_from_spec(spec)
spec.loader.exec_module(d)

PROJECT = {"id": "PVT_project", "number": 3, "title": d.CFG["projectTitle"], "public": False}
STAGE, PRIORITY, TITLE = d.CFG["stageField"], d.CFG["priorityField"], d.CFG["boardViewTitle"]
FIELD_NAMES = ("Title", "Assignees", "Status", "Labels", "Linked pull requests", STAGE, PRIORITY)
WANTED = ("Title", STAGE, PRIORITY, "Labels", "Assignees", "Linked pull requests")


class FakeGh:
    """Records every gh invocation and answers project and GraphQL calls like GitHub would.

    Argument lists must match exactly, so a malformed flag (for example --format without its
    value) fails here as it would on the real CLI.
    """

    def __init__(self, views, project=None, field_names=FIELD_NAMES, fail_update=False, order=None,
                 total_count=None, fail_delete=False, create_reply=None):
        self.views = views
        self.total_count = total_count
        self.fail_delete = fail_delete
        self.create_reply = create_reply
        self.project = dict(PROJECT if project is None else project)
        self.field_names = field_names
        self.fail_update = fail_update
        self.order = order if order is not None else []
        self.calls = []
        self.mutations = []

    def __call__(self, *args, json_output=False, data=None):
        self.calls.append((args, data))
        if args == ("project", "create", "--owner", d.OWNER, "--title", d.CFG["projectTitle"], "--format", "json"):
            self.order.append("create")
            return dict(self.create_reply)
        if args == ("project", "edit", self.project["number"], "--owner", d.OWNER, "--visibility", "PRIVATE"):
            self.order.append("edit")
            return ""
        if args == ("project", "link", self.project["number"], "--owner", d.OWNER, "--repo", d.REPO):
            self.order.append("link")
            return ""
        if args == ("variable", "set", "DUOVITA_PROJECT_NUMBER", "--repo", d.REPO, "--body", self.project["number"]):
            self.order.append("variable")
            return ""
        if args[:4] == ("api", "--method", "PUT", f"repos/{d.REPO}/issues/1/labels") and args[4:] == ("--input", "-"):
            return ""
        if args == ("project", "view", self.project["number"], "--owner", d.OWNER, "--format", "json"):
            self.order.append("project-view")
            return dict(self.project)
        if args == ("project", "field-list", self.project["number"], "--owner", d.OWNER, "--limit", 100, "--format", "json"):
            return {"fields": [{"id": "F_" + name, "name": name} for name in self.field_names]}
        if args == ("api", "graphql", "--input", "-"):
            # gh() serialises this dict to stdin; the fake sees it before serialisation.
            query, variables = data["query"], data["variables"]
            if "views(first:100)" in query:
                assert variables == {"id": self.project["id"]}, variables
                count = len(self.views) if self.total_count is None else self.total_count
                return {"data": {"node": {"views": {"totalCount": count, "nodes": [dict(v) for v in self.views]}}}}
            if "createProjectV2View" in query:
                self.mutations.append(("create", variables["input"]))
                self.order.append("board-view")
                return {"data": {"createProjectV2View": {"projectV2View": {"id": "VIEW_new"}}}}
            if "updateProjectV2View" in query:
                self.mutations.append(("update", variables["input"]))
                if self.fail_update:
                    raise SystemExit("'gh api graphql' failed with exit code 1. (simulated)")
                return {"data": {"updateProjectV2View": {"projectV2View": {"id": variables["input"]["viewId"]}}}}
            if "deleteProjectV2View" in query:
                self.mutations.append(("delete", variables["input"]))
                if self.fail_delete:
                    raise SystemExit("'gh api graphql' failed with exit code 1. (simulated delete failure)")
                return {"data": {"deleteProjectV2View": {"clientMutationId": None}}}
            raise AssertionError(f"unexpected GraphQL query: {query}")
        raise AssertionError(f"unexpected gh call: {args}")


def run_board_view(fake, number=3):
    out = io.StringIO()
    with patch.object(d, "gh", fake), contextlib.redirect_stdout(out):
        view_id = d.board_view(number)
    return view_id, out.getvalue()


class BoardViewTests(unittest.TestCase):
    def test_creates_board_view_with_filter_and_visible_fields(self):
        fake = FakeGh(views=[{"name": "View 1"}])
        view_id, output = run_board_view(fake)
        self.assertEqual(view_id, "VIEW_new")
        self.assertIn(TITLE, output)
        self.assertEqual([kind for kind, _ in fake.mutations], ["create", "update"])
        # Exact input: an extra key (for example "filter", which the create input rejects) must not slip in.
        self.assertEqual(fake.mutations[0][1], {
            "projectId": PROJECT["id"], "name": TITLE, "layout": "BOARD_LAYOUT",
            "configuration": {"visibleFieldIds": ["F_" + name for name in WANTED]}})
        self.assertEqual(fake.mutations[1][1], {"viewId": "VIEW_new", "filter": d.BOARD_FILTER})

    def test_existing_view_is_left_untouched(self):
        for existing in ({"name": TITLE, "filter": d.BOARD_FILTER},
                         {"name": TITLE.upper(), "filter": ""},
                         {"name": "View 1"}):
            with self.subTest(existing=existing):
                views = [{"name": "View 1", "filter": ""}, existing]
                fake = FakeGh(views=views)
                view_id, _ = run_board_view(fake)
                # The upper-case variant counts as existing: names are compared case-insensitively.
                self.assertEqual(view_id, None if existing["name"].lower() == TITLE.lower() else "VIEW_new")
                if existing["name"].lower() == TITLE.lower():
                    self.assertEqual(fake.mutations, [], "an existing view (user-tuned or not) is never reconfigured")
                    self.assertFalse(any(call[0][:2] == ("project", "field-list") for call in fake.calls))

    def test_public_unconfirmed_or_foreign_project_is_rejected(self):
        for project in (dict(PROJECT, public=True), dict(PROJECT, title="duovita"),
                        {k: v for k, v in PROJECT.items() if k != "public"}):
            with self.subTest(project=project):
                fake = FakeGh(views=[], project=project)
                with self.assertRaises(SystemExit):
                    run_board_view(fake)
                self.assertEqual(fake.mutations, [])

    def test_unlisted_views_block_creation(self):
        # GitHub reports more views than the first page returns: a same-named view could be hidden there.
        fake = FakeGh(views=[{"name": "View 1"}], total_count=101)
        with self.assertRaises(SystemExit) as caught:
            run_board_view(fake)
        self.assertIn("100 views", str(caught.exception))
        self.assertEqual(fake.mutations, [])

    def test_missing_configuration_key_fails_with_a_message(self):
        saved = d.CFG.pop("boardViewTitle")
        try:
            with self.assertRaises(SystemExit) as caught, patch.object(d, "gh", FakeGh(views=[])):
                d.board_view(3)
        finally:
            d.CFG["boardViewTitle"] = saved
        self.assertIn("boardViewTitle", str(caught.exception))

    def test_each_missing_project_field_blocks_creation(self):
        for name in WANTED:
            with self.subTest(missing=name):
                fake = FakeGh(views=[], field_names=[n for n in FIELD_NAMES if n != name])
                with self.assertRaises(SystemExit) as caught:
                    run_board_view(fake)
                self.assertIn(repr([name]), str(caught.exception))
                self.assertEqual(fake.mutations, [])

    def test_failed_filter_rolls_the_new_view_back(self):
        fake = FakeGh(views=[], fail_update=True)
        with self.assertRaises(SystemExit):
            run_board_view(fake)
        self.assertEqual([kind for kind, _ in fake.mutations], ["create", "update", "delete"])
        self.assertEqual(fake.mutations[2][1], {"viewId": "VIEW_new"})

    def test_failed_rollback_names_the_view_to_delete(self):
        fake = FakeGh(views=[], fail_update=True, fail_delete=True)
        with self.assertRaises(SystemExit) as caught:
            run_board_view(fake)
        self.assertEqual([kind for kind, _ in fake.mutations], ["create", "update", "delete"])
        message = str(caught.exception)
        self.assertIn("VIEW_new", message)
        self.assertIn("delete it in the project UI", message)
        # The original cause stays visible; the cleanup failure does not mask it or add a traceback.
        self.assertIn("(simulated)", message)
        self.assertNotIn("delete failure", message)
        self.assertIsNone(caught.exception.__cause__)

    def test_setup_creates_the_view_after_sync_and_names_the_manual_step(self):
        order = []
        fake = FakeGh(views=[], order=order)
        first = {"number": 1, "state": "OPEN", "labels": [{"name": "stage:product-acceptance"}, {"name": "priority:P0"}]}
        with patch.object(d, "gh", fake), patch.object(d, "ensure_labels"), \
                patch.object(d, "find_project", return_value=PROJECT), \
                patch.object(d, "field", return_value={}), \
                patch.object(d, "issue", return_value=first), \
                patch.object(d, "sync_all", side_effect=lambda n: order.append("sync")), \
                contextlib.redirect_stdout(io.StringIO()) as out:
            d.setup()
        # link and variable come first; the board view (which re-reads the project) is the last step.
        self.assertEqual(order, ["link", "variable", "sync", "project-view", "board-view"],
                         "a view failure must not leave the variable/sync undone")
        self.assertEqual(fake.mutations[0][1]["name"], TITLE)
        self.assertIn("View -> Column field -> " + STAGE, out.getvalue())
        self.assertIn(f"https://github.com/orgs/{d.OWNER}/projects/{PROJECT['number']}", out.getvalue())

    def test_setup_refuses_an_existing_public_or_unconfirmed_project(self):
        for project in (dict(PROJECT, public=True), {k: v for k, v in PROJECT.items() if k != "public"}):
            with self.subTest(project=project), patch.object(d, "gh", FakeGh(views=[])), \
                    patch.object(d, "ensure_labels"), patch.object(d, "find_project", return_value=project), \
                    patch.object(d, "sync_all") as sync_all, self.assertRaises(SystemExit) as caught:
                d.setup()
            self.assertIn("private", str(caught.exception))
            sync_all.assert_not_called()

    def test_setup_rereads_a_newly_created_project_before_trusting_it(self):
        # The create reply omits the visibility flag: only the explicit re-read may confirm it.
        order = []
        create_reply = {"id": PROJECT["id"], "number": 3, "title": PROJECT["title"]}
        first = {"number": 1, "state": "OPEN", "labels": [{"name": "stage:product-acceptance"}, {"name": "priority:P0"}]}
        for reread, refused in ((dict(PROJECT), False), (dict(PROJECT, public=True), True)):
            with self.subTest(reread=reread):
                order.clear()
                fake = FakeGh(views=[], order=order, project=reread, create_reply=create_reply)
                with patch.object(d, "gh", fake), patch.object(d, "ensure_labels"), \
                        patch.object(d, "find_project", return_value=None), patch.object(d, "field", return_value={}), \
                        patch.object(d, "issue", return_value=first), patch.object(d, "sync_all", side_effect=lambda n: order.append("sync")), \
                        contextlib.redirect_stdout(io.StringIO()):
                    if refused:
                        with self.assertRaises(SystemExit):
                            d.setup()
                        self.assertEqual(order, ["create", "edit", "project-view"], "nothing is linked to a public project")
                    else:
                        d.setup()
                        self.assertEqual(order, ["create", "edit", "project-view", "link", "variable", "sync",
                                                "project-view", "board-view"])


class RequirePrivateDeliveryProjectTests(unittest.TestCase):
    def test_only_a_confirmed_private_delivery_project_passes(self):
        d.require_private_delivery_project(dict(PROJECT), "sync")
        for project in (dict(PROJECT, public=True), {k: v for k, v in PROJECT.items() if k != "public"},
                        dict(PROJECT, title="other")):
            with self.subTest(project=project), self.assertRaises(SystemExit) as caught:
                d.require_private_delivery_project(project, "sync")
            self.assertIn("refusing to sync", str(caught.exception))


if __name__ == "__main__":
    unittest.main()
