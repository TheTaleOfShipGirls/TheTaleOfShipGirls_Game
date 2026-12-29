"""Tests of tools/turn.py. Each uses a lock file of its own, never the one that real checks wait for."""
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
RUN = """import sys; sys.path.insert(0, sys.argv[1]); import turn
from pathlib import Path
turn.LIMIT, lock = float(sys.argv[3]), Path(sys.argv[2])
take = turn.take
turn.take = lambda what: take(what, lock, turn.LIMIT, 60, 0.05)
sys.exit(turn.main(sys.argv[4:]))"""


class Turns(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder = Path(folder.name)
        self.lock = self.folder / "lock"

    def start(self, name, *command, limit=20, **more):
        environment = {key: value for key, value in os.environ.items() if key not in ("CI", "CHECK_TURN")} | more
        started = subprocess.Popen([sys.executable, "-B", "-c", RUN, str(ROOT / "tools"), str(self.lock), str(limit), name, *command],
                                   cwd=self.folder, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        self.addCleanup(self.end, started)
        return started

    @staticmethod
    def end(started):
        if started.poll() is None:
            started.kill()
        started.communicate()

    def holding(self, script="echo ready; exec sleep 30"):
        first = self.start("First", "bash", "-c", script)
        self.assertEqual("ready\n", first.stdout.readline())
        return first

    def test_the_command_runs_with_its_own_exit_and_knows_that_it_has_the_turn(self):
        done = self.start("One", "bash", "-c", "echo $CHECK_TURN; exit 7")
        self.assertEqual(("held\n", ""), done.communicate(timeout=20))
        self.assertEqual(7, done.returncode)

    def test_the_second_waits_names_the_first_and_then_runs(self):
        os.mkfifo(self.folder / "fifo")
        first = self.holding("echo ready; read -r line <fifo")
        second = self.start("Second", "echo", "ran")
        line = second.stderr.readline()
        self.assertIn(f"First in {self.folder.name} (process {first.pid}) has had it for 0 min", line)
        time.sleep(0.3)
        self.assertIsNone(second.poll())
        (self.folder / "fifo").write_text("go\n")
        out, error = second.communicate(timeout=20)
        self.assertEqual("ran\n", out)
        self.assertIn("It is the turn of Second", error)

    def test_a_killed_holder_gives_the_turn_back_though_its_child_lives(self):
        first = self.holding("sleep 30 >/dev/null 2>&1 & echo ready; echo $! >child; wait")
        self.addCleanup(lambda: os.kill(int((self.folder / "child").read_text()), signal.SIGKILL))
        second = self.start("Second", "echo", "ran")
        self.assertIn("Waiting", second.stderr.readline())
        first.kill()
        self.assertEqual("ran\n", second.communicate(timeout=20)[0])

    def test_after_the_limit_it_runs_beside_the_other(self):
        first = self.holding()
        out, error = self.start("Second", "bash", "-c", "echo $CHECK_TURN", limit=0.3).communicate(timeout=20)
        self.assertEqual("held\n", out)
        self.assertIn("Running beside it", error)
        self.assertIsNone(first.poll())

    def test_a_queue_of_checks_that_end_is_waited_for(self):
        # Together they take longer than the limit, and each far less, because a busy computer can add seconds to one.
        self.holding("echo ready; exec sleep 1.5")
        others = [self.start(f"Next {number}", "bash", "-c", "mkdir alone || exit 9; sleep 1.5; rmdir alone", limit=8) for number in range(6)]
        for other in others:
            other.communicate(timeout=60)
        self.assertEqual([0] * 6, [other.returncode for other in others])

    def test_a_broken_pipe_ends_the_command_as_it_would_without_a_turn(self):
        done = self.start("One", "bash", "-c", "yes | head -1; echo ${PIPESTATUS[0]}")
        self.assertEqual(("y\n141\n", ""), done.communicate(timeout=20))

    def test_a_holder_without_a_name_is_waited_for_up_to_the_limit(self):
        self.holding()
        self.lock.write_text("")
        out, error = self.start("Second", "echo", "ran", limit=0.5).communicate(timeout=20)
        self.assertEqual("ran\n", out)
        self.assertIn("Waiting for a turn: another check has it", error)
        self.assertIn("Running beside it", error)

    def test_who_does_not_want_to_wait_does_not(self):
        self.holding()
        for more in ({"CHECK_TURN": "off"}, {"CI": "true"}):
            self.assertEqual(("ran\n", ""), self.start("Second", "echo", "ran", **more).communicate(timeout=20))

    def test_a_deleted_lock_file_does_not_let_two_run(self):
        first = self.holding()
        second = self.start("Second", "bash", "-c", "echo ready; exec sleep 30")
        self.assertIn("Waiting", second.stderr.readline())
        self.lock.unlink()
        first.kill()
        self.assertEqual("ready\n", second.stdout.readline())
        self.assertIn("Second", self.start("Third", "true").stderr.readline())

    def test_a_file_that_cannot_be_opened_does_not_stop_the_check(self):
        self.lock.symlink_to(self.folder / "elsewhere")
        out, error = self.start("One", "echo", "ran").communicate(timeout=20)
        self.assertEqual("ran\n", out)
        self.assertIn("Running without one", error)
        self.assertFalse((self.folder / "elsewhere").exists())


if __name__ == "__main__":
    unittest.main()
