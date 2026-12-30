#!/usr/bin/env python3
"""Say on one screen whether a pull request can be merged. It never merges, and writes nothing to GitHub.

Usage: python3 tools/gate.py <pull request number> [--quick | --package] [--accept NAME ...]

It takes its turn with the other checks on this computer (tools/turn.py). CHECK_TURN=off does not wait.
If the engine crashes in the scenes and nothing else is wrong, they are played again, three times at most in all. Only a run
that ends with 0 counts, and the last line says on which try that was.
The check runs in a new folder that is removed afterwards. The row "commit" is what that folder held.
Run it from an up-to-date main, so that a pull request cannot change the gate that judges it.
It needs git, the GitHub command line tool gh with a login, and what tools/check.sh needs.
Exit 0: nothing is off. 1: something is off, or the check was not run. 2: the gate could not do its work.

--package also builds the app in another new folder and runs its checks, tools/package.sh. It needs a Mac with Apple Silicon.
          It takes minutes, so it is only done on request. The gate says when a pull request changes what only this proves.
--quick   leaves out tools/check.sh. The result is then never 0.
--accept  names a finding that you looked at and accept: workflows, deletions, tests, halves or fork.
          Deletions are also the files that were emptied.
"""
import argparse
import json
import os
from pathlib import Path
import platform
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time

import turn

ROOT = Path(__file__).resolve().parents[1]

# Two people work on two halves of the files, so that their pull requests do not meet.
# What is not named here belongs to the other half, the rules.
SCREENS = ("src/Hosts/Desktop/", "src/Hosts/Desk/", "docs/play.md", "docs/hand-test.md",
           "tests/Unit/DeskScreenTests.cs", "tests/Unit/DeskTests.cs", "tests/Unit/MapNamesTests.cs",
           "tests/Unit/PacerTests.cs", "tests/Unit/PortMapTests.cs")
NOT_SCREENS = ("src/Hosts/Desk/LeaderFacts.cs", "src/Hosts/Desk/RunFile.cs")
SHARED = ("docs/engineering.md", "docs/record/")

# What decides whether the check passes. A change here deserves a look, and is not a fault.
CHECKS = ("tools/", "tests/check.py", "tests/compare.py", "tests/gate_tests.py", "tests/turn_tests.py", "src/BannedSymbols.txt", "Directory.Build.props", "global.json")
# Only these are not read. Everything else is, whatever git takes it for.
MEDIA = (".png", ".jpg", ".jpeg", ".webp", ".ico", ".ogg", ".wav", ".mp3", ".ttf", ".otf", ".glb")
OK_LINES = ("CONVOY_SCENE_OK", "UI_CHECK_OK", "CONVOY_CHECK_OK", "WORLD_CHECK_OK")

# How much of a failed part is shown.
LAST = 8
# How often the scenes are played if the engine crashes in them. Every try is named.
TRIES = 3
# What only packaging proves: the export, and what the engine loads before the scripts are built.
PACKAGED = ("tools/package.sh", "global.json", "Directory.Build.props", "src/Hosts/Desktop/project.godot", "src/Hosts/Desktop/export_presets.cfg", "src/Hosts/Desktop/Desktop.csproj",
            "src/Hosts/Desktop/Desktop.sln", "src/Hosts/Desktop/ConvoyNotices.cs", "src/Hosts/Desktop/ConvoyCheckNotices.cs")

ACCEPTABLE = ("workflows", "deletions", "tests", "halves", "fork")
PUBLIC_MAIL = re.compile(r"[^@]+@users\.noreply\.github\.com|noreply@(github|anthropic)\.com|[^@]+@([\w-]+\.)*example(\.(com|org|net))?|[^@]+@[\w.-]+\.(invalid|test)", re.I)
MAIL = re.compile(r"[\w.+-]+@[\w-]+(?:\.[\w-]+)*\.[A-Za-z]{2,}")
LOCAL_PATH = re.compile(r"/Users/\w|/home/\w|/private/(?:tmp|var)/|/var/folders/\w|[A-Za-z]:\\+Users\\", re.I)
TRAILER = re.compile(r"^[\w-]+-by:.*$", re.I | re.M)
SECRET = re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY|\bgh[pousr]_\w{20}|\bgithub_pat_\w{20}|\bAKIA[0-9A-Z]{16}\b")


