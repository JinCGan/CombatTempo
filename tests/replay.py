"""Replay a local host trace against production speed policy for both roles."""
import csv
import hashlib
import itertools
import json
import statistics
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "build"
TRACE = BUILD / "newgame.csv"
BASE = 10_000_000
HZ = {"Double": 5000000, "Half": 6666667, "Normal": BASE}


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    assert sha(TRACE) == "f71d3542f59167bab0fcd43ce173ec382aba190e359fae309d30aabf0eb59812"
    assert sha(BUILD / "CombatTempo2-trial.exe") == sha(BUILD / "CombatTempo2.exe")
    rows = list(csv.DictReader(TRACE.open(encoding="ascii")))
    assert all(r["first"] == r["second"] and r["battleA"] == r["battleB"] for r in rows)
    assert all(r["localHz"] == r["worldHz"] for r in rows)
    # Ctrl+F10 was used on the host only, between the observed edges below.
    pause, resume = 123.1775, 130.7747
    replay, expected = [], []
    for r in rows:
        a, b = r["battleA"], r["battleB"]
        enabled = not (pause <= float(r["seconds"]) < resume)
        replay.append(",".join([r["first"], r["second"], a, b, str(int(enabled))]))
        speed = HZ[r["first"]] if a != "0" else BASE
        expected.append((speed if enabled else BASE, speed))
    proc = subprocess.run([str(BUILD / "Acceptance.exe"), "--replay"],
                          input="\n".join(replay) + "\n", encoding="ascii", capture_output=True,
                          check=True, timeout=12)
    transient = []
    for i, (line, (host, guest), row) in enumerate(zip(proc.stdout.splitlines(), expected, rows, strict=True)):
        assert list(map(int, line.split(","))) == [host, host, guest, BASE], i
        if int(row["worldHz"]) != host:
            # Capture the short interval between a changed game state and the next controller poll.
            delay = next(float(q["seconds"]) - float(row["seconds"]) for q in rows[i+1:]
                         if int(q["worldHz"]) == host)
            assert 0 < delay <= 0.25
            transient.append(round(delay, 4))
    segments = []
    groupkey = lambda r: (r["first"], int(r["battleA"]), int(r["localHz"]))
    for (skill, battle, divisor), group in itertools.groupby(rows, groupkey):
        pts = list(group)
        if len(pts) < 10:
            continue
        ts = [float(r["seconds"]) for r in pts]
        rates = [round(statistics.linear_regression(ts, [float(r[k]) for r in pts]).slope, 4)
                 for k in ["local", "world"]]
        if battle:
            assert all(abs(rate - BASE/divisor) < 0.025 for rate in rates), rates
        segments.append(dict(start=ts[0], seconds=round(ts[-1]-ts[0], 3), skill=skill, combat=battle,
                             target=round(BASE/divisor, 2), local=rates[0], world=rates[1]))
    assert [s["target"] for s in segments] == [1, 2, 1, 2, 1, 1.5, 2, 1]
    assert segments[-1]["combat"] == 0 and segments[-1]["skill"] == "Double"
    report = dict(mode="live single-player host, guest replay simulated", actual_steam_coop=False,
                  archive_tested=sha(BUILD / "tested.pak"), controller_tested=sha(BUILD / "CombatTempo2.exe"),
                  samples=len(rows), same_skill_samples=len(rows), trace_sha256=sha(TRACE),
                  host_pause_interval=[pause,resume], transient_samples=len(transient),
                  max_observed_delay_s=max(transient), simulated_guest_samples=len(rows),
                  segments=segments)
    dest = ROOT / "validation"
    dest.mkdir(exist_ok=True)
    (dest / "replay.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
    for s in segments:
        print(s["skill"],s["combat"],s["target"],s["local"],s["world"])
    print("PASS",len(rows),"samples,",len(transient),"transition frames, max observed lag",max(transient))


if __name__ == "__main__":
    main()
