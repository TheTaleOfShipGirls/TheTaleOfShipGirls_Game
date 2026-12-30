#!/usr/bin/env python3
"""Let one whole check run at a time on this computer. Several at once make each of them slow.

Usage: python3 tools/turn.py NAME COMMAND ...

It waits for its turn, says who has it and since when, and then becomes the command. CHECK_TURN=off does not wait.
On a build server, where CI is set, there is nobody to wait for.

The turn is a lock that the system keeps for one process. It is free as soon as that process has ended, however it ended,
so nothing has to be cleaned up. What the process started does not hold it. If somebody has it for longer than LIMIT, the
command runs without a turn: a check is never refused for that. The other tools of the project use the same file.
"""
import errno
import fcntl
import json
import os
from pathlib import Path
import signal
import sys
import time

LOCK = Path(f"/tmp/ship-girls-checks-{os.getuid()}.lock")
LIMIT = 30 * 60


def say(text):
    try:
        print(text, file=sys.stderr, flush=True)
    except OSError:
        pass  # Nobody reads it. That is no reason not to run the check.


def lasted(seconds):
    return f"{int(seconds) // 60} min {int(seconds) % 60} s"


def holder(file):
    """Who has the turn, as a sentence, and since when, or None if the file does not say."""
    try:
        kept = json.loads(os.pread(file, 4096, 0))
        had = lasted(max(0, time.time() - kept["since"]))
        return f"{kept['what']} in {kept['where']} (process {kept['process']}) has had it for {had}", kept["since"]
    except (OSError, ValueError, KeyError, TypeError):
        return "another check has it", None


def locked(file):
    try:
        # This kind of lock stays when the process becomes another program, and is not passed on to what it starts.
        fcntl.lockf(file, fcntl.LOCK_EX | fcntl.LOCK_NB)
        return True
    except OSError as error:
        if error.errno in (errno.EACCES, errno.EAGAIN):
            return False
        raise


def take(what, path=LOCK, limit=LIMIT, every=60, step=1):
    """Wait for the turn. Returns the open file that keeps it, or None if there is none to wait for. Closing it gives the turn back."""
    if os.environ.get("CHECK_TURN") or os.environ.get("CI"):
        return None
    began, told, file = time.monotonic(), None, None
    seen, first = "nobody", 0
    try:
        while True:
            if file is None:
                file = os.open(path, os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
            if locked(file):
                # Somebody may have deleted the file meanwhile. Then this is not the lock that others see.
                try:
                    same = os.path.samestat(os.fstat(file), os.stat(path))
                except FileNotFoundError:
                    same = False
                if same:
                    break
                os.close(file)
                file = None
                continue
            waited = time.monotonic() - began
            who, since = holder(file)
            # A long queue of checks that all end is no reason to give up. One that does not end is. It must be seen
            # twice, because a new holder needs a moment to write its name over that of the last one.
            again = since == seen
            if not again:
                seen, first = since, waited
            if again and (waited - first if since is None else time.time() - since) >= limit:
                say(f"No turn after {lasted(waited)}: {who}. Running beside it.")
                os.close(file)
                return None
            if told is None or waited - told >= every:
                told = waited
                say(f"Waiting for a turn: {who}. CHECK_TURN=off does not wait.")
            time.sleep(step)
        os.ftruncate(file, 0)
        os.pwrite(file, json.dumps({"what": what, "where": Path.cwd().name, "process": os.getpid(), "since": time.time()}).encode(), 0)
        if told is not None:
            say(f"It is the turn of {what}, after {lasted(time.monotonic() - began)}.")
        return file
    except OSError as error:
        say(f"No turn can be taken ({error.strerror}). Running without one.")
        if file is not None:
            os.close(file)
        return None


def main(arguments):
    if len(arguments) < 2:
        say(__doc__)
        return 2
    file = take(arguments[0])
    if file is not None:
        os.set_inheritable(file, True)
    # What runs below must not wait for the turn that it runs in.
    os.environ["CHECK_TURN"] = "held"
    # Python ignores these two, and the command would go on ignoring them.
    for ignored in (signal.SIGPIPE, signal.SIGXFSZ):
        signal.signal(ignored, signal.SIG_DFL)
    os.execvp(arguments[1], arguments[1:])


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except KeyboardInterrupt:
        sys.exit(130)
