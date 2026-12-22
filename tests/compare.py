"""Checks the 24 comparison runs against values that the simulation does not know. Run tools/compare.sh.

The values in fixtures/convoy-expected.json follow from the rules. Work them out by hand when a rule changes.
The checksums and texts are pinned from a run that met the values."""
import hashlib
import json
from pathlib import Path
import sys

expected_path = Path(__file__).resolve().parent / "fixtures/convoy-expected.json"
DAYS = list(range(14400, 43201, 1440))
OBSERVERS = "po-a1", "po-a2", "ch-a1", "ch-a0"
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
        "places": {ship: place for ship, place in seen["places"].items() if ship.startswith("sh-a")},
        "commitments": rows("commitments", "id", "kind", "outcome", "isMakersFault", "isSettled"),
        "promises": rows("promises", "id", "outcome", "asked", "supplied"),
        "letters": rows("letters", "id", "sent", "replyBy", "answer"),
        # Trust that never changed is not stored. It is 50.
        "trust": rows("trust", "from", "to", "value", "shown"),
        "journal": rows("journal", "person", "minute", "kind", "outcome", "reason"),
        "orders": rows("orders", "office", "number", "instructedBy", "order", "minute", "result"),
    }


def faults(run, expected, first):
    """What is wrong with one run. The other runs of its branch and decider must equal the first."""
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
        ships = [ship for ship in day["places"] if ship.startswith("sh-a")]
        if len(ships) != 5:
            yield f"{len(ships)} ships at minute {day['minute']}"
    for day, other in zip(run["days"], first["days"]):
        if day["checksum"] != other["checksum"]:
            yield f"differs from {first['name']} by minute {day['minute']}"
            break
    if run["days"][-1]["checksum"] != want["checksums"][run["decider"]]:
        yield "final checksum"
    if [day["effects"] for day in run["days"]] != [day["effects"] for day in first["days"]] or run["days"][-1]["effects"] != want["effects"]:
        yield "effects checksum"
    for observer in OBSERVERS:
        if run["observed"]["reports"].get(observer) != want["reports"][observer]:
            yield f"reports to {observer}"


def judge(results, expected):
    """The faults of each expected run by name."""
    if results["formatVersion"] != 1:
        return {"format": ["unknown version"]}
    found = {}
    for name in "scenario", "save":
        if results[name]["sha256"] != expected["inputs"][name]:
            found[name] = ["another file"]
    if [script["sha256"] for script in results["scripts"]] != [expected["inputs"][branch] for branch in "ABC"]:
        found["scripts"] = ["another file"]
    for difference in results["differences"]:
        found["{first} and {second}".format(**difference)] = [
            "first differ at minute {minute} in {path}: {firstValue} and {secondValue}".format(**difference)]
    runs = {}
    for run in results["runs"]:
        found.setdefault(run["name"], [])
        if run["name"] in runs:
            found[run["name"]].append("listed twice")
        runs[run["name"]] = run
    for branch in "ABC":
        first = None
        for decider, step, reload in MODES:
            name = f"{branch}-{'P' if decider == 'player' else 'I'}-{'N' if step == 7 else 'F'}-{'R' if reload else 'C'}"
            run = runs.pop(name, None)
            if run is None:
                found[name] = ["missing"]
                continue
            if step == 7 and not reload:
                first = run
            if (run["branch"], run["decider"], run["stepMinutes"], run["reloadMinute"]) != (branch, decider, step, reload):
                found[name].append("not played as its name says")
            else:
                found[name] += faults(run, expected, first or run)
    for name in runs:
        found[name].append("not expected")
    return found


def main(path):
    expected = expected_path.read_bytes()
    print("EXPECTED", hashlib.sha256(expected).hexdigest())
    found = judge(json.loads(Path(path).read_text()), json.loads(expected))
    for name, problems in found.items():
        print(name, "fail: " + "; ".join(problems) if problems else "pass")
    failed = sum(bool(problems) for problems in found.values())
    print(f"COMPARE_FAILED {failed}" if failed else f"COMPARE_OK {len(found)}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
