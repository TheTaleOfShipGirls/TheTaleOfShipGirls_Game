"""Run after dotnet build. Use only generated data and the public sample."""
import copy
import json
from pathlib import Path
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
host = root / "src/Hosts/Headless/bin/Debug/net11.0/Headless.dll"
sample = json.loads((root / "samples/harbor.json").read_text())


def check(path, code, message, *before):
    p = subprocess.run(["dotnet", host, *before, path], capture_output=True, text=True, encoding="utf-8", timeout=15)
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
        ("schemaVersion", 3, "VERSION"),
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
        (raw.replace("{", '{"depots": [], ', 1).replace('"schemaVersion": 1', '"schemaVersion": 3'), "VERSION"),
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
    check(root / "samples/voyage.json", 1, "RULES", "replay", path)
    for place, value, error in [
        (["schemaVersion"], 1, "INVALID_JSON"),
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
        (["escorts", 0, "fleet"], "st-a1", "FLEET"),
        (["characters", 0, "station"], ..., "PRESENCE"),
        (["characters", 0, "station"], "st-x", "PRESENCE"),
        (["characters", 0, "escort"], "sh-a2", "PRESENCE"),
        (["characters", 1, "escort"], "sh-x", "PRESENCE"),
        (["characters", 1, "escort"], "sh-a3", "SHIP"),
        (["characters", 1, "escort"], "sh-b2", "SHIP"),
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
        (["routes"], convoy["routes"][1:], "CONVOY"),
        (["fixture", "convoys", 0, "fleet"], "fl-b", "CONVOY"),
        (["fixture", "convoys", 0, "to"], "st-c1", "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], [], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], ["sh-a1", "sh-a1"], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], ["sh-a4"], "CONVOY"),
        (["fixture", "convoys", 0, "escorts"], [None], "CONVOY"),
        (["fixture", "promises", 0, "convoy"], "pr-1", "PROMISE"),
        (["fixture", "promises", 0, "by"], "ch-a4", "PROMISE"),
        (["fixture", "promises", 0, "to"], "po-af", "PROMISE"),
        (["fixture", "promises", 0, "to"], "ch-a3", "PROMISE"),
        (["fixture", "promises", 0, "escorts"], 0, "PROMISE"),
        (["fixture", "promises", 0, "deadline"], 0, "PROMISE"),
        (["fixture", "meetings", 0, "station"], "st-x", "MEETING"),
        (["fixture", "meetings", 0, "by"], "ch-a1", "MEETING"),
        (["fixture", "meetings", 0, "by"], "ch-x", "MEETING"),
        (["fixture", "meetings", 0, "to"], "po-a1", "MEETING"),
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
    # Allowed: a leader who is a ship, no leader, an empty post, no names, no fuel, a ship visiting
    # another station, fuel at the reserve, the longest identifier, a promise that cannot be kept, null for no station.
    for place, value in [
        (["governments", 0, "leader"], "ch-a1"),
        (["governments", 0, "leader"], None),
        (["posts", 0, "holder"], None),
        (["names"], {}),
        (["stations", 0], dict(convoy["stations"][0], fuel=0, fuelReserve=0)),
        (["escorts", 2, "station"], "st-b1"),
        (["stations", 0, "fuel"], 60),
        (["fixture", "disruptions", 0, "id"], "a" * 64),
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

    # The same orders must give this result on every platform. Change it only with the rules.
    voyage = json.loads((root / "samples/voyage.json").read_text())
    replay = ("replay", root / "samples/harbor.json")
    result = """Day 1 00:01  Kestrel sails for Lantern Bay, ordered by player
Day 1 01:31  player could not send Kestrel to Driftbank: ESCORT_UNDER_WAY
Day 1 06:01  Kestrel arrives at Lantern Bay
CHECKSUM 70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c at minute 500"""
    check(root / "samples/voyage.json", 0, result, *replay)

    # Names outside plain ASCII, and characters that JSON writers often escape, must not change the bytes.
    names = ("replay", root / "samples/names.json", root / "samples/names-voyage.json")
    unusual = """Day 1 00:01  Möwe <1> sails for 灯台 <北>, ordered by Zoë & "Li" <+>
Day 1 00:01  カモメ 🐦 sails for Dock 🚢 & "Co" + 1, ordered by 港務 ⚓'
Day 1 00:31  港務 ⚓' could not send Möwe <1> to Île d'Été: ESCORT_UNDER_WAY
Day 1 03:01  Möwe <1> arrives at 灯台 <北>
Day 1 03:01  カモメ 🐦 arrives at Dock 🚢 & "Co" + 1
Day 1 03:21  Möwe <1> sails for Dock 🚢 & "Co" + 1, ordered by Zoë & "Li" <+>
CHECKSUM 5dd585234056a9f4e957f88094b19b9733acc3bfd65afff3b6a1c5478363c33f at minute 260"""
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