class Stop(Exception):
    """The gate could not do its work."""


def run(*command, cwd=ROOT, env=None):
    ran = subprocess.run(command, cwd=cwd, env=env, capture_output=True)
    # Decoded here, because text=True would make a line of its own of what follows a carriage return.
    out, error = (stream.decode("utf-8", "replace") for stream in (ran.stdout, ran.stderr))
    if ran.returncode:
        raise Stop(f"{' '.join(command[:3])} failed: {(error or out).strip()[-400:]}")
    return out


def git(*arguments, cwd=ROOT):
    return run("git", *arguments, cwd=cwd)


def is_that_of(repo, commit, path):
    """Whether the file on disk is the one of the commit, which may have none."""
    kept = git("ls-tree", "--object-only", commit, "--", path, cwd=repo).strip()
    return kept == git("hash-object", "--", path, cwd=repo).strip()


def emptied(repo, base, head, paths):
    """Those of the paths that held something in main and hold nothing now, or only blanks."""
    start = git("merge-base", base, head, cwd=repo).strip()
    sizes = []
    for commit in (start, head):
        rows = [row.split("\t", 1) for row in git("ls-tree", "-r", "-l", "-z", commit, cwd=repo).split("\0") if row]
        # A submodule has no size.
        sizes.append({path: int(about.split()[3]) for about, path in rows if about.split()[3] != "-"})
    before, after = sizes
    # A file of only blanks is small. The mark at the start of some text files is a blank too.
    small = [path for path in paths if before.get(path) and after.get(path, 10_000) < 10_000]
    return [path for path in small if not git("show", f"{head}:{path}", cwd=repo).strip("\ufeff \t\r\n") and git("show", f"{start}:{path}", cwd=repo).strip("\ufeff \t\r\n")]


def half(path):
    if path.startswith(SHARED):
        return "shared"
    if path in NOT_SCREENS:
        return "rules"
    return "screens" if any(path == name or name.endswith("/") and path.startswith(name) for name in SCREENS) else "rules"


def crossing(paths):
    """The half with more files, and the files outside it."""
    halves = {"screens": [], "rules": []}
    for path in paths:
        if half(path) != "shared":
            halves[half(path)].append(path)
    main, other = sorted(halves, key=lambda name: len(halves[name]), reverse=True)
    return main if halves[main] else "shared", halves[other]


def leaks(text, private=()):
    """What one line must not say in public. The kinds are named and the text is not, so that a report can be passed on."""
    # UTF-16 has a zero byte beside each plain letter.
    text = text.replace("\0", "")
    found = []
    if LOCAL_PATH.search(text):
        found.append("a local path")
    if any(not PUBLIC_MAIL.fullmatch(mail) for mail in MAIL.findall(text)):
        found.append("a mail address")
    if SECRET.search(text):
        found.append("something like a key")
    if any(re.search(rf"(?<![\w-]){re.escape(name)}(?![\w-])", text, re.I) for name in private):
        found.append("a private repository")
    return found


def added_lines(diff):
    """Path, line number and text of each added line of `git diff -U0` output, and the name of each file."""
    path, number, header = None, 0, False
    for line in diff.split("\n"):
        if line.startswith("diff --git "):
            header = True
        elif header and line.startswith("+++ "):
            path = line[4:].rstrip("\t")
            path = None if path == "/dev/null" else path.removeprefix("b/")
        elif line.startswith("@@ "):
            header = False
            number = int(re.match(r"@@ -\S+ \+(\d+)", line).group(1))
        elif not header and line.startswith("+"):
            yield path, number, line[1:]
            number += 1


