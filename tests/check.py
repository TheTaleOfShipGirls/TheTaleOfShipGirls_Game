"""Run after dotnet build. Use only generated data and the public sample."""
import copy
import json
import re
from pathlib import Path
import subprocess
import sys
import tempfile

import compare

root = Path(__file__).resolve().parents[1]
host = root / "src/Hosts/Headless/bin/Debug/net11.0/Headless.dll"
sample = json.loads((root / "samples/harbor.json").read_text())


MIXED = """Day 1 00:01  po-a1 orders: st-a1 keeps 188 t
Day 1 00:01  Lots decide who takes fuel first: po-ad, po-af
Day 1 00:01  sh-a3 sails for st-a2, ordered by po-ad
Day 1 00:01  sh-a3 leaves st-a1 for st-a2 with 12 t, due Day 1 20:01
Day 1 00:01  po-af on instruction could not send sh-a1 to st-a2: FUEL_RESERVE
Day 1 00:01  po-af replaced order 1 by order 2
Day 1 00:01  po-af could not send sh-a2 to st-b1: FOREIGN_DESTINATION
Day 1 00:02  di-1 has no effect
Day 1 00:02  leader:gov-a orders: fl-d has priority 2
Day 1 00:02  leader:gov-a orders: fl-d is delegated
CHECKSUM bbb1529c1ad977c3e2e01b65b860065f35cbf67383ccfc96ed70b8c605a08536 at minute 5"""


STATE_TYPES = {"number": int, "text": str, "true or false": bool, "null": type(None)}


def state_contract():
    """Field to types, from the table in contracts/README.md. The table is the contract."""
    section = (root / "contracts/README.md").read_text(encoding="utf-8").split("\n# State output\n")[1].split("\n# ")[0]
    rows = [[cell.strip() for cell in line.strip("|").split("|")] for line in section.splitlines() if line.startswith("| `")]
    return {field.strip("`"): {STATE_TYPES[name] for name in ([types] if types in STATE_TYPES else types.split(" or "))} for field, types, _ in rows}


def fields_of(value, path="", keyed=("places", "fuel", "hullPoints", "guns", "zones", "reports")):
    if isinstance(value, dict):
        for key, item in value.items():
            yield from fields_of(item, f"{path}{{}}" if path in keyed else f"{path}.{key}".lstrip("."))
    elif isinstance(value, list):
        for item in value:
            yield from fields_of(item, f"{path}[]")
    else:
        yield path, type(value)


def check(path, code, message, *before, after=()):
    p = subprocess.run(["dotnet", host, *before, path, *after], capture_output=True, text=True, encoding="utf-8", timeout=15)
    result = (p.returncode, p.stdout.strip(), p.stderr.strip())
    expected = (code, "" if code else message, message if code else "")
    if result != expected:
        raise RuntimeError((result, expected))
    print("PASS", message)


