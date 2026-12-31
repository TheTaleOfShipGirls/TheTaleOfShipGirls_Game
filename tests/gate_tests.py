"""Tests of tools/gate.py that need no network. They build small repositories in a temporary folder.

What must not stand in public is put together here from parts, so that the gate does not find it in this file."""
import contextlib
from datetime import datetime
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import gate  # noqa: E402

NOREPLY = "1+someone@users.noreply.github.com"
OTHER = "someone" + "@" + "university.edu"
HOME = "/Us" + "ers/someone/notes"
PRIVATE = ["Hidden_Plans"]


class Repository(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.repo = Path(folder.name) / "repo"
        self.repo.mkdir()
        self.git("init", "-q", "-b", "main")
        for name in ("src/Simulation/Rules.cs", "src/Hosts/Desk/Board.cs", ".github/workflows/check.yml", "docs/engineering.md"):
            self.write(name, "one\ntwo\n")
        self.base = self.commit("Start")
        self.git("switch", "-q", "-c", "work")

    def git(self, *arguments, mail=NOREPLY):
        who = {"GIT_AUTHOR_NAME": "t", "GIT_COMMITTER_NAME": "t", "GIT_AUTHOR_EMAIL": mail, "GIT_COMMITTER_EMAIL": NOREPLY,
               "GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_SYSTEM": os.devnull}
        return subprocess.run(["git", *arguments], cwd=self.repo, env={**os.environ, **who}, capture_output=True, text=True, check=True).stdout.strip()

    def write(self, name, text):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(text if isinstance(text, bytes) else text.encode())

    def commit(self, message, mail=NOREPLY):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message, mail=mail)
        return self.git("rev-parse", "HEAD")

    def rows(self, head, base=None, private=PRIVATE, texts=()):
        return {name: (right, details) for name, right, _, details in gate.inspect(self.repo, base or self.base, head, private, texts)}

    def off(self, *arguments, **named):
        return [name for name, (right, _) in self.rows(*arguments, **named).items() if right is False]

    def test_a_clean_change_has_no_finding(self):
        self.write("src/Simulation/Rules.cs", "one\ntwo\nthree\n")
        self.write("docs/engineering.md", "one\ntwo\nthree\n")
        self.assertEqual([], self.off(self.commit("Add a rule")))

    def test_a_head_without_the_last_main_is_off(self):
        self.write("src/Simulation/Rules.cs", "one\n")
        head = self.commit("Change a rule")
        self.git("switch", "-q", "main")
        self.write("README.md", "new\n")
        main = self.commit("Move main")
        rows = self.rows(head, main)
        self.assertFalse(rows["main"][0])
        # What main added meanwhile is not something that the pull request deletes.
        self.assertTrue(rows["deletions"][0])

    def test_a_deleted_and_a_renamed_file_are_named(self):
        self.git("rm", "-q", "src/Simulation/Rules.cs")
        self.git("mv", "src/Hosts/Desk/Board.cs", "src/Hosts/Desk/Table.cs")
        rows = self.rows(self.commit("Tidy"))
        self.assertEqual((False, ["src/Hosts/Desk/Board.cs", "src/Simulation/Rules.cs"]), rows["deletions"])

    def test_an_emptied_file_counts_as_a_deleted_one(self):
        self.write("src/Simulation/Rules.cs", "")
        self.write("docs/engineering.md", "\ufeff" + " \n" * 200)
        self.write("src/Hosts/Desk/Board.cs", "one\n")
        self.write("new.txt", "")
        head = self.commit("Empty")
        self.assertEqual((False, ["docs/engineering.md (emptied)", "src/Simulation/Rules.cs (emptied)"]), self.rows(head)["deletions"])
        # What was empty before is not emptied by a change of its blanks.
        self.write("new.txt", "\n")
        self.assertEqual((True, []), self.rows(self.commit("Blank"), head)["deletions"])

    def test_a_changed_and_a_new_workflow_are_named(self):
        self.write(".github/workflows/check.yml", "one\n")
        self.write(".github/workflows/new.yml", "one\n")
        rows = self.rows(self.commit("Workflows"))
        self.assertEqual((False, [".github/workflows/check.yml", ".github/workflows/new.yml"]), rows["workflows"])

    def test_an_author_and_a_trailer_with_another_address_are_found(self):
        self.write("a.txt", "a\n")
        first = self.commit("One", mail=OTHER)
        self.write("b.txt", "b\n")
        second = self.commit(f"Two\n\nCo-Authored-By: Someone <{OTHER}>")
        self.write("c.txt", "c\n")
        head = self.commit("Three\n\nCo-Authored-By: A tool <noreply@anthropic.com>")
        right, details = self.rows(head)["addresses"]
        self.assertFalse(right)
        self.assertEqual({f"{second[:7]} (trailer)", f"{first[:7]} (author)"}, set(details))
        self.assertNotIn(OTHER, str(details))

    def test_leaks_are_found_where_they_stand(self):
        self.write("docs/engineering.md", f"one\nin {HOME}\ntwo\nsee hidden_plans\n")
        self.write("hidden_plans.txt", "nothing\n")
        head = self.commit(f"Read {HOME}")
        right, details = self.rows(head, texts=[("the title", "Fine"), ("the description", f"ask {OTHER}")])["hygiene"]
        self.assertFalse(right)
        self.assertEqual(["docs/engineering.md:2 has a local path", "docs/engineering.md:4 has a private repository",
                          "the name of a file has a private repository", "the description has a mail address", "a commit message has a local path"], details)

    def test_only_added_lines_count(self):
        self.git("switch", "-q", "main")
        self.write("notes.txt", f"{HOME}\nrest\n")
        base = self.commit("Notes")
        self.git("switch", "-q", "-C", "work")
        self.write("notes.txt", "rest\n")
        self.assertEqual([], self.off(self.commit("Remove it"), base))

    def test_an_added_line_that_looks_like_a_header_is_read(self):
        self.write("a.txt", f"++ b/{HOME}\n-- x\n")
        self.assertEqual(["a.txt:1 has a local path"], self.rows(self.commit("Odd"))["hygiene"][1])

    def test_names_that_nobody_can_see_are_not_called_clean(self):
        self.write("a.txt", "a\n")
        self.assertEqual(["hygiene"], self.off(self.commit("One"), private=[]))

    def test_a_carriage_return_does_not_hide_the_rest_of_a_line(self):
        self.write("a.txt", f"ok\r{HOME}\nok\rdiff --git a b\n{OTHER}\n")
        self.assertEqual(["a.txt:1 has a local path", "a.txt:3 has a mail address"], self.rows(self.commit("Odd"))["hygiene"][1])

    def test_text_that_git_calls_binary_is_read(self):
        self.write("a.cs", f"\0\n{HOME}\n")
        self.write("b.txt", f"one\n{HOME}\n".encode("utf-16"))
        self.write("c.txt", f"{HOME}\n")
        self.write(".gitattributes", "c.txt -diff\nd.txt binary\n")
        self.write("d.txt", f"{HOME}\n")
        self.assertEqual([f"{name} has a local path" for name in ("a.cs:2", "b.txt:2", "c.txt:1", "d.txt:1")], self.rows(self.commit("Odd"))["hygiene"][1])

    def test_a_trailer_hides_nothing(self):
        for trailer, names in {f"Signed-off-by: {OTHER}": ["addresses", "hygiene"], "Signed-off-by: me@computer": ["addresses"],
                               f"Reviewed-by: Hidden_Plans {HOME}": ["hygiene"], f"Co-authored-by: A <{NOREPLY}>": []}.items():
            self.write("a.txt", trailer.replace(OTHER, "").replace(HOME, "").replace("Hidden_Plans", ""))
            head = self.commit(f"One\n\n{trailer}")
            self.assertEqual(names, self.off(head, self.git("rev-parse", "HEAD~1")), trailer)
        self.assertEqual(["hygiene"], self.off(head, self.git("rev-parse", "HEAD~1"), texts=[("the description", f"Co-authored-by: X <{OTHER}>")]))

    def test_the_name_of_an_author_is_read(self):
        self.write("a.txt", "a\n")
        self.git("add", "-A")
        self.git("-c", "user.name=x", "commit", "-q", "-m", "One", f"--author={OTHER} <{NOREPLY}>")
        self.assertEqual(["the name of an author has a mail address"], self.rows(self.git("rev-parse", "HEAD"))["hygiene"][1])

    def test_a_picture_is_said_to_be_unread(self):
        self.write("a.png", b"\0\1\2")
        right, details = self.rows(self.commit("Picture"))["hygiene"]
        self.assertEqual((True, ["not read: a.png"]), (right, details))

    def test_a_change_across_the_halves_names_the_fewer_files(self):
        for name in ("src/Hosts/Desk/Board.cs", "src/Hosts/Desktop/Convoy.cs", "src/Simulation/Rules.cs", "docs/engineering.md"):
            self.write(name, "new\n")
        self.assertEqual((False, ["src/Simulation/Rules.cs"]), self.rows(self.commit("Both"))["halves"])

    def test_a_change_of_the_check_is_shown_and_not_refused(self):
        self.write("tools/check.sh", "exit 0\n")
        self.assertEqual((None, ["tools/check.sh"]), self.rows(self.commit("Check"))["checks"])

    def test_a_file_is_compared_with_that_of_a_commit_which_may_have_none(self):
        self.assertTrue(gate.is_that_of(self.repo, self.base, "docs/engineering.md"))
        self.write("docs/engineering.md", "other\n")
        self.write("new.txt", "new\n")
        self.assertFalse(gate.is_that_of(self.repo, self.base, "docs/engineering.md"))
        self.assertFalse(gate.is_that_of(self.repo, self.base, "new.txt"))

    def compared(self, main, head):
        """Compare two commits with a dotnet that knows only what the test tells it."""
        self.write("dotnet", "#!/bin/sh\n[ $1 != build ] || { echo no such luck; exit $(cat code); }\ncat list\n")
        (self.repo / "dotnet").chmod(0o755)
        for name, (code, methods) in {"main": main, "head": head}.items():
            self.write("code", str(code))
            self.write("list", "\x1b[0m" + json.dumps([{"Class": "A", "Method": method, "DisplayName": method} for method in methods]) + "\x1b[0m")
            commit = self.commit(name)
            base = commit if name == "main" else base
        tree = self.repo.parent / "tree"
        self.git("worktree", "add", "--detach", str(tree), commit)
        with mock.patch.dict(os.environ, {"PATH": f"{self.repo}{os.pathsep}{os.environ['PATH']}"}):
            return gate.compare_tests(tree, base, dict(os.environ))

    def test_the_tests_of_main_are_listed_from_its_own_build(self):
        self.assertEqual(("tests", False, "1 cases are listed, 2 in main; 1 methods of main are gone", ["A.Two"]),
                         self.compared((0, ["One", "Two"]), (0, ["One"])))

    def test_a_main_that_does_not_build_is_a_finding_that_can_be_accepted(self):
        row = self.compared((1, ["One"]), (0, ["One"]))
        self.assertEqual(("tests", False), row[:2])
        self.assertIn("no such luck", str(row[3]))
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(0, gate.show([row], ["tests"]))

    def played(self, script, compare=None):
        """Run the check of a commit whose tools/check.sh is the given script."""
        self.write("tools/check.sh", script)
        head = self.commit("Check")
        (self.repo / "mine.txt").write_text("not committed")
        before = self.git("worktree", "list"), self.git("status", "--porcelain"), self.git("branch", "--list")
        rows = gate.play_check(self.repo, head, dict(os.environ), compare)
        self.assertEqual(before, (self.git("worktree", "list"), self.git("status", "--porcelain"), self.git("branch", "--list")))
        return rows

    def test_the_check_runs_beside_the_checkout_and_leaves_nothing(self):
        lines = "\n".join(f"echo {line}" for line in gate.OK_LINES)
        script = f"touch made\necho '   Unit  Total: 7, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0'\n{lines}\n"
        (_, same, said, _), (_, right, summary, details), compared = self.played(script, lambda tree: (tree / "made").exists())
        self.assertTrue(compared)
        self.assertEqual((True, f"{self.git('rev-parse', 'HEAD').strip()} was checked, the head of the pull request"), (same, said))
        self.assertEqual((True, "7 unit tests, 4 of 4 scenes, passed on try 1 of 3", ["try 1 of 3: ended with 0", *gate.OK_LINES]), (right, summary, details))

    def test_scenes_in_which_the_engine_crashed_are_played_again(self):
        lines = "\n".join(f"echo {line}" for line in gate.OK_LINES)
        crash = "echo ENGINE_CRASHED CONVOY_CHECK_OK\n"
        check = f"echo '   Unit  Total: 7, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0'\n{crash}echo 'scenes took 9 seconds and ended with 1.'\nexit 1\n"
        # It crashes until it was played as often as the number says.
        for good, right, result in ((2, True, "passed on try 3 of 3"), (3, False, "the engine crashed on try 3 of 3")):
            self.write("tools/scenes.sh", f"echo >>\"$TMPDIR_OF_TEST/{good}\"\n[[ $(wc -l <\"$TMPDIR_OF_TEST/{good}\") -ge {good} ]] || {{ {crash}exit 1; }}\n{lines}\n")
            with self.subTest(good), mock.patch.dict(os.environ, TMPDIR_OF_TEST=str(self.repo.parent)):
                rows = self.played(check, lambda tree: ("tests", True, "", []))
                self.assertEqual((right, result), (rows[1][1], rows[1][2].rsplit(", ", 1)[-1]))
                self.assertEqual(2, len((self.repo.parent / str(good)).read_text().splitlines()))
                if not right:
                    shutil.rmtree(Path(rows[1][3][-1].removeprefix("the whole output: ")).parent)

    def test_a_failed_check_keeps_its_output_and_nothing_else(self):
        [_, (_, right, _, details)] = self.played("echo broken\nexit 3\n", lambda tree: self.fail("a failed check has nothing to compare"))
        self.assertFalse(right)
        self.assertIn("tools/check.sh ended with 3", details)
        log = Path(details[-1].removeprefix("the whole output: "))
        self.addCleanup(lambda: (log.unlink(), log.parent.rmdir()))
        self.assertEqual("broken\n", log.read_text())
        self.assertEqual([log], list(log.parent.iterdir()))


    def test_the_app_is_packaged_in_a_folder_where_nothing_was_built(self):
        (self.repo / ".git/info/exclude").write_text("built\n")
        self.write("built", "left over from an earlier build")
        script = "[[ ! -e built ]] || exit 4\nmkdir built\necho 'PACKAGE_OK build/App.app'\n"
        for more, right, said in (("", True, "the app was built and passed its checks"), ("exit 3\n", False, "tools/package.sh ended with 3")):
            with self.subTest(more):
                self.write("tools/package.sh", script + more)
                head, before = self.commit("Package"), self.git("worktree", "list")
                name, judged, summary, details = gate.play_package(self.repo, head, dict(os.environ))
                self.assertEqual(("package", right, said), (name, judged, summary.rsplit(", ", 1)[0]))
                self.assertEqual(before, self.git("worktree", "list"))
                if right:
                    self.assertEqual([], details)
                else:
                    log = Path(details[-1].removeprefix("the whole output: "))
                    self.addCleanup(lambda: (log.unlink(), log.parent.rmdir()))
                    self.assertEqual([log], list(log.parent.iterdir()))

    @unittest.skipIf(sys.platform == "win32", "needs process groups")
    def test_an_ended_gate_ends_what_its_script_started(self):
        # The script waits for a program that it started, as package.sh does for the engine.
        self.write("inner.sh", "sleep 60 &\necho $! >pid.new\nmv pid.new pid\nwait\n")
        self.write("outer.sh", "trap 'echo >cleaned' EXIT\nbash inner.sh\n")
        code = ("import os, signal, sys; from pathlib import Path; sys.path.insert(0, sys.argv[1]); import gate; signal.signal(signal.SIGTERM, lambda *_: sys.exit(143)); "
                "gate.play('outer.sh', Path.cwd(), dict(os.environ), Path('log'))")
        ran = subprocess.Popen([sys.executable, "-B", "-c", code, str(ROOT / "tools")], cwd=self.repo)
        self.addCleanup(lambda: ran.poll() is None and ran.kill())
        self.until(lambda: (self.repo / "pid").exists())
        started = int((self.repo / "pid").read_text())
        ran.terminate()
        self.assertEqual(143, ran.wait(20))
        self.assertTrue((self.repo / "cleaned").exists())
        self.until(lambda: subprocess.run(["ps", "-o", "stat=", "-p", str(started)], capture_output=True, text=True).stdout.strip()[:1] in ("", "Z"))

    def until(self, holds):
        end = time.monotonic() + 20
        while not holds():
            self.assertLess(time.monotonic(), end, "it took too long")
            time.sleep(0.05)

    def test_a_change_that_only_packaging_proves_is_named(self):
        self.write("src/Hosts/Desktop/project.godot", "autoload\n")
        self.write("src/Simulation/Rules.cs", "three\n")
        self.assertEqual(["src/Hosts/Desktop/project.godot"], gate.packaged(self.repo, self.base, self.commit("Autoload")))

    def test_a_check_of_another_commit_does_not_count(self):
        passed = "echo '   Unit  Total: 7, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0'\n" + "\n".join(f"echo {line}" for line in gate.OK_LINES)
        for script, summary in (("git checkout --quiet --detach HEAD~1", "was checked, and the head is"),
                                ("echo more >>tools/check.sh", "was checked with 1 files that differ from it")):
            with self.subTest(script):
                (name, right, said, _), (_, check, _, _) = self.played(f"{passed}\n{script}\nexit 0\n", lambda tree: self.fail("nothing to compare"))
                self.assertEqual(("commit", False, True), (name, right, check))
                self.assertIn(summary, said)

    def test_two_heads_stop_the_gate(self):
        head = "a" * 40
        with mock.patch.object(gate, "run", return_value=json.dumps({"headRefOid": head})):
            with mock.patch.object(gate, "git", return_value=f"{head}\trefs/pull/7/head\n"):
                self.assertEqual(head, gate.pull(7)["headRefOid"])
            with mock.patch.object(gate, "git", return_value=f"{'b' * 40}\trefs/pull/7/head\n"), self.assertRaises(gate.Stop):
                gate.pull(7)