def addresses(repo, base, head):
    """Commits whose author, committer or co-author shows an address that is not a noreply one."""
    found = []
    for entry in git("log", "-z", "--format=%h%n%ae%n%ce%n%B", f"{base}..{head}", cwd=repo).split("\0"):
        if not entry.strip():
            continue
        commit, author, committer, message = (entry.lstrip("\n").split("\n", 3) + [""])[:4]
        # Those in brackets, and those without.
        others = [mail for line in TRAILER.findall(message) for mail in re.findall(r"<([^<>]*)>|([^\s<>,;]+@[^\s<>,;]+)", line) for mail in mail if mail]
        roles = [role for role, mail in [("author", author), ("committer", committer), *(("trailer", mail) for mail in others)]
                 if not PUBLIC_MAIL.fullmatch(mail)]
        if roles:
            found.append(f"{commit} ({', '.join(dict.fromkeys(roles))})")
    return found


def inspect(repo, base, head, private, texts=()):
    """The findings that need only the two commits, as rows of name, whether it is right, summary and details."""
    rows = []
    missing = int(git("rev-list", "--count", f"{head}..{base}", cwd=repo))
    rows.append(("main", not missing, "the head contains main" if not missing else f"the head lacks {missing} commits of main", []))

    changes = f"{base}...{head}"
    # A renamed file is one that was deleted and one that was added.
    paths = [path for path in git("diff", "-z", "--no-renames", "--name-only", changes, cwd=repo).split("\0") if path]
    if not paths:
        rows.append(("files", False, "the pull request changes nothing", []))
    workflows = [path for path in git("diff", "-z", "--no-renames", "--name-only", base, head, "--", ".github", cwd=repo).split("\0") if path]
    rows.append(("workflows", not workflows, f"{len(workflows)} files of .github differ from main" if workflows else ".github is that of main", workflows))
    gone = [path for path in git("diff", "-z", "--no-renames", "--diff-filter=D", "--name-only", changes, cwd=repo).split("\0") if path]
    hollow = emptied(repo, base, head, paths)
    rows.append(("deletions", not gone + hollow, f"{len(gone)} files of main are deleted, {len(hollow)} emptied" if gone + hollow else "no file of main is deleted or emptied",
                 gone + [f"{path} (emptied)" for path in hollow]))
    found = addresses(repo, base, head)
    rows.append(("addresses", not found, f"{len(found)} commits show another address" if found else "every commit has a noreply address", found))

    said, count = [], 0
    diff = git("-c", "core.quotePath=false", "diff", "-U0", "--no-renames", "--no-color", "--no-ext-diff", "--no-textconv", "--text",
               "--src-prefix=a/", "--dst-prefix=b/", changes, "--", ".", *(f":(exclude,icase)*{ending}" for ending in MEDIA), cwd=repo)
    for path, number, text in added_lines(diff):
        count += 1
        said += [f"{path}:{number} has {kind}" for kind in leaks(text, private)]
    said += [f"the name of a file has {kind}" for path in paths for kind in leaks(path, private)]
    for name, text in [*texts, ("a commit message", git("log", "--format=%B", f"{base}..{head}", cwd=repo)),
                       ("the name of an author", git("log", "--format=%an%n%cn", f"{base}..{head}", cwd=repo))]:
        said += [f"{name} has {kind}" for kind in dict.fromkeys(kind for line in text.splitlines() for kind in leaks(line, private))]
    if not private:
        said.append("no private repository is visible to this login, so their names were not looked for")
    media = [path for path in paths if path.lower().endswith(MEDIA) and path not in gone]
    unread = f"; {len(media)} pictures, sounds or fonts not read" if media else ""
    rows.append(("hygiene", not said, (f"{len(said)} findings" if said else "clean") + f" in {count} added lines{unread}", said + [f"not read: {path}" for path in media]))

    main, others = crossing(paths)
    rows.append(("halves", not others, f"{len(others)} files lie outside the half '{main}'" if others else f"all files lie in the half '{main}'", others))
    changed = [path for path in paths if any(path == name or name.endswith("/") and path.startswith(name) for name in CHECKS)]
    rows.append(("checks", None if changed else True, f"{len(changed)} files of the check itself change: read them" if changed else "the check itself is that of main", changed))
    return rows


