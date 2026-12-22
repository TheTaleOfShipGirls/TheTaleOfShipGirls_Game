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
        ("schemaVersion", 2, "VERSION"),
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
        (raw.replace("{", '{"depots": [], ', 1).replace('"schemaVersion": 1', '"schemaVersion": 2'), "VERSION"),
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