with tempfile.TemporaryDirectory() as directory:
    path = Path(directory) / "test.json"
    check(path, 2, "INPUT_UNAVAILABLE")
    path.write_text("{")
    check(path, 1, "INVALID_JSON")
    check(root / "samples/harbor.json", 0, "Stations=2 Routes=1 Escorts=1")
    for field, value, error in [
        ("schemaVersion", 4, "VERSION"),
        ("schemaVersion", 3, "INVALID_JSON"),
        ("schemaVersion", 2, "INVALID_JSON"),
        ("details", None, "INVALID_JSON"),
        ("stations", ["Pier", "Pier"], "STATION_ID"),
        ("routes", [], "INCOMPLETE"),
        ("routes", [dict(sample["routes"][0], to="Unknown")], "ROUTE"),
        ("routes", [dict(sample["routes"][0], distanceNm=0)], "DISTANCE"),
        ("escorts", sample["escorts"] * 2, "ESCORT_ID"),
        ("escorts", [dict(sample["escorts"][0], station="Unknown")], "LOCATION"),
        ("escorts", [dict(sample["escorts"][0], speedKnots=-1)], "SPEED"),
        ("escorts", [None], "ESCORT_ID"),
        ("extra", True, "INVALID_JSON"),
        ("stations", None, "INVALID_JSON"),
    ]:
        data = copy.deepcopy(sample)
        data[field] = value
        path.write_text(json.dumps(data))
        check(path, 1, error)
    raw = json.dumps(sample)
    for text, error in [
        (raw.replace('{"schemaVersion": 1', '{"schemaVersion": 2, "schemaVersion": 1'), "INVALID_JSON"),
        (raw.replace('"distanceNm": 120', '"distanceNm": 5, "distanceNm": 120'), "INVALID_JSON"),
        (raw.replace("{", '{"depots": [], ', 1).replace('"schemaVersion": 1', '"schemaVersion": 4'), "VERSION"),
        (raw.replace('"schemaVersion": 1', '"schemaVersion": "1"'), "INVALID_JSON"),
        (raw.replace('"stations": [', '"stations": ["Driftbank ", '), "STATION_ID"),
        (raw.replace('"id": "Kestrel"', '"id": " Kestrel"'), "ESCORT_ID"),
        (raw.replace('"schemaVersion": 1', '"schemaVersion": 1.0'), "INVALID_JSON"),
        (raw.replace('"schemaVersion": 1', '"schemaVersion": 4294967297'), "VERSION"),
        (raw.replace("{", '{"\\ud800": 1, ', 1), "INVALID_JSON"),
        ("[]", "INVALID_JSON"),
    ]:
        assert text != raw
        path.write_text(text)
        check(path, 1, error)
    path.write_bytes(b"\xef\xbb\xbf" + raw.encode())
    check(path, 0, "Stations=2 Routes=1 Escorts=1")
    sample["stations"].append("Spindle")
    sample["routes"].append(dict(sample["routes"][0], to="Spindle"))
    path.write_text(json.dumps(sample))
    check(path, 0, "Stations=3 Routes=2 Escorts=1")

    # Scenario v2. Each change breaks one rule of a valid file.
    convoy = json.loads((root / "samples/convoy.json").read_text())
    counts = "Governments=3 Stations=6 Routes=10 Fleets=3 Escorts=15 Characters=15"
    check(root / "samples/convoy.json", 0, counts, "--fixture")
    check(root / "samples/convoy.json", 1, "FIXTURE")
    check(root / "samples/voyage.json", 1, "FIXTURE", "replay", root / "samples/convoy.json")
    published = {key: value for key, value in convoy.items() if key != "fixture"}
    path.write_text(json.dumps(published | {"fixture": None}))
    check(path, 1, "FIXTURE")
    path.write_text(json.dumps(published))
    check(path, 0, counts)
    check(root / "samples/voyage.json", 1, "ORDER_ISSUER", "replay", path)
    for place, value, error in [
        (["schemaVersion"], 1, "INVALID_JSON"),
        (["schemaVersion"], 2, "FITNESS"),
        (["fitness"], ..., "FITNESS"),
        (["fitness", "fleet", "tactics"], 5, "FITNESS"),
        (["fitness", "station"], {"logistics": 11, "administration": -1}, "FITNESS"),
        (["fitness", "effect"], {"reference": 9, "station": 20, "fleet": 20, "most": 150}, "FITNESS"),
        (["fitness", "effect"], {"reference": 100, "station": 20, "fleet": 20}, "INVALID_JSON"),
        (["fitness", "station", "logistics"], ..., "INVALID_JSON"),
        (["fitness", "fleet", "tactics"], 6.0, "INVALID_JSON"),
        (["newsDelay"], ..., "NEWS"),
        (["newsDelay"], -1, "NEWS"),
        (["newsDelay"], 1441, "NEWS"),
        (["newsDelay"], 0.5, "INVALID_JSON"),
        (["historyDays"], 0, "HISTORY"),
        (["historyDays"], 3651, "HISTORY"),
        (["historyDays"], 1.5, "INVALID_JSON"),
        (["characters", 1, "abilities"], ..., "ABILITY"),
        (["characters", 0, "abilities"], {"tactics": 1, "logistics": 1, "administration": 1}, "ABILITY"),
        (["characters", 1, "abilities", "tactics"], 0, "ABILITY"),
        (["characters", 1, "abilities", "administration"], 21, "ABILITY"),
        (["characters", 1, "abilities", "logistics"], ..., "INVALID_JSON"),
        (["characters", 1, "picture"], "../teal", "PICTURE"),
        (["characters", 1, "picture"], "", "PICTURE"),
        (["posts"], None, "INVALID_JSON"),
        (["names"], None, "INVALID_JSON"),
        (["governments", 0, "leader"], ..., "INVALID_JSON"),
        (["escorts", 0, "fleet"], ..., "INVALID_JSON"),
        (["escorts", 0, "speedKnots"], 12.5, "INVALID_JSON"),
        (["stations", 0, "extra"], 1, "INVALID_JSON"),
        (["governments"], [], "INCOMPLETE"),
        (["fleets"], [], "INCOMPLETE"),
        (["routes"], [], "INCOMPLETE"),
        (["escorts"], [], "INCOMPLETE"),
        (["factions", 0], None, "ID"),
        (["escorts", 0], None, "ID"),
        (["stations", 0, "id"], "St-a1", "ID"),
        (["stations", 0, "id"], "st a1", "ID"),
        (["stations", 0, "id"], "", "ID"),
        (["stations", 0, "id"], ".001", "ID"),
        (["stations", 0, "id"], "station.", "ID"),
        (["stations", 0, "id"], "station..001", "ID"),
        (["stations", 0, "id"], "a" * 32 + "." + "b" * 32, "ID"),
        (["characters", 1, "picture"], "officer.a1", "PICTURE"),
        (["stations", 0, "id"], "a" * 65, "ID"),
        (["characters", 1, "id"], "sh-a1", "ID"),
        (["fixture", "convoys", 0, "id"], "gov-a", "ID"),
        (["names", "gov-x"], "Nobody", "NAME"),
        (["names", "gov-a"], " Amber", "NAME"),
        (["names", "gov-a"], None, "NAME"),
        (["names", "gov-a"], " ", "NAME"),
        (["names", "gov-a"], "", "NAME"),
        (["names", "gov-a"], "Amber\nLeague", "NAME"),
        (["factions", 0, "government"], "fl-a", "GOVERNMENT"),
        (["stations", 0, "government"], "gov-x", "GOVERNMENT"),
        (["fleets", 0, "government"], "gov-x", "GOVERNMENT"),
        (["characters", 0, "government"], "gov-x", "GOVERNMENT"),
        (["governments", 0, "leader"], "ch-x", "LEADER"),
        (["governments", 0, "leader"], "ch-b0", "LEADER"),
        (["stations", 0, "fuel"], 59, "FUEL"),
        (["stations", 0, "fuelReserve"], -1, "FUEL"),
        (["routes", 0, "to"], "st-x", "ROUTE"),
        (["routes", 0], None, "ROUTE"),
        (["routes", 0, "distanceNm"], 0, "DISTANCE"),
        (["escorts", 0, "station"], "gov-a", "LOCATION"),
        (["escorts", 0, "speedKnots"], 0, "SPEED"),
        (["escorts", 0, "burnMilliPerNm"], 0, "BURN"),
        (["escorts", 2, "station"], "st-b1", "FOREIGN"),
        (["escorts", 0, "fleet"], "st-a1", "FLEET"),
        (["characters", 0, "station"], ..., "PRESENCE"),
        (["characters", 0, "station"], "st-x", "PRESENCE"),
        (["characters", 0, "escort"], "sh-a2", "PRESENCE"),
        (["characters", 1, "escort"], "sh-x", "PRESENCE"),
        (["characters", 1, "escort"], "sh-a3", "SHIP"),
        (["characters", 1, "escort"], "sh-b2", "SHIP"),
        (["characters", 1, "escort"], ..., "PRESENCE"),
        (["characters", 1], dict(convoy["characters"][0], id="ch-a1"), "SHIPLESS"),
        (["governments", 0, "leader"], None, "SHIPLESS"),
        (["characters", 1, "factions"], ["fa-b1"], "FACTION"),
        (["characters", 1, "factions"], ["fa-a1", "fa-a1"], "FACTION"),
        (["characters", 1, "factions"], [None], "FACTION"),
        (["posts", 0, "kind"], "bureau", "POST"),
        (["posts", 0, "kind"], "fleet", "POST"),
        (["posts", 0, "of"], "st-a2", "POST"),
        (["posts"], convoy["posts"][1:], "POST"),
        (["posts"], [*convoy["posts"], dict(convoy["posts"][0], id="po-x")], "POST"),
        (["posts", 0, "holder"], "ch-x", "HOLDER"),
        (["posts", 0, "holder"], "ch-b2", "HOLDER"),
        (["posts", 0, "holder"], "ch-a0", "HOLDER"),
        (["posts", 2, "holder"], "ch-b4", "HOLDER"),
        (["posts", 2, "holder"], "ch-a2", "HOLDER"),
        (["routes"], convoy["routes"][1:], "CONVOY"),
        (["fixture", "convoys", 0, "fleet"], "fl-b", "CONVOY"),
        (["fixture", "convoys", 0, "to"], "st-c1", "CONVOY"),
        (["fixture", "convoys", 0, "to"], "st-b1", "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], [], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], ["sh-a1", "sh-a1"], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], ["sh-a4"], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], [None], "CONVOY"),
        (["fixture", "promises", 0, "convoy"], "pr-1", "PROMISE"),
        (["fixture", "promises", 0, "by"], "ch-a4", "PROMISE"),
        (["fixture", "promises", 0, "to"], "po-af", "PROMISE"),
        (["fixture", "promises", 0, "to"], "ch-a3", "PROMISE"),
        (["fixture", "promises", 0, "by"], "po-bf", "PROMISE"),
        (["fixture", "promises", 0, "to"], "po-b1", "PROMISE"),
        (["fixture", "promises", 0, "escorts"], 0, "PROMISE"),
        (["fixture", "promises", 0, "deadline"], 0, "PROMISE"),
        (["fixture", "meetings", 0, "station"], "st-x", "MEETING"),
        (["fixture", "meetings", 0, "by"], "ch-a1", "MEETING"),
        (["fixture", "meetings", 0, "by"], "ch-x", "MEETING"),
        (["fixture", "meetings", 0, "to"], "po-a1", "MEETING"),
        (["fixture", "meetings", 0, "to"], "ch-b1", "MEETING"),
        (["fixture", "meetings", 0, "station"], "st-b1", "MEETING"),
        (["fixture", "meetings", 0, "station"], "st-a2", "MEETING"),
        (["fixture", "meetings", 0, "start"], 0, "MEETING"),
        (["fixture", "disruptions", 0, "convoy"], "cv-2", "DISRUPTION"),
        (["fixture", "disruptions", 0, "delay"], 0, "DISRUPTION"),
    ]:
        data = copy.deepcopy(convoy)
        target = data
        for step in place[:-1]:
            target = target[step]
        if value is ...:
            del target[place[-1]]
        else:
            target[place[-1]] = value
        path.write_text(json.dumps(data))
        check(path, 1, error, "--fixture")
    path.write_text(json.dumps(convoy).replace('"gov-a": ', '"gov-a": "Twice", "gov-a": ', 1))
    check(path, 1, "INVALID_JSON", "--fixture")
    # Allowed: an empty post, no names, no fuel, fuel at the reserve, the longest identifier, a promise that cannot be kept, null for no station.
    for place, value in [
        (["posts", 0, "holder"], None),
        (["names"], {}),
        (["stations", 0], dict(convoy["stations"][0], fuel=0, fuelReserve=0)),
        (["stations", 0, "fuel"], 60),
        (["fixture", "disruptions", 0, "id"], "a" * 64),
        (["fixture", "disruptions", 0, "id"], "a.b." + "c" * 60),
        (["fixture", "promises", 0, "escorts"], 3),
        (["characters", 1, "station"], None),
    ]:
        data = copy.deepcopy(convoy)
        target = data
        for step in place[:-1]:
            target = target[step]
        target[place[-1]] = value
        path.write_text(json.dumps(data))
        check(path, 0, counts, "--fixture")

    # Also allowed, once nobody is left without a ship: a leader who is a ship, and no leader.
    data = copy.deepcopy(convoy)
    data["characters"] = [person for person in data["characters"] if person["id"] != "ch-a0"]
    data["names"].pop("ch-a0")
    data["fixture"]["meetings"] = []
    for leader in "ch-a1", None:
        data["governments"][0]["leader"] = leader
        path.write_text(json.dumps(data))
        check(path, 0, counts.replace("Characters=15", "Characters=14"), "--fixture")
    # A leader with a ship can sail to a meeting elsewhere.
    data["governments"][0]["leader"] = "ch-a2"
    data["fixture"]["meetings"] = [dict(convoy["fixture"]["meetings"][0], by="ch-a2", station="st-a2")]
    path.write_text(json.dumps(data))
    check(path, 0, counts.replace("Characters=15", "Characters=14"), "--fixture")

    # The same orders must give this result on every platform. Change it only with the rules.
    voyage = json.loads((root / "samples/voyage.json").read_text())
    replay = ("replay", root / "samples/harbor.json")
    result = """Day 1 00:01  Kestrel sails for Lantern Bay, ordered by player
Day 1 01:31  player could not send Kestrel to Driftbank: ESCORT_UNDER_WAY
Day 1 06:01  Kestrel arrives at Lantern Bay
CHECKSUM 70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c at minute 500"""
    check(root / "samples/voyage.json", 0, result, *replay)

    # Three runs of one convoy: on time, one escort ordered to stay, and interrupted. Then with a save on the way.
    convoy_path = root / "samples/convoy.json"
    leaves = "Day 11 00:00  {} leaves st-a1 for st-a2 with 12 t, due Day 11 20:00\n"
    sails = "Day 11 00:00  po-af on instruction orders: cv-1 with {}\n"
    both = sails.format("sh-a1, sh-a2") + leaves.format("sh-a1") + leaves.format("sh-a2")
    for name, run in {
        "on-time": both + """Day 11 20:00  sh-a1 arrives at st-a2
Day 11 20:00  sh-a2 arrives at st-a2
Day 12 20:00  ch-a0 orders: letter:me-1 answered: EXPLAIN
CHECKSUM 671fa3579e6093088907f8afe8e7f87542bc57dd63ed159165f7674980e95cda at minute 43200""",
        "at-home": sails.format("sh-a2") + leaves.format("sh-a2") + """Day 11 20:00  sh-a2 arrives at st-a2
Day 12 12:00  ch-a0 orders: letter:me-1 answered: PROMISE
CHECKSUM 8a52eea6f611217ec7ab3cc5fe17500b8bacc669e39ab7947a61a404fc4e3981 at minute 43200""",
        "interrupted": both + """Day 11 10:00  cv-1 is delayed by di-1, now due Day 12 08:00
Day 12 08:00  sh-a1 arrives at st-a2
Day 12 08:00  sh-a2 arrives at st-a2
Day 13 08:00  ch-a0 orders: letter:me-1 answered: PROMISE
CHECKSUM 334c31a8847dd1ff56ceeb3ddb56a0ac1c25d800314c4ff127d4436df3855aa8 at minute 43200""",
    }.items():
        script = root / f"samples/convoy-{name}.json"
        check(script, 0, run, "--fixture", "replay", convoy_path)
        for minute in "14399", "15000", "17800":
            check(Path(directory) / name, 0, run, "--fixture", "replay", convoy_path, script, "--via-save", minute)
        check("43200", 0, run, "--fixture", "resume", convoy_path, Path(directory) / name)

    # A new process goes on with the rest of the script. The save at 14399 holds the order of that minute but not the answer.
    script = root / "samples/convoy-interrupted.json"
    host_run = ["dotnet", host, "--fixture"]
    whole = subprocess.run([*host_run, "replay", convoy_path, script, "--state"], capture_output=True, text=True, encoding="utf-8", timeout=15).stdout
    plain = subprocess.run([*host_run, "replay", convoy_path, script], capture_output=True, text=True, encoding="utf-8", timeout=15).stdout
    played = json.loads(script.read_text())
    short = Path(directory) / "short.json"
    short.write_text(json.dumps(played | {"orders": [x for x in played["orders"] if x["atMinute"] < 15100], "untilMinute": 15100}))
    stopped = subprocess.run([*host_run, "replay", convoy_path, short], capture_output=True, text=True, encoding="utf-8", check=True, timeout=15).stdout
    for minute in "0", "14399", "14999", "15000":
        saved = Path(directory) / f"part-{minute}"
        subprocess.run([*host_run, "replay", convoy_path, script, "--via-save", minute, saved], capture_output=True, check=True, timeout=15)
        # Only a save that is really written and read can be a different one here.
        assert f'"now":{minute},' in (saved / "replay.json").read_text()
        check(script, 0, plain.strip(), "--fixture", "resume", convoy_path, saved, "43200")
        check(script, 0, whole.strip(), "--fixture", "resume", convoy_path, saved, "43200", after=("--state",))
        check(script, 1, "REPLAY_TIME", "--fixture", "resume", convoy_path, saved, "43201")
        # It stops where it is told to, and not where the script ends.
        check(script, 0, stopped.strip(), "--fixture", "resume", convoy_path, saved, "15100")
    # Orders before the save are not given, but a script that could not be played is refused.
    broken = Path(directory) / "broken.json"
    broken.write_text(json.dumps(played | {"orders": [{"atMinute": 5, "issuer": "po-af"}, *played["orders"]]}))
    check(broken, 1, "INVALID_REPLAY", "--fixture", "resume", convoy_path, saved, "43200")

    # What the receiving station and the officer were told. Neither learns more than they could know.
    for name, observer, reports in [
        ("at-home", "po-a2", """1. Day 11 00:00  ASSIGNED ORDERED_BY_LEADER | outcome WITHDRAWN | person ch-a1 | ship sh-a1 | from st-a1 | to st-a2 | convoy cv-1 | asked 2 | supplied 1 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
2. Day 11 00:00  DEPARTED CONVOY_SAILED | ship sh-a2 | from st-a1 | to st-a2 | convoy cv-1 | asked 2 | supplied 1 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
3. Day 11 20:00  ARRIVED ARRIVED_IN_TIME | ship sh-a2 | station st-a2 | convoy cv-1 | asked 2 | supplied 1 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
4. Day 12 00:00  PROMISE_JUDGED ORDERED_BY_LEADER | subject pr-1 | outcome PARTLY_KEPT | convoy cv-1 | asked 2 | supplied 1 | deadline Day 12 00:00"""),
        ("interrupted", "ch-a1", """1. Day 11 00:00  DEPARTED ORDERED_BY_LEADER | person ch-a1 | ship sh-a1 | from st-a1 | to st-a2 | convoy cv-1 | asked 2 | supplied 2 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
2. Day 11 10:00  DELAYED ROUTE_INTERRUPTED | person ch-a1 | ship sh-a1 | from st-a1 | to st-a2 | convoy cv-1 | asked 2 | supplied 2 | planned Day 11 20:00 | deadline Day 12 00:00
3. Day 11 12:00  COMMITMENT_JUDGED ORDERED_BY_LEADER | subject me-1 | outcome MISSED | person ch-a1 | station st-a1 | deadline Day 11 12:00
4. Day 12 08:00  ARRIVED DELAYED_AT_SEA | person ch-a1 | ship sh-a1 | station st-a2 | convoy cv-1 | asked 2 | supplied 2 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
5. Day 12 08:00  LETTER_SENT AFTER_MEETING | subject letter:me-1 | person ch-a1 | deadline Day 15 08:00
6. Day 13 08:00  LETTER_CLOSED ANSWERED | subject letter:me-1 | outcome PROMISE | person ch-a1 | office ch-a0 | given Day 13 07:59"""),
        ("interrupted", "po-b1", ""),
    ]:
        check(root / f"samples/convoy-{name}.json", 0, reports, "--fixture", "replay", convoy_path, after=("--reports", observer))

    # The version before has no abilities, and is still read.
    data = copy.deepcopy(convoy)
    data["schemaVersion"] = 2
    del data["fitness"]
    path.write_text(json.dumps(data))
    check(path, 1, "NEWS", "--fixture")
    del data["newsDelay"]
    path.write_text(json.dumps(data))
    check(path, 1, "ABILITY", "--fixture")
    for person in data["characters"]:
        person.pop("abilities", None)
        person.pop("picture", None)
    path.write_text(json.dumps(data))
    check(path, 0, counts, "--fixture")
    data["characters"][1]["picture"] = "portrait-1"
    path.write_text(json.dumps(data))
    check(path, 1, "PICTURE", "--fixture")
    data = convoy | {"characters": [convoy["characters"][0], *(x | {"picture": "portrait-1"} for x in convoy["characters"][1:])]}
    path.write_text(json.dumps(data))
    check(path, 0, counts, "--fixture")

    # Every other kind of order and log line. Two fleets of one government want the last fuel.
    data = copy.deepcopy(convoy)
    data["fleets"].append({"id": "fl-d", "government": "gov-a"})
    data["posts"].append({"id": "po-ad", "kind": "fleet", "of": "fl-d", "holder": "ch-a1"})
    data["escorts"][2]["fleet"] = "fl-d"
    mixed = Path(directory) / "mixed.json"
    mixed.write_text(json.dumps(data))
    path.write_text(json.dumps({"seed": 7, "untilMinute": 5, "orders": [
        {"atMinute": 0, "issuer": "po-a1", "station": "st-a1", "fuelReserve": 188},
        {"atMinute": 0, "issuer": "po-af", "escort": "sh-a2", "destination": "st-a2"},
        {"atMinute": 0, "issuer": "po-af", "escort": "sh-a2", "destination": "st-b1"},
        {"atMinute": 0, "issuer": "po-af", "escort": "sh-a1", "destination": "st-a2", "instructedBy": "leader:gov-a", "decidedBy": "ai"},
        {"atMinute": 0, "issuer": "po-ad", "escort": "sh-a3", "destination": "st-a2"},
        {"atMinute": 1, "issuer": "leader:gov-a", "fleet": "fl-d", "priority": 2},
        {"atMinute": 1, "issuer": "leader:gov-a", "fleet": "fl-d", "delegation": "delegated"},
        {"atMinute": 1, "disruption": "di-1"},
    ]}))
    check(path, 0, MIXED, "--fixture", "replay", mixed)

    # The orders for a station, as in the plan for them. The steel is the first example there.
    station_orders = [
        {"atMinute": 0, "issuer": "po-a1", "station": "st-a1", "good": "steel", "amount": 12},
        {"atMinute": 0, "issuer": "po-a1", "station": "st-a1", "hull": "escort", "fleet": "fl-a", "instructedBy": "leader:gov-a"},
        {"atMinute": 0, "issuer": "leader:gov-a", "project": "st-a2"},
        {"atMinute": 7200, "issuer": "po-a1", "station": "st-a1", "hull": "escort", "fleet": "fl-a"}]
    building = Path(directory) / "building.json"
    building.write_text(json.dumps({"seed": 7, "untilMinute": 21 * 1440, "orders": station_orders}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", root / "samples/supply.json", building, "--reports", "po-a1"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [line for line in ran.stdout.splitlines() if re.search("HULL|PROJECT|YARD", line)]
    assert [re.sub(r"^\d+\. ", "", line).split(" | ")[0] for line in told] == [
        "Day 1 00:01  HULL_LAID_DOWN ORDERED_BY_LEADER", "Day 6 00:01  REFUSED YARD_BUSY", "Day 10 00:00  HULL_FINISHED HULL_COMPLETE"], ran
    # A class with a speed gives a ship, which sails in the minute of the close that finishes her. One with a speed alone is refused.
    launching = json.loads((root / "samples/supply.json").read_text(encoding="utf-8"))
    launching["economy"]["plan"]["hulls"][0]["speedKnots"] = 12
    ships = Path(directory) / "ships.json"
    ships.write_text(json.dumps(launching), encoding="utf-8")
    ran = subprocess.run(["dotnet", host, "--fixture", ships], capture_output=True, text=True, encoding="utf-8", timeout=15)
    assert (ran.returncode, "ECONOMY_HULL" in ran.stdout + ran.stderr) == (1, True), ran
    launching["economy"]["plan"]["hulls"][0]["burnMilliPerNm"] = 50
    ships.write_text(json.dumps(launching), encoding="utf-8")
    maiden = Path(directory) / "maiden.json"
    maiden.write_text(json.dumps({"seed": 7, "untilMinute": 11 * 1440, "orders": [station_orders[1],
        {"atMinute": 9 * 1440 - 1, "issuer": "po-af", "escort": "ship:st-a1:9", "destination": "st-a2"}]}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", ships, maiden, "--reports", "po-a2"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [re.sub(r"^\d+\. ", "", line).split(" | ")[0] for line in ran.stdout.splitlines() if "ship ship:st-a1:9" in line]
    assert told == ["Day 10 00:00  DEPARTED SHIP_SAILED", "Day 10 20:00  ARRIVED ARRIVED_IN_TIME"], ran
    # One sailing of cargo, as in the plan for it: what is left at the yard, and the minutes of the sailing and the landing.
    shipment = {"atMinute": 1440, "issuer": "po-a1", "station": "st-a1", "destination": "st-a2", "cargo": {"supplies": 60}}
    cargo = Path(directory) / "cargo.json"
    cargo.write_text(json.dumps({"seed": 7, "untilMinute": 3700, "orders": [shipment]}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", root / "samples/supply.json", cargo, "--reports", "leader:gov-a"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [re.sub(r"^\d+\. ", "", line) for line in ran.stdout.splitlines() if "CARGO" in line]
    assert told == [
        "Day 2 00:01  CARGO_SAILED ORDERED_BY_OFFICE | subject cargo:st-a1:st-a2:2 | from st-a1 | to st-a2 | planned Day 3 06:01 | fuel 10 | goods 60 supplies | leaves 405 fuel, 65 supplies | office po-a1 | given Day 2 00:00",
        "Day 3 06:01  CARGO_ARRIVED CARGO_RECEIVED | told Day 3 12:01 | subject cargo:st-a1:st-a2:2 | from st-a1 | station st-a2 | goods 60 supplies | leaves 126 supplies"], ran
    # A shipment that stands: set in the last minute of a day, it sails in the first of the next, and its end stops the third.
    standing = {"atMinute": 1439, "issuer": "po-a1", "station": "st-a1", "destination": "st-a2", "good": "supplies", "amount": 5}
    cargo.write_text(json.dumps({"seed": 7, "untilMinute": 4400, "orders": [standing, standing | {"atMinute": 4000, "amount": 0}]}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", root / "samples/supply.json", cargo, "--reports", "po-a1"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [re.sub(r"^\d+\. ", "", line).split(" | planned")[0] for line in ran.stdout.splitlines() if "CARGO" in line]
    assert told == [f"Day {day} 00:00  CARGO_SAILED STANDING_SHIPMENT | subject cargo:st-a1:st-a2:{day} | from st-a1 | to st-a2" for day in (2, 3)], ran
    for part in [{"good": None}, {"amount": None}, {"destination": None, "station": None}, {"fuelReserve": 3}, {"hull": "escort"}, {"escort": "sh-a1"}, {"amount": "5"}]:
        path_wrong = Path(directory) / "wrong-shipment.json"
        path_wrong.write_text(json.dumps({"seed": 7, "untilMinute": 1450, "orders": [standing | part]}))
        check(path_wrong, 1, "INVALID_REPLAY", "--fixture", "replay", root / "samples/supply.json")
    for part in [{"escort": "sh-a1"}, {"amount": 3}, {"good": "steel"}, {"cargo": None}, {"cargo": {"supplies": "5"}}, {"station": None}, {"hull": "escort"}]:
        path_wrong = Path(directory) / "wrong-cargo.json"
        path_wrong.write_text(json.dumps({"seed": 7, "untilMinute": 1450, "orders": [shipment | part]}))
        check(path_wrong, 1, "INVALID_REPLAY", "--fixture", "replay", root / "samples/supply.json")
    # A fleet moves: its four ships in that station sail in one minute and land in one.
    move = {"atMinute": 0, "issuer": "po-af", "fleet": "fl-a", "station": "st-a1", "destination": "st-a2"}
    cargo.write_text(json.dumps({"seed": 7, "untilMinute": 1600, "orders": [move]}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", root / "samples/supply.json", cargo, "--reports", "po-af"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [re.sub(r"^\d+\. ", "", line).split()[:4] for line in ran.stdout.splitlines() if "DEPARTED" in line or "ARRIVED" in line]
    assert [x[2:4] for x in told] == [["00:01", "DEPARTED"]] * 4 + [["20:01", "ARRIVED"]] * 4, ran
    for part in [{"escort": "sh-a1"}, {"good": "steel"}, {"amount": 3}, {"cargo": {"supplies": 5}}, {"hull": "escort"}, {"priority": 1}, {"fleet": None}, {"station": None}, {"destination": None}]:
        path_wrong = Path(directory) / "wrong-move.json"
        path_wrong.write_text(json.dumps({"seed": 7, "untilMinute": 9, "orders": [move | part]}))
        check(path_wrong, 1, "INVALID_REPLAY", "--fixture", "replay", root / "samples/supply.json")
    # The leader of another government admits a ship, which goes there and comes home on its fuel. Then the agreement ends.
    admit = {"atMinute": 0, "issuer": "leader:gov-b", "guest": "gov-a", "access": "allowed"}
    sail = {"atMinute": 1, "issuer": "po-af", "escort": "sh-a1", "destination": "st-b1"}
    cargo.write_text(json.dumps({"seed": 7, "untilMinute": 5600, "orders": [admit, sail, sail | {"atMinute": 2500, "destination": "st-a1"},
        admit | {"atMinute": 2600, "access": "ended"}, sail | {"atMinute": 2601, "escort": "sh-a2"}]}))
    ran = subprocess.run(["dotnet", host, "--fixture", "replay", root / "samples/supply.json", cargo, "--reports", "leader:gov-a"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    told = [re.sub(r"^\d+\. ", "", line) for line in ran.stdout.splitlines()]
    assert [" ".join(line.split()[2:5]) for line in told if re.search("ACCESS|DEPARTED|REFUSED", line)] == [
        "00:02 DEPARTED ORDERED_BY_OFFICE", "00:01 ACCESS_GRANTED ORDERED_BY_OFFICE", "17:41 DEPARTED ORDERED_BY_OFFICE", "19:21 ACCESS_ENDED ORDERED_BY_OFFICE"], ran
    abroad = next(line for line in told if "from st-b1" in line and "DEPARTED" in line)
    assert "fuel 24" in abroad and "left" not in abroad, ran
    for part in [{"access": "yes"}, {"access": None}, {"guest": None}, {"fleet": "fl-a"}, {"escort": "sh-a1"}, {"post": "po-a1"}, {"amount": 3}]:
        path_wrong = Path(directory) / "wrong-access.json"
        path_wrong.write_text(json.dumps({"seed": 7, "untilMinute": 9, "orders": [admit | part]}))
        check(path_wrong, 1, "INVALID_REPLAY", "--fixture", "replay", root / "samples/supply.json")
    for wrong in [{"fuelReserve": 3}, {"good": "steel", "amount": 1}, {"priority": 1}, {"project": "st-a1"}]:
        path_wrong = Path(directory) / "wrong-order.json"
        path_wrong.write_text(json.dumps({"seed": 7, "untilMinute": 9, "orders": [station_orders[1] | wrong]}))
        check(path_wrong, 1, "INVALID_REPLAY", "--fixture", "replay", root / "samples/supply.json")

    # The state output has the fields and types of the contract, no more and no less. Together these runs show each one.
    # Among them are the rare states: two delays of one convoy, a letter without an answer, and a kept offer.
    contract = state_contract()
    top = {re.split(r"[.\[{]", field)[0] for field in contract}
    seen = {}
    twice = copy.deepcopy(convoy)
    twice["fixture"]["disruptions"].append({"id": "di-2", "convoy": "cv-1", "delay": 60})
    two_delays = Path(directory) / "two-delays.json"
    two_delays.write_text(json.dumps(twice))
    sails = {"atMinute": 14399, "issuer": "po-af", "convoy": "cv-1", "escorts": ["sh-a1", "sh-a2"], "instructedBy": "leader:gov-a"}
    silent = Path(directory) / "silent.json"
    silent.write_text(json.dumps({"seed": 7, "untilMinute": 43200, "orders": [
        sails, {"atMinute": 14999, "disruption": "di-1"}, {"atMinute": 15099, "disruption": "di-2"}]}))
    kept = Path(directory) / "kept.json"
    kept.write_text(json.dumps({"seed": 7, "untilMinute": 43200, "orders": [
        sails, {"atMinute": 16000, "issuer": "ch-a0", "letter": "letter:me-1", "answer": "promise"},
        {"atMinute": 17000, "issuer": "po-af", "escort": "sh-a1", "destination": "st-a1"}]}))
    alone = Path(directory) / "alone.json"
    alone.write_text(json.dumps({"seed": 7, "untilMinute": 16000, "orders": [
        sails | {"escorts": ["sh-a1"]}, {"atMinute": 14399, "issuer": "po-af", "escort": "sh-a2", "destination": "st-a2"}]}))
    met = Path(directory) / "met.json"
    met.write_text(json.dumps({"seed": 7, "untilMinute": 15700, "orders": [sails]}))
    states = {}
    supplied = Path(directory) / "supplied.json"
    supplied.write_text(json.dumps({"seed": 7, "orders": [], "untilMinute": 13 * 1440}))
    brief = Path(directory) / "brief.json"
    brief.write_text(json.dumps(json.loads(convoy_path.read_text()) | {"historyDays": 2}))
    open_letter = Path(directory) / "open-letter.json"
    script = json.loads((root / "samples/convoy-interrupted.json").read_text())
    open_letter.write_text(json.dumps(script | {"orders": script["orders"][:2], "untilMinute": 17500}))
    # Two governments at war, with invented figures. Ships are damaged and sunk, guns are hit, one zone is held, and one battle lasts at the end.
    war = json.loads((root / "samples/supply.json").read_text())
    waters = {"st-a1": "zone-a", "st-a2": "zone-a", "st-b1": "zone-b", "st-b2": "zone-c", "st-c1": "zone-d", "st-c2": "zone-d"}
    for station in war["stations"]:
        station["zone"] = waters[station["id"]]
    for ship in war["escorts"]:
        ship["class"] = "escort"
    for place in war["economy"]["plan"]["classes"]:
        place["opening"]["fuel"], place["full"]["fuel"] = 3000, 6000
    gun = {"type": "gun", "targetLayer": "surface", "mostRange": 14000, "reload": 1, "base": 250, "falloff": 170, "damage": 40, "penetrationNear": 50, "penetrationFar": 25, "critical": 10}
    war |= {"wars": [{"sides": ["gov-a", "gov-b"], "day": 2}], "battle": {
        "rules": {"version": 1, "minutes": 45, "aircraftFire": 700, "aircraftLayers": ["surface"], "luckLeast": 800, "luckMost": 1200, "lossMost": 90, "lossEven": 50},
        "latestEndMinutes": 1440, "area": {"width": 60000, "height": 40000}, "weapons": {"gun": gun},
        "classes": {"escort": {"kind": "escort", "class": "escort", "layer": "surface", "hullPoints": 150, "weapons": {"gun": 60}}},
        "guns": {"stationClasses": ["yard"], "kind": "battery", "class": "battery", "layer": "surface", "hullPoints": 200, "weapons": {"gun": 60}}}}
    at_war = Path(directory) / "war.json"
    at_war.write_text(json.dumps(war))
    fights = [{"atMinute": 299, "issuer": "po-af", "fleet": "fl-a", "station": "st-a1", "waters": "st-b1", "days": 9},
              {"atMinute": 2999, "issuer": "po-bf", "fleet": "fl-b", "station": "st-b1", "waters": "st-b1", "days": 9}]
    fighting, fought = Path(directory) / "fighting.json", Path(directory) / "fought.json"
    fighting.write_text(json.dumps({"seed": 1, "untilMinute": 3000, "orders": fights}))
    fought.write_text(json.dumps({"seed": 1, "untilMinute": 3045, "orders": fights}))
    for scenario, orders in [(at_war, fighting), (at_war, fought), (convoy_path, root / "samples/convoy-interrupted.json"), (convoy_path, root / "samples/convoy-default.json"),
                             (convoy_path, open_letter), (two_delays, silent), (convoy_path, kept), (convoy_path, alone), (convoy_path, met), (brief, root / "samples/convoy-on-time.json"), (mixed, path), (root / "samples/supply.json", supplied), (root / "samples/harbor.json", root / "samples/voyage.json")]:
        ran = subprocess.run(["dotnet", host, "--fixture", "replay", scenario, orders, "--state"], capture_output=True, text=True, encoding="utf-8", timeout=15)
        assert ran.returncode == 0, ran
        state = json.loads(ran.stdout)
        assert state["stateVersion"] == 2 and set(state) == top, (orders, set(state) ^ top)
        states[orders] = state
        for field, kind in fields_of(state):
            assert kind in contract.get(field, ()), (orders, field, kind)
            seen.setdefault(field, set()).add(kind)
    assert seen == contract, {field: (seen.get(field), contract.get(field)) for field in seen.keys() | contract.keys() if seen.get(field) != contract.get(field)}
    # The sentences of the contract about them.
    assert [x["minutes"] for x in states[silent]["delays"]] == [720, 60], states[silent]["delays"]
    assert [x["answer"] for x in states[silent]["letters"]] == ["NO_REPLY"], states[silent]["letters"]
    offer = [x for x in states[kept]["commitments"] if x["id"].startswith("offer:")]
    assert [x["outcome"] for x in offer] == ["KEPT"], offer
    assert [(x["outcome"], x["supplied"]) for x in states[alone]["promises"]] == [("PARTLY_KEPT", 1)] and len(states[alone]["arrivals"]) == 2, states[alone]["promises"]
    assert [(x["outcome"], x["supplied"]) for x in states[met]["promises"]] == [("OPEN", 0)] and len(states[met]["arrivals"]) == 2, states[met]["promises"]
    # The first battle silenced the guns and left the zone to those who came. While the second lasts they still hold it.
    during, after_it = states[fighting], states[fought]
    assert (during["guns"], during["zones"], during["sunk"]) == ({"st-b1": 0}, {"zone-b": "gov-a"}, []), during
    assert during["battles"] == [{"zone": "zone-b", "since": 3000, "one": "gov-a", "other": "gov-b"}], during["battles"]
    assert after_it["battles"] == [] and after_it["sunk"] == ["sh-a5"] and not {*after_it["sunk"]} & {*after_it["places"], *after_it["hullPoints"]}, after_it
    # Two goods of the sample with an economy, counted by hand. The yard makes 16 supplies a day and uses 11, and the port uses 3 of its fuel.
    stocks = {(x["station"], x["good"]): x["amount"] for x in states[supplied]["stocks"]}
    assert (stocks["st-a1", "supplies"], stocks["st-a2", "fuel"], len(stocks)) == (120 + 13 * 5, 120 - 13 * 3, 30), stocks
    assert {"station": "st-a2", "code": "SHORT", "good": "supplies", "since": 12} in states[supplied]["shortages"], states[supplied]["shortages"]
    assert states[silent]["stocks"] == [] == states[silent]["shortages"]
    # The convoy sails on day 11 and arrives, and the run ends in the first minute of day 31.
    cut = states[root / "samples/convoy-on-time.json"]
    assert cut["history"] == {"from": 29, "period": 2, "limit": "PERIOD"} and cut["departures"] == [] == cut["arrivals"], cut["history"]
    assert [x["outcome"] for x in cut["promises"]] == ["KEPT"] and any("cv-1" in x for x in cut["reports"]["leader:gov-a"]), cut["reports"]
    assert states[silent]["history"] == {"from": None, "period": 30, "limit": None}, states[silent]["history"]
    told = subprocess.run(["dotnet", host, "--fixture", "replay", brief, root / "samples/convoy-on-time.json", "--reports", "leader:gov-a"], capture_output=True, text=True, encoding="utf-8", timeout=15)
    assert told.stdout.startswith("Kept from Day 29: 2 of 2 days before today. "), told
    # With an archive nothing is missing. The days before the save come from files, those after it are still waiting.
    whole = subprocess.run([*host_run, "replay", convoy_path, root / "samples/convoy-on-time.json", "--reports", "leader:gov-a"], capture_output=True, text=True, encoding="utf-8", check=True, timeout=15).stdout
    kept = Path(directory) / "kept"
    run_kept = [*host_run, "replay", brief, root / "samples/convoy-on-time.json", "--via-save", "20000", kept, "--reports", "leader:gov-a"]
    assert whole and subprocess.run(run_kept, capture_output=True, text=True, encoding="utf-8", check=True, timeout=15).stdout == whole
    assert list((kept / "history").glob("*.json")) and not list((kept / "history").glob("*.tmp"))
    print("PASS the archive gives back every report")
    print(f"PASS the state output has the {len(contract)} fields of its contract")

    # Names outside plain ASCII, and characters that JSON writers often escape, must not change the bytes.
    names = ("replay", root / "samples/names.json", root / "samples/names-voyage.json")
    unusual = """Day 1 00:01  Möwe <1> sails for 灯台 <北>, ordered by Zoë & "Li" <+>
Day 1 00:01  カモメ 🐦 sails for Dock 🚢 & "Co" + 1, ordered by 港務 ⚓'
Day 1 00:31  港務 ⚓' could not send Möwe <1> to Île d'Été: ESCORT_UNDER_WAY
Day 1 03:01  Möwe <1> arrives at 灯台 <北>
Day 1 03:01  カモメ 🐦 arrives at Dock 🚢 & "Co" + 1
Day 1 03:21  Möwe <1> sails for Dock 🚢 & "Co" + 1, ordered by Zoë & "Li" <+>
CHECKSUM ee033a5a4656ff530970d793b09adf9ed6885bf08df62c92906f10cadd32057c at minute 260"""
    check(names[2], 0, unusual, *names[:2])
    check(Path(directory) / "names", 0, unusual, *names, "--via-save", "31")
    for change, error in [
        ({"extra": 1}, "INVALID_REPLAY"),
        ({"untilMinute": 89}, "REPLAY_TIME"),
        ({"untilMinute": 90}, "REPLAY_TIME"),
        ({"orders": voyage["orders"][::-1]}, "REPLAY_TIME"),
        ({"orders": [None]}, "REPLAY_TIME"),
    ]:
        path.write_text(json.dumps(voyage | change))
        check(path, 1, error, *replay)

    # Save mid-voyage, reload and finish. Then let a separate process resume the same file.
    saves = Path(directory) / "saves"
    host_args = ["dotnet", host, *replay, root / "samples/voyage.json", "--via-save", "100", saves]
    saved = subprocess.run(host_args, capture_output=True, text=True, timeout=15)
    assert (saved.returncode, saved.stdout.strip()) == (0, result), saved
    resume = ("resume", root / "samples/harbor.json", saves)
    check("500", 0, result, *resume)
    check("99", 1, "REPLAY_TIME", *resume)
    blank = subprocess.run([*host_args[:-1], ""], capture_output=True, text=True, timeout=15)
    assert blank.returncode == 2 and blank.stderr.startswith("Usage"), blank
    file = saves / "replay.json"
    assert file.read_bytes() == (root / "tests/fixtures/voyage-100.json").read_bytes()
    file.write_bytes(file.read_bytes().replace(b'"now":100', b'"now":101'))
    damaged = file.read_bytes()
    check("500", 1, "SAVE_CORRUPT", *resume)
    assert file.read_bytes() == damaged
    file.unlink()
    check("500", 1, "SAVE_MISSING", *resume)

    check(root / "samples/convoy-default.json", 0, "Day 11 00:00  po-af by default orders: cv-1 with sh-a1, sh-a2\n" + leaves.format("sh-a1") + leaves.format("sh-a2")
          + """Day 11 20:00  sh-a1 arrives at st-a2
Day 11 20:00  sh-a2 arrives at st-a2
CHECKSUM 0ca3c6e8d48c31994aeb302a5863a4ca5090b307cceddd557ae59471b24bc25d at minute 43200""", "--fixture", "replay", convoy_path)
    shown = subprocess.run(["dotnet", host, "--fixture", "replay", convoy_path, root / "samples/convoy-default.json", "--state"], capture_output=True, text=True, timeout=15)
    assert [order["askedLeader"] for order in json.loads(shown.stdout)["orders"]] == ["leader:gov-a"], shown

    # The leader was asked and did not answer. The default sails. The officer hears that the leader decided.
    check(root / "samples/convoy-default.json", 0, """1. Day 11 00:00  DEPARTED ORDERED_BY_LEADER | person ch-a1 | ship sh-a1 | from st-a1 | to st-a2 | convoy cv-1 | asked 2 | supplied 2 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
2. Day 11 12:00  COMMITMENT_JUDGED ORDERED_BY_LEADER | subject me-1 | outcome MISSED | person ch-a1 | station st-a1 | deadline Day 11 12:00
3. Day 11 20:00  ARRIVED ARRIVED_IN_TIME | person ch-a1 | ship sh-a1 | station st-a2 | convoy cv-1 | asked 2 | supplied 2 | planned Day 11 20:00 | deadline Day 12 00:00 | office po-af | given Day 10 23:59
4. Day 11 20:00  LETTER_SENT AFTER_MEETING | subject letter:me-1 | person ch-a1 | deadline Day 14 20:00
5. Day 14 20:00  LETTER_CLOSED DEFAULT | subject letter:me-1 | outcome NO_REPLY | person ch-a1""",
          "--fixture", "replay", convoy_path, after=("--reports", "ch-a1"))

    # The stored save of the comparison is what the sample gives.
    path.write_text(json.dumps({"seed": 7, "orders": [], "untilMinute": 14399}))
    before = Path(directory) / "before"
    check(path, 0, "CHECKSUM e22784a5e286279ee1b61a25518b4b637a76a09f3a2a9206bded6c9054ba6552 at minute 14399",
          "--fixture", "replay", convoy_path, after=("--via-save", "14399", before))
    stored = root / "tests/fixtures/convoy-14399.json"
    assert (before / "replay.json").read_bytes() == stored.read_bytes()

    # The 32 runs. Then the comparison must notice every kind of fault.
    folder = Path(directory) / "runs"
    branches = [root / f"samples/convoy-{name}.json" for name in ("on-time", "at-home", "interrupted", "default")]
    run = ["--fixture", "compare", convoy_path, stored, "14700", folder, *branches]
    check(run[-1], 0, "RUNS 32, stopped early 0, differences 0", *run[:-1])
    check(run[-1], 1, "FOLDER_NOT_EMPTY", *run[:-1])
    results = (folder / "runs.json").read_text()
    assert directory not in results and str(root) not in results
    assert compare.main(folder / "runs.json") == 0
    expected = json.loads(compare.expected_path.read_text())
    saved = compare.saves(folder / "saves")
    lists = "departures", "arrivals", "delays", "commitments", "promises", "letters", "trust", "journal", "orders"
    changes = {
        "missing run": lambda runs: runs.pop(5),
        "repeated run": lambda runs: runs.append(runs[5]),
        "unexpected run": lambda runs: runs.append(runs[5] | {"name": "E-P-N-C"}),
        "stopped run": lambda runs: runs[5].update(error="SAVE_CORRUPT"),
        "wrong step": lambda runs: runs[5].update(stepMinutes=1440),
        "no reload": lambda runs: runs[5].update(reloadMinute=None),
        "steps not taken": lambda runs: runs[5].update(stops=21, longestStep=1440),
        "another save": lambda runs: runs[5].update(reloadSha256=runs[7]["reloadSha256"][::-1]),
        "a save never read": lambda runs: runs[5].update(reloadSha256=None),
        "a save in a continuous run": lambda runs: runs[4].update(reloadSha256="0"),
        "misplaced ship": lambda runs: runs[21]["days"][1]["places"].update({"sh-a1": "st-a2"}),
        "different effects of the AI": lambda runs: [r["days"][3].update(effects="0") for r in runs[4:8]],
        "wrong deadline": lambda runs: runs[5]["observed"]["promises"][0].update(deadline=15841),
        "missing day": lambda runs: runs[5]["days"].pop(3),
        "early end": lambda runs: runs[5]["observed"].update(minute=43199),
        "different day": lambda runs: runs[5]["days"][3].update(checksum="0"),
        "different effects": lambda runs: runs[5]["days"][3].update(effects="0"),
        "different end": lambda runs: [r["days"][-1].update(checksum="0") for r in runs[4:8]],
        "different effects at the end": lambda runs: [r["days"][-1].update(effects="0") for r in runs[:8]],
        "different day in a whole branch": lambda runs: [r["days"][3].update(checksum="0") for r in runs[:4]],
        "different effects in a whole branch": lambda runs: [r["days"][3].update(effects="0") for r in runs[:8]],
        "moved ship of another government": lambda runs: runs[5]["observed"]["places"].update({"sh-b1": "st-b2"}),
        "moved ship of another government on one day": lambda runs: runs[5]["days"][3]["places"].update({"sh-b1": "st-b2"}),
        "swapped people of a meeting": lambda runs: runs[5]["observed"]["commitments"][0].update({"by": "ch-a1", "to": "ch-a0"}),
        "another sender of a letter": lambda runs: runs[5]["observed"]["letters"][0].update({"from": "ch-a2"}),
        "lost ship": lambda runs: runs[5]["days"][3]["places"].pop("sh-a3"),
        "moved ship": lambda runs: runs[5]["observed"]["places"].update({"sh-a3": "st-a2"}),
        "used fuel": lambda runs: runs[5]["observed"]["fuel"].update({"st-a1": 164}),
        "wrong decider": lambda runs: runs[5]["observed"]["orders"][0].update(decidedBy="PLAYER"),
        **{f"{name} counted twice": lambda runs, name=name: runs[21]["observed"][name].append(runs[21]["observed"][name][0]) for name in lists},
        **{f"text for {name}": lambda runs, name=name: runs[21]["observed"]["reports"][name].pop() for name in expected["branches"]["C"]["reports"]},
        "text for another government": lambda runs: runs[21]["observed"]["reports"].update({"po-b1": ["1. Day 11 00:00  DEPARTED"]}),
        "a question to the leader": lambda runs: runs[5]["observed"]["orders"][0].update(askedLeader="leader:gov-a"),
        "a question that was lost": lambda runs: runs[29]["observed"]["orders"][0].update(askedLeader=None),
    }
    for name, change in changes.items():
        altered = json.loads(results)
        change(altered["runs"])
        assert any(compare.judge(altered, expected, saved).values()), name
    difference = dict.fromkeys(("first", "second", "minute", "path", "firstValue", "secondValue", "inSmallSteps"))
    inputs = [("formatVersion", 2), ("scenario", {"sha256": ""}), ("save", {"sha256": ""}), ("scripts", []), ("differences", [difference])]
    for name, value in inputs:
        assert any(compare.judge(json.loads(results) | {name: value}, expected, saved).values()), name
    print(f"PASS {len(changes) + len(inputs)} altered results are noticed")

    # The command says 2 when nothing could be played, and never judges older results.
    if sys.platform != "win32":
        for name, arguments in [("no folder", []), ("a file", [stored]), ("older results", [folder])]:
            ran = subprocess.run(["bash", root / "tools/compare.sh", *arguments], capture_output=True, text=True, timeout=60)
            assert ran.returncode == 2 and "COMPARE_OK" not in ran.stdout, (name, ran)
        print("PASS compare.sh plays nothing without a new folder")
    never = subprocess.run(["dotnet", host, "--fixture", "compare", convoy_path, stored, "99999", Path(directory) / "never", branches[0]],
                           capture_output=True, text=True, timeout=15)
    assert (never.returncode, never.stdout.strip()) == (1, "RUNS 8, stopped early 4, differences 0"), never
    print("PASS a reload that never happens is an error")

    # A damaged starting save is refused before any run.
    broken = Path(directory) / "broken.json"
    broken.write_bytes(stored.read_bytes().replace(b'"now":14399', b'"now":14398'))
    check(branches[0], 1, "SAVE_CORRUPT", "--fixture", "compare", convoy_path, broken, "14700", Path(directory) / "other")