def parts(output):
    """The lines that say something, and for each part of tools/check.sh the line at which it ended and with what."""
    lines = [line for line in output.splitlines() if line.strip()]
    return lines, {match[1]: (at, match[2]) for at, line in enumerate(lines) if (match := re.fullmatch(r"(\w+) took \d+ seconds and ended with (\d+)\.", line))}


def crashed(output):
    """The scenes in which the engine crashed, if nothing else was wrong. Such a run says nothing, good or bad."""
    lines, ends = parts(output)
    scenes = [line.split(" ", 1)[1] for line in lines if line.startswith("ENGINE_CRASHED ")]
    alone = [name for name, (_, status) in ends.items() if status != "0"] == ["scenes"] and not any(line.startswith("SCENE_FAILED ") for line in lines)
    return scenes if alone else []


def failed_parts(output):
    """Which parts of tools/check.sh failed, and the last lines of each."""
    lines, ends = parts(output)
    said = []
    # Before the parts start, whatever came last says what is wrong.
    for name in [name for name, (_, status) in ends.items() if status != "0"] or [None]:
        end = ends[name][0] if name else len(lines)
        begin = max([at + 1 for at, _ in ends.values() if at < end], default=0)
        said.append(f"the part '{name}' failed. Its last lines:" if name else "no part says that it failed. The last lines:")
        said += [f"  {line[:200]}" for line in lines[max(begin, end - LAST):end]]
    return said


def judge_tries(tries):
    """The row for a whole check and, if the engine crashed in it, for the runs of the scenes alone that followed. Only the last one counts."""
    output, status = tries[-1]
    if len(tries) > 1:
        # The scenes alone do not count the unit tests again.
        output = "\n".join([line for line in tries[0][0].splitlines() if "Total: " in line] + [output])
    name, right, summary, details = judge_check(output, status)
    endings = [f"try {number} of {TRIES}: " + (f"the engine crashed in {', '.join(scenes)}" if (scenes := crashed(said)) else "failed" if ended else "ended with 0")
               for number, (said, ended) in enumerate(tries, 1)]
    result = "passed" if right else "the engine crashed" if crashed(output) else "failed"
    return name, right, f"{summary}, {result} on try {len(tries)} of {TRIES}", endings + details


def judge_check(output, status):
    """The row for a run of tools/check.sh. A part that said nothing did not pass."""
    output = re.sub(r"\x1b\[[0-9;]*m", "", output)
    totals = re.findall(r"Total: (\d+), Errors: (\d+), Failed: (\d+), Skipped: (\d+), Not Run: (\d+)", output)
    tests = [int(value) for value in totals[-1]] if totals else None
    lines = set(output.splitlines())
    missing = [line for line in OK_LINES if line not in lines]
    wrong = []
    if status:
        wrong.append(f"tools/check.sh ended with {status}")
        wrong += failed_parts(output)
    if not tests or not tests[0]:
        wrong.append("no count of unit tests")
    elif any(tests[1:]):
        wrong.append("errors {1}, failed {2}, skipped {3}, not run {4}".format(*tests))
    wrong += [f"no line {line}" for line in missing]
    summary = f"{tests[0] if tests else 'no'} unit tests, {len(OK_LINES) - len(missing)} of {len(OK_LINES)} scenes"
    return "check", not wrong, summary, wrong or list(OK_LINES)


def judge_tests(main, head):
    """The row that compares the tests of two commits, each as a list of pairs of method and case."""
    gone = sorted({method for method, _ in main} - {method for method, _ in head})
    summary = f"{len(head)} cases are listed, {len(main)} in main" + (f"; {len(gone)} methods of main are gone" if gone else "")
    # A method that is gone may have a new name. Fewer cases are fewer tests.
    return "tests", False if len(head) < len(main) else None if gone else True, summary, gone


