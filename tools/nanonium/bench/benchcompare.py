#!/usr/bin/env python3
"""Compare bench arms from the game's own 5 s meter lines (no PresentMon needed).

usage: benchcompare.py SETTLE RECORD LOGDIR label1 [label2 ...]
       reads LOGDIR/bench-<label>-<n>.log for each label.

Per arm (all runs pooled, frame-weighted):
  p99       the 99th-percentile time between presents (the worst 1% of frames), weighted by frames
  p99 worst the worst single 5 s window's p99
  longest   the longest single frame seen
  change    frame-to-frame change in the time between presents (median, 95th percentile), frame-weighted:
            how uneven consecutive frames are, which frame pacing aims at
  per draw bucket: mean ms/frame of the windows whose draw count falls in each 1,000-draw bucket,
  so arms that drew a different amount of the scene are compared like for like.
The log gives per-window percentiles, not every frame, so 'worst 1%' is the per-window 99th
percentile pooled over windows, not a true 1% low over the whole run.
"""
import re, sys, os
from datetime import datetime
from collections import defaultdict

ANSI = re.compile(r"\x1b\[[0-9;]*m")
TS = re.compile(r"^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d+)Z")
FPS = re.compile(r"\s([0-9.]+) fps, ([0-9.]+) ms/frame .*?(\d+) draws/frame")
CH = re.compile(r"change from one to the next: median ([0-9.]+) ms, 95th percentile ([0-9.]+)")
IV = re.compile(r"times between presents over (\d+) frames: shortest ([0-9.]+) ms, median ([0-9.]+), 95th percentile ([0-9.]+), 99th ([0-9.]+), longest ([0-9.]+)")


def ts(line):
    m = TS.match(line)
    return datetime.fromisoformat(m.group(1)[:26]) if m else None


def windows(path, settle, record):
    lines = [ANSI.sub("", l) for l in open(path, encoding="utf-8", errors="replace")]
    t0 = next((ts(l) for l in lines if "bench: spot taken" in l and ts(l)), None)
    if t0 is None:
        return [], []
    a, b = settle, settle + record
    fpsw, ivw = [], []
    for l in lines:
        t = ts(l)
        if t is None:
            continue
        d = (t - t0).total_seconds()
        if not (a + 5 <= d <= b):
            continue
        if (m := IV.search(l)):
            c = CH.search(l)
            ivw.append((int(m.group(1)), float(m.group(5)), float(m.group(6)),
                        float(c.group(1)) if c else 0.0, float(c.group(2)) if c else 0.0))
        elif (m := FPS.search(l)):
            dr = int(m.group(3))
            if dr >= 6000:
                fpsw.append((float(m.group(1)), float(m.group(2)), dr))
    return fpsw, ivw


def main():
    settle, record, logdir = float(sys.argv[1]), float(sys.argv[2]), sys.argv[3]
    arms = sys.argv[4:]
    buckets_all = set()
    res = {}
    for lab in arms:
        runs = sorted(f for f in os.listdir(logdir) if re.fullmatch(rf"bench-{re.escape(lab)}-\d+\.log", f))
        F, I = [], []
        for f in runs:
            fw, iw = windows(os.path.join(logdir, f), settle, record)
            F += fw; I += iw
        if not F:
            res[lab] = None
            continue
        frames = sum(fps * 5 for fps, _, _ in F)
        secs = sum(fps * 5 * ms / 1000 for fps, ms, _ in F)
        n_iv = sum(n for n, *_ in I)
        p99 = sum(n * p for n, p, *_ in I) / n_iv if n_iv else 0
        ch50 = sum(n * c for n, _, _, c, _ in I) / n_iv if n_iv else 0
        ch95 = sum(n * c for n, _, _, _, c in I) / n_iv if n_iv else 0
        bk = defaultdict(list)
        for fps, ms, dr in F:
            bk[dr // 1000].append(ms)
            buckets_all.add(dr // 1000)
        res[lab] = dict(runs=len(runs), windows=len(F), avg=frames / secs, p99=p99,
                        p99w=max((p for _, p, *_ in I), default=0), longest=max((x for _, _, x, *_ in I), default=0),
                        ch50=ch50, ch95=ch95,
                        draws=sum(d for _, _, d in F) / len(F),
                        bk={k: (sum(v) / len(v), len(v)) for k, v in bk.items()},
                        ms_per_kdraw=sum(ms / (dr / 1000) for _, ms, dr in F) / len(F))
    print(f"{'arm':16} {'runs':>4} {'win':>4} {'p99 ms':>7} {'p99 worst':>9} {'longest':>8} {'chg med':>7} {'chg p95':>7} {'ms/1k draws':>11} {'draws':>6} {'(avg fps)':>9}")
    for lab in arms:
        r = res[lab]
        if r is None:
            print(f"{lab:16} no data"); continue
        print(f"{lab:16} {r['runs']:>4} {r['windows']:>4} {r['p99']:>7.1f} {r['p99w']:>9.1f} {r['longest']:>8.1f} {r['ch50']:>7.2f} {r['ch95']:>7.2f} {r['ms_per_kdraw']:>11.2f} {r['draws']:>6.0f} {r['avg']:>9.1f}")
    print("\nms/frame by draw bucket (windows in brackets):")
    bks = sorted(buckets_all)
    print(f"{'arm':16} " + " ".join(f"{b}k-{b+1}k".rjust(12) for b in bks))
    for lab in arms:
        r = res[lab]
        if r is None:
            continue
        print(f"{lab:16} " + " ".join((f"{r['bk'][b][0]:.1f} ({r['bk'][b][1]})" if b in r['bk'] else "-").rjust(12) for b in bks))


if __name__ == "__main__":
    main()