class Parts(unittest.TestCase):
    GOOD = "\x1b[0m   Unit  Total: 401, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0\n" + "\n".join(gate.OK_LINES)

    def test_the_halves(self):
        for path, half in {"src/Hosts/Desktop/Sea.cs": "screens", "src/Hosts/Desk/Board.cs": "screens", "src/Hosts/Desk/LeaderFacts.cs": "rules",
                           "src/Hosts/Desk/RunFile.cs": "rules", "src/Hosts/Headless/Program.cs": "rules", "tests/Unit/DeskScreenTests.cs": "screens",
                           "tests/Unit/CargoTests.cs": "rules", "docs/play.md": "screens", "docs/play.md.txt": "rules", "docs/engineering.md": "shared", "docs/record/2026-12-30-0240-a.md": "shared"}.items():
            self.assertEqual(half, gate.half(path), path)

    def test_the_named_files_exist(self):
        for path in (*gate.SCREENS, *gate.NOT_SCREENS, *gate.SHARED, *gate.CHECKS, *gate.PACKAGED):
            self.assertTrue((ROOT / path).exists(), path)

    def test_what_may_be_said(self):
        for text in ("~/Library/Application Support/Godot", "/Applications/Godot_mono.app", NOREPLY, "a@example.com", "Hidden_Plansx", "/usr/bin", "uses: actions/checkout@3d3c42e"):
            self.assertEqual([], gate.leaks(text, PRIVATE), text)

    def test_what_may_not_be_said(self):
        for text, kind in {HOME: "a local path", "/ho" + "me/me/x": "a local path", "C:" + "\\Users\\me": "a local path", "/private" + "/tmp/x": "a local path", "/var" + "/folders/x": "a local path",
                           OTHER: "a mail address", "ghp" + "_" + "a" * 36: "something like a key", "x/Hidden_Plans#3": "a private repository"}.items():
            self.assertEqual([kind], gate.leaks(text, PRIVATE), text)

    def test_the_gate_can_be_read_by_itself(self):
        for path in ("tools/gate.py", "tests/gate_tests.py"):
            self.assertEqual([], [line for line in (ROOT / path).read_text().splitlines() if gate.leaks(line, PRIVATE) not in ([], ["a private repository"])], path)

    def test_a_good_check(self):
        self.assertEqual((True, "401 unit tests, 4 of 4 scenes"), gate.judge_check(self.GOOD, 0)[1:3])

    def test_a_check_that_ended_well_but_said_too_little_is_off(self):
        for output, status in {self.GOOD: 1, self.GOOD.replace("Total: 401", "Total: 0"): 0, self.GOOD.replace("Skipped: 0", "Skipped: 2"): 0,
                               self.GOOD.replace("Failed: 0", "Failed: 1"): 0, self.GOOD.replace("Not Run: 0", "Not Run: 1"): 0, "\n".join(gate.OK_LINES): 0,
                               self.GOOD.replace("CONVOY_CHECK_OK", "no CONVOY_CHECK_OK"): 0}.items():
            self.assertFalse(gate.judge_check(output, status)[1], output)

    def test_a_failed_part_is_named_with_its_last_lines(self):
        output = "\n".join(["build", "old", "format took 9 seconds and ended with 0.", *(f"line {n}" for n in range(20)), "unit took 30 seconds and ended with 1.",
                            "x" * 500, "turn took 4 seconds and ended with 2.", "Failed: unit turn"])
        said = gate.failed_parts(output)
        self.assertEqual(["the part 'unit' failed. Its last lines:", *(f"  line {n}" for n in range(12, 20)), "the part 'turn' failed. Its last lines:", "  " + "x" * 200], said)
        self.assertEqual(["no part says that it failed. The last lines:", "  error CS1002: ; expected"], gate.failed_parts("error CS1002: ; expected\n"))
        self.assertTrue(set(said) <= set(gate.judge_check(output, 1)[3]))

    CRASH = "ENGINE_CRASHED CONVOY_CHECK_OK\nscenes took 300 seconds and ended with 1."

    def test_only_a_crash_and_nothing_else_is_called_one(self):
        self.assertEqual(["CONVOY_CHECK_OK"], gate.crashed(f"format took 3 seconds and ended with 0.\n{self.CRASH}"))
        for other in (f"SCENE_FAILED WORLD_CHECK_OK\n{self.CRASH}", f"{self.CRASH}\nunit took 3 seconds and ended with 1.", "Disposable not registered\nscenes took 9 seconds and ended with 1.", self.GOOD):
            self.assertEqual([], gate.crashed(other), other)

    def test_only_the_last_try_counts_and_every_try_is_named(self):
        # The first try got as far as every OK line, and still says nothing.
        first = f"{self.GOOD}\n{self.CRASH}", 1
        scenes = "\n".join(gate.OK_LINES)
        _, right, summary, details = gate.judge_tries([first, (scenes, 0)])
        self.assertEqual((True, "401 unit tests, 4 of 4 scenes, passed on try 2 of 3"), (right, summary))
        self.assertEqual(["try 1 of 3: the engine crashed in CONVOY_CHECK_OK", "try 2 of 3: ended with 0"], details[:2])
        for tries, result in (([first] * 3, "the engine crashed on try 3 of 3"), ([first, ("SCENE_FAILED UI_CHECK_OK\nscenes took 9 seconds and ended with 1.", 1)], "failed on try 2 of 3"),
                              ([first, ("CONVOY_SCENE_OK", 0)], "failed on try 2 of 3"), ([("", 1)], "failed on try 1 of 3")):
            _, right, summary, _ = gate.judge_tries(tries)
            self.assertEqual((False, result), (right, summary.rsplit(", ", 1)[-1]))

    def test_a_package_needs_its_last_line_and_a_crash_is_named(self):
        crash = "ENGINE_CRASHED CONVOY_CHECK_OK"
        for output, status, right, said in (("PACKAGE_OK a", 0, True, "passed its checks"), ("done", 0, False, "ended with 0"), ("PACKAGE_OK a", 1, False, "ended with 1"),
                                            (crash, 1, False, "the engine crashed in CONVOY_CHECK_OK"), (f"{crash}\nSCENE_FAILED UI_CHECK_OK", 1, False, "ended with 1")):
            _, judged, summary, details = gate.judge_package(output, status, 200)
            self.assertEqual((right, right), (judged, not details), output)
            self.assertIn(said, summary)
        details = gate.judge_package("\n".join(["\x1b[31mERROR: no script", *(f"step {n}" for n in range(20))]), 1, 9)[3]
        self.assertEqual(["  ERROR: no script", *(f"  step {n}" for n in range(12, 20))], details)

    @unittest.skipIf(sys.platform == "win32", "needs bash")
    def test_a_scene_says_whether_the_engine_crashed(self):
        crash = "Fatal error. Invalid Program: attempted to call a UnmanagedCallersOnly method from managed code."
        for script, status, said in ((f"echo READY; echo '{crash}'; exit 134", 134, "ENGINE_CRASHED"), (f"echo '{crash}'; exit 134", 134, "ENGINE_CRASHED"),
                                     ("echo 'ERROR: System.ArgumentException: Disposable not registered.'; exit 134", 134, "ENGINE_CRASHED"), ("kill -SEGV $$", 139, "ENGINE_CRASHED"),
                                     (f"echo 'ERROR: Failed: the map is empty.'; echo '{crash}'; exit 134", 134, "SCENE_FAILED"), ("echo READY; exit 3", 3, "SCENE_FAILED"),
                                     (f"for i in {{1..5000}}; do echo 'ERROR: Failed: the map is empty.'; done; echo '{crash}'; exit 134", 134, "SCENE_FAILED"),
                                     ("echo 'Unhandled exception. System.Exception: no'; exit 139", 139, "SCENE_FAILED"), ("echo 'signal 110'; exit 1", 1, "SCENE_FAILED"),
                                     ("printf 'no end of this line'; exit 1", 1, "SCENE_FAILED"), ("exit 0", 1, "SCENE_FAILED")):
            with self.subTest(script), tempfile.TemporaryDirectory() as folder:
                app = Path(folder) / "app"
                app.write_text(f'#!/bin/bash\n: >"$HOME/used"\n{script}\n')
                app.chmod(0o755)
                ran = subprocess.run(["bash", ROOT / "tools/scene.sh", "READY"], env={**os.environ, "APP": str(app), "LIMIT": "20", "WINDOW": "0"}, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
                self.assertEqual((status, f"{said} READY"), (ran.returncode, ran.stdout.splitlines()[-1]), ran.stdout[-500:])

    def test_fewer_tests_than_main_are_off_and_a_new_name_is_shown(self):
        main = [("A.One", "One"), ("A.Two", "Two(1)"), ("A.Two", "Two(2)")]
        for head, right, gone in [(main, True, []), ([*main, ("A.Three", "Three")], True, []), (main[:2], False, []),
                                  ([("A.New", "New"), *main[1:]], None, ["A.One"]), (main[1:], False, ["A.One"])]:
            self.assertEqual((right, gone), gate.judge_tests(main, head)[1::2], head)

    def test_only_an_accepted_finding_is_not_counted(self):
        rows = [("deletions", False, "s", []), ("addresses", False, "s", []), ("checks", None, "s", []), ("main", True, "s", [])]
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(2, gate.show(rows, []))
            self.assertEqual(1, gate.show(rows, ["deletions"]))


class Record(unittest.TestCase):
    """The engineering record. An entry is a file of its own, so that two pull requests do not conflict."""

    def test_no_entry_is_added_to_the_old_file(self):
        entries = [line for line in (ROOT / "docs/engineering.md").read_text(encoding="utf-8").splitlines() if line.startswith("## 20")]
        self.assertLessEqual(len(entries), 60, "Move your entry to a file, see docs/record/README.md")

    def test_the_files_sort_by_time(self):
        for path in (ROOT / "docs/record").iterdir():
            if path.name != "README.md":
                time = re.fullmatch(r"(\d{4}-\d\d-\d\d-\d{4})(-[a-z0-9]+)+\.md", path.name)
                self.assertTrue(time, f"{path.name}: see docs/record/README.md")
                datetime.strptime(time[1], "%Y-%m-%d-%H%M")
                self.assertTrue(path.read_text(encoding="utf-8").startswith("# "), path.name)

    def test_the_links_lead_somewhere(self):
        # An entry that is moved here from the old file keeps links that no longer fit.
        for path in (ROOT / "docs/record").iterdir():
            for link in re.findall(r"\]\((?!https?:|#)([^)#]+)", path.read_text(encoding="utf-8")):
                self.assertTrue((path.parent / link).exists(), f"{path.name} links to {link}, which is not there")


if __name__ == "__main__":
    unittest.main()