def listed(tree, environment):
    """The unit tests that a built tree has, without running them. Cases that a test makes only when it runs are not among them."""
    said = run("dotnet", "run", "--project", "tests/Unit", "--no-build", "--", "-preEnumerateTheories", "-list", "full/json", cwd=tree, env=environment)
    said = re.sub(r"\x1b\[[0-9;]*m", "", said)
    try:
        return [(f"{test['Class']}.{test['Method']}", test["DisplayName"]) for test in json.loads(said[said.index("["):])]
    except (ValueError, KeyError, TypeError) as error:
        raise Stop(f"the list of unit tests could not be read: {error}") from None


def judge_commit(tree, head):
    """The row that says which commit the folder of the check holds after it. Read there, not taken from what was asked for."""
    commit = git("rev-parse", "HEAD", cwd=tree).strip()
    changed = [row[3:] for row in git("status", "--porcelain", "--untracked-files=no", cwd=tree).splitlines()]
    if commit != head:
        return "commit", False, f"{commit} was checked, and the head is {head}", changed
    if changed:
        return "commit", False, f"{commit} was checked with {len(changed)} files that differ from it", changed
    return "commit", True, f"{commit} was checked, the head of the pull request", []


def compare_tests(tree, base, environment):
    """List the tests of the head, which the check has built, and then those of main in the same tree."""
    head = listed(tree, environment)
    try:
        git("checkout", "--quiet", "--force", "--detach", base, cwd=tree)
        run("dotnet", "build", "tests/Unit", cwd=tree, env=environment)
        main = listed(tree, environment)
    except Stop as stop:
        # So that a pull request that repairs main can be accepted.
        return "tests", False, "those of main could not be listed", str(stop).splitlines()[-5:]
    return judge_tests(main, head)


def tool(name, usual):
    """A program on the path, or in its usual place."""
    return shutil.which(name) or (usual if os.access(usual, os.X_OK) else None)


def check_environment():
    environment = {name: value for name, value in os.environ.items() if name not in ("APP", "WINDOW", "LIMIT", "MARITIME_WORLD")}
    dotnet = tool("dotnet", "/usr/local/share/dotnet/dotnet")
    if not dotnet:
        raise Stop("dotnet is not on the path.")
    environment["PATH"] = os.pathsep.join([str(Path(dotnet).parent), environment.get("PATH", "")])
    usual = "/Applications/Godot_mono.app/Contents/MacOS/Godot"
    environment.setdefault("GODOT", usual if os.access(usual, os.X_OK) else "")
    if not os.access(environment["GODOT"], os.X_OK):
        raise Stop("Set GODOT to the .NET executable.")
    # The gate takes the turn itself, so that its screen says whom it waits for.
    environment["CHECK_TURN"] = "held"
    return environment


def play(script, tree, environment, log):
    """What a script of that folder said, and how it ended. The log keeps it too."""
    with open(log, "ab") as out:
        begin = out.tell()
        ran = subprocess.Popen(["bash", script], cwd=tree, env=environment, stdin=subprocess.DEVNULL, stdout=out, stderr=subprocess.STDOUT, start_new_session=True)
        try:
            status = ran.wait()
        finally:
            # Asked and not forced, so that the script can clean up. All that it started is asked too, or an engine would run on beside the next check.
            if ran.poll() is None:
                os.killpg(ran.pid, signal.SIGTERM)
                ran.wait()
    return log.read_bytes()[begin:].decode("utf-8", "replace"), status


