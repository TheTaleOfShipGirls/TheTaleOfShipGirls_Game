"""Checks the 32 comparison runs against values that the simulation does not know. Run tools/compare.sh.

The values in fixtures/convoy-expected.json follow from the rules. Work them out by hand when a rule changes.
The checksums and texts are pinned from a run that met the values."""
import hashlib
import json
from pathlib import Path
import sys

expected_path = Path(__file__).resolve().parent / "fixtures/convoy-expected.json"
DAYS = list(range(14400, 43201, 1440))
HOME = "st-a1"
MODES = [(decider, step, reload) for decider in ("player", "ai") for step in (7, 1440) for reload in (None, 14700)]


def values(run):
    """One run in the terms of the expected values. Lists show anything that happened twice."""
    seen = run["observed"]

    def rows(name, *fields):
        return [[row[field] for field in fields] for row in seen[name]]

    return {
        "charges": rows("departures", "ship", "minute", "fuel"),
        "arrivals": rows("arrivals", "ship", "minute", "station"),
        "delays": rows("delays", "convoy", "minute", "minutes"),
        "fuel": seen["fuel"],
        "places": seen["places"],
        "commitments": rows("commitments", "id", "kind", "by", "to", "due", "outcome", "isMakersFault", "isSettled"),
        "promises": rows("promises", "id", "deadline", "outcome", "asked", "supplied"),
        "letters": rows("letters", "id", "from", "to", "sent", "replyBy", "answer"),
        # Trust that never changed is not stored. It is 50.
        "trust": rows("trust", "from", "to", "value", "shown"),
        "journal": rows("journal", "person", "minute", "kind", "outcome", "reason"),
        "orders": rows("orders", "office", "number", "instructedBy", "askedLeader", "order", "minute", "result"),
    }


def place(ship, minute, wanted):
    """Where the expected voyages put a ship. She is at sea from the minute she leaves."""
    end = wanted["places"][ship]
    for name, left, _ in wanted["charges"]:
        if name == ship and left <= minute:
            arrives = next(time for other, time, _ in wanted["arrivals"] if other == ship)
            return end if arrives <= minute else HOME + ">" + end
    return HOME if any(name == ship for name, *_ in wanted["charges"]) else end


def stops(step, reload):
    """How often a run must stop: after every step, and at each midnight, the reload and the end."""
    now, count = 14399, 0
    while now < DAYS[-1]:
        now = min([now + step, (now // 1440 + 1) * 1440] + ([reload] if reload and reload > now else []))
        count += 1
    return count


def history(run, name):
    """One checksum of a checksum of every day, so that a change in the middle of all runs is seen."""
    return hashlib.sha256("\n".join(day[name] for day in run["days"]).encode()).hexdigest()


def faults(run, expected, first, branch_first):
    """What is wrong with one run. The other runs of its branch and decider must equal the first,
    and all runs of the branch must have the effects of the first one."""
    want = expected["branches"][run["branch"]]
    if run["error"] is not None:
        yield "stopped early: " + run["error"]
    if [day["minute"] for day in run["days"]] != DAYS or run["observed"]["minute"] != DAYS[-1]:
        yield "days are missing"
        return
    for name, value in values(run).items():
        if value != want["values"][name]:
            yield f"{name}: {json.dumps(value)} instead of {json.dumps(want['values'][name])}"
    if {order["decidedBy"] for order in run["observed"]["orders"]} != {run["decider"].upper()}:
        yield "an order does not say who decided"
    for day in run["days"]:
        if set(day["places"]) != set(want["values"]["places"]):
            yield f"other ships at minute {day['minute']}"
            continue
        for ship in day["places"]:
            if day["places"][ship] != place(ship, day["minute"], want["values"]):
                yield f"{ship} is at {day['places'][ship]} at minute {day['minute']}"
    for day, other in zip(run["days"], first["days"]):
        if day["checksum"] != other["checksum"]:
            yield f"differs from {first['name']} by minute {day['minute']}"
            break
    if run["days"][-1]["checksum"] != want["checksums"][run["decider"]]:
        yield "final checksum"
    if [day["effects"] for day in run["days"]] != [day["effects"] for day in branch_first["days"]] or run["days"][-1]["effects"] != want["effects"]:
        yield "effects checksum"
    if [history(run, "checksum"), history(run, "effects")] != [want["history"][run["decider"]], want["history"]["effects"]]:
        yield "a checksum of an earlier day"
    # Whoever is not listed was told nothing.
    seen = run["observed"]["reports"]
    for observer in sorted(seen.keys() | want["reports"].keys()):
        if seen.get(observer) != want["reports"].get(observer):
            yield f"reports to {observer}"


def judge(results, expected, saved):
    """The faults of each expected run by name. saved gives the checksum of the save a run stored."""
    if results["formatVersion"] != 1:
        return {"format": ["unknown version"]}
    found = {}
    for name in "scenario", "save":
        if results[name]["sha256"] != expected["inputs"][name]:
            found[name] = ["another file"]
    if [script["sha256"] for script in results["scripts"]] != [expected["inputs"][branch] for branch in "ABCD"]:
        found["scripts"] = ["another file"]
    for difference in results["differences"]:
        found["{first} and {second}".format(**difference)] = [
            ("first differ at minute {minute} in {path}: {firstValue} and {secondValue}" if difference["inSmallSteps"]
             else "differ by minute {minute}, but not in steps of one minute, in {path}: {firstValue} and {secondValue}").format(**difference)]
    runs = {}
    for run in results["runs"]:
        found.setdefault(run["name"], [])
        if run["name"] in runs:
            found[run["name"]].append("listed twice")
        runs[run["name"]] = run
    for branch in "ABCD":
        first = branch_first = None
        for decider, step, reload in MODES:
            name = f"{branch}-{'P' if decider == 'player' else 'I'}-{'N' if step == 7 else 'F'}-{'R' if reload else 'C'}"
            run = runs.pop(name, None)
            if run is None:
                found[name] = ["missing"]
                continue
            if step == 7 and not reload:
                first = run
                branch_first = branch_first or run
            if (run["branch"], run["decider"], run["stepMinutes"], run["reloadMinute"]) != (branch, decider, step, reload):
                found[name].append("not played as its name says")
            elif (run["stops"], run["longestStep"]) != (stops(step, reload), step):
                found[name].append(f"{run['stops']} stops and steps of up to {run['longestStep']} minutes")
            elif (run["reloadSha256"] is not None) != (reload is not None) or reload and run["reloadSha256"] != saved(name):
                found[name].append("did not continue from its stored save")
            else:
                found[name] += faults(run, expected, first or run, branch_first or run)
    for name in runs:
        found[name].append("not expected")
    return found


def saves(folder):
    def saved(name):
        file = folder / f"{name.lower()}.json"
        return hashlib.sha256(file.read_bytes()).hexdigest() if file.exists() else None
    return saved


def main(path):
    expected = expected_path.read_bytes()
    print("EXPECTED", hashlib.sha256(expected).hexdigest())
    found = judge(json.loads(Path(path).read_text()), json.loads(expected), saves(Path(path).parent / "saves"))
    for name, problems in found.items():
        print(name, "fail: " + "; ".join(problems) if problems else "pass")
    failed = sum(bool(problems) for problems in found.values())
    print(f"COMPARE_FAILED {failed}" if failed else f"COMPARE_OK {len(found)}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