def play_check(repo, head, environment, compare=None):
    """Run tools/check.sh of the head in a new worktree, and if it passed what compare does there. Only what is made here is removed.

    If nothing but a crash of the engine was wrong, the scenes are played again there, with the same build."""
    folder = Path(tempfile.mkdtemp(prefix="gate-"))
    tree, log = folder / "tree", folder / "check.log"
    keep = True
    try:
        git("worktree", "add", "--detach", str(tree), head, cwd=repo)
        tries = [play("tools/check.sh", tree, environment, log)]
        while crashed(tries[-1][0]) and len(tries) < TRIES:
            started = time.monotonic()
            output, status = play("tools/scenes.sh", tree, environment, log)
            tries.append((f"{output}\nscenes took {time.monotonic() - started:.0f} seconds and ended with {status}.", status))
        name, right, summary, details = judge_tries(tries)
        keep = not right
        commit = judge_commit(tree, head)
        rows = [commit, (name, right, summary, details + ([f"the whole output: {log}"] if keep else []))]
        return rows + [compare(tree)] if right and commit[1] and compare else rows
    finally:
        if tree.exists():
            subprocess.run(["git", "worktree", "remove", "--force", str(tree)], cwd=repo, capture_output=True)
        if not keep or not log.exists():
            shutil.rmtree(folder, ignore_errors=True)


def packaged(repo, base, head):
    """The changed files of which only tools/package.sh proves that they are right."""
    return [path for path in git("diff", "--name-only", "-z", "--no-renames", base, head, cwd=repo).split("\0") if path in PACKAGED]


def judge_package(output, status, seconds):
    """The row for a run of tools/package.sh. It is not played again if the engine crashes, only named."""
    lines = [line for line in re.sub(r"\x1b\[[0-9;]*m", "", output).splitlines() if line.strip()]
    right = status == 0 and any(line.startswith("PACKAGE_OK ") for line in lines)
    scenes = [line.split(" ", 1)[1] for line in lines if line.startswith("ENGINE_CRASHED ")]
    said = "the app was built and passed its checks" if right else f"tools/package.sh ended with {status}"
    if not right and scenes and not any(line.startswith("SCENE_FAILED ") for line in lines):
        said = f"the engine crashed in {', '.join(scenes)}, run it again"
    # The engine goes on after an error, so the reason can stand far above the end.
    errors = [line for line in lines[:-LAST] if re.match(r"\s*(SCRIPT |USER )?ERROR:", line)][:LAST]
    return "package", right, f"{said}, {seconds:.0f} seconds", [] if right else [f"  {line[:200]}" for line in errors + lines[-LAST:]]


def play_package(repo, head, environment):
    """Run tools/package.sh of the head in a new worktree, in which nothing was built or imported, as in a fresh clone."""
    folder = Path(tempfile.mkdtemp(prefix="gate-"))
    tree, log = folder / "tree", folder / "package.log"
    keep = True
    try:
        git("worktree", "add", "--detach", str(tree), head, cwd=repo)
        started = time.monotonic()
        output, status = play("tools/package.sh", tree, environment, log)
        name, right, summary, details = judge_package(output, status, time.monotonic() - started)
        keep = not right
        return name, right, summary, details + ([f"the whole output: {log}"] if keep else [])
    finally:
        if tree.exists():
            subprocess.run(["git", "worktree", "remove", "--force", str(tree)], cwd=repo, capture_output=True)
        if not keep or not log.exists():
            shutil.rmtree(folder, ignore_errors=True)


def show(rows, accepted):
    """Print the rows. Returns how many are off."""
    off = 0
    for name, right, summary, details in rows:
        taken = right is False and name in accepted
        off += right is False and not taken
        print(f"{'ok  ' if right else 'look' if right is None else 'took' if taken else 'OFF '} {name:<10} {summary}")
        if right and name not in ("check", "package"):
            details = [line for line in details if line.startswith("not read")]
        # What a failed check said last is its reason, so none of it is left out.
        most = len(details) if name in ("check", "package") else 12
        for line in details[:most]:
            print(f"       {line}")
        if len(details) > most:
            print(f"       and {len(details) - most} more")
    return off


def pull(number):
    fields = "number,title,body,state,isDraft,baseRefName,headRefName,headRefOid,isCrossRepository"
    request = json.loads(run("gh", "pr", "view", str(number), "--json", fields))
    head = git("ls-remote", "--exit-code", "origin", f"refs/pull/{number}/head").split()[0]
    if head != request["headRefOid"]:
        raise Stop(f"GitHub names two heads, {request['headRefOid']} and {head}. A push may be on its way: run the gate again.")
    return request


def main_commit():
    return git("ls-remote", "--exit-code", "origin", "refs/heads/main").split()[0]


def private_names():
    owner = json.loads(run("gh", "repo", "view", "--json", "owner"))["owner"]["login"]
    return [repo["name"] for repo in json.loads(run("gh", "repo", "list", owner, "--visibility", "private", "--limit", "500", "--json", "name"))]


def main(arguments):
    parser = argparse.ArgumentParser(description="Say whether a pull request can be merged.")
    parser.add_argument("number", type=int)
    parser.add_argument("--quick", action="store_true", help="leave out tools/check.sh")
    parser.add_argument("--package", action="store_true", help="also run tools/package.sh")
    parser.add_argument("--accept", action="append", default=[], choices=ACCEPTABLE, help="a finding that you accept")
    options = parser.parse_args(arguments)
    if options.quick and options.package:
        parser.error("--quick runs nothing, so it cannot package.")
    if options.package and (platform.system(), platform.machine()) != ("Darwin", "arm64"):
        parser.error("--package needs a Mac with Apple Silicon.")
    environment = None if options.quick else check_environment()

    request, base = pull(options.number), main_commit()
    head = request["headRefOid"]
    # Commits are fetched by name of the commit, so nothing moves in this checkout and two gates cannot meet.
    git("fetch", "--quiet", "--no-tags", "origin", base, head)
    print(f"PR {request['number']}  {request['title']}\nhead {head}  {request['headRefName']}\nmain {base}")
    if request["isDraft"]:
        print("It is a draft.")
    rows = []
    if request["state"] != "OPEN" or request["baseRefName"] != "main":
        rows.append(("state", False, f"it is {request['state'].lower()} and goes to {request['baseRefName']}", []))
    foreign = request["isCrossRepository"]
    if foreign:
        rows.append(("fork", False, "the branch is in a fork: its code would run on this computer", []))
    if not all(is_that_of(ROOT, base, path) for path in ("tools/gate.py", "tools/turn.py")):
        rows.append(("gate", None, "this gate is not the one of main", []))
    rows += inspect(ROOT, base, head, private_names(), [("the title", request["title"]), ("the description", request["body"]), ("the branch", request["headRefName"])])
    touched = [] if options.package else packaged(ROOT, base, head)
    if touched:
        rows.append(("package", None, "not packaged, and files change that only packaging proves: add --package", touched))
    off, tried = show(rows, options.accept), ""
    sys.stdout.flush()

    if options.quick:
        off += show([("check", False, "not run", [])], [])
    elif foreign and "fork" not in options.accept:
        off += show([("check", False, "not run, because of the fork", [])], [])
    else:
        held = turn.take(f"The gate for {options.number}")
        try:
            rows = play_check(ROOT, head, environment, lambda tree: compare_tests(tree, base, environment))
            off += show(rows, options.accept)
            tried = next(" " + summary.rsplit(", ", 1)[-1] for name, _, summary, _ in rows if name == "check")
            sys.stdout.flush()
            if options.package:
                passed = all(right for name, right, _, _ in rows if name in ("commit", "check"))
                off += show([play_package(ROOT, head, environment) if passed else ("package", False, "not run, because the check failed", [])], [])
        finally:
            if held is not None:
                os.close(held)
        # The check takes minutes. What it says holds only for these two commits.
        if (pull(options.number)["headRefOid"], main_commit()) != (head, base):
            off += show([("moved", False, "the head or main moved meanwhile: run the gate again", [])], [])
    print((f"GATE_OFF {off}" if off else f"GATE_OK {head}") + tried)
    return 1 if off else 0


if __name__ == "__main__":
    # An ended gate removes its worktree too.
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(143))
    try:
        sys.exit(main(sys.argv[1:]))
    except (Stop, OSError) as error:
        print(f"GATE_STOPPED {error}", file=sys.stderr)
        sys.exit(2)
