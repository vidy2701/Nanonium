#!/usr/bin/env python3
"""Summarise bench runs from the game's own log (no PresentMon).

usage: benchlog.py SETTLE RECORD run1.log [run2.log ...]

The window per run starts SETTLE s after 'bench: spot taken' and lasts RECORD s.
Uses the 5 s meter lines: '<fps> fps, <ms> ms/frame' and
'times between presents over N frames: ... 95th percentile X, 99th Y, longest Z'.
"""
import re, sys
from datetime import datetime

ANSI = re.compile(r"\x1b\[[0-9;]*m")
TS = re.compile(r"^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d+)Z")
FPS = re.compile(r"\s([0-9.]+) fps, ([0-9.]+) ms/frame .*?(\d+) draws/frame")
IV = re.compile(r"times between presents over (\d+) frames: shortest ([0-9.]+) ms, median ([0-9.]+), 95th percentile ([0-9.]+), 99th ([0-9.]+), longest ([0-9.]+)")


def ts(line):
    m = TS.match(line)
    return datetime.fromisoformat(m.group(1)[:26]) if m else None


def run(path, settle, record):
    lines = [ANSI.sub("", l) for l in open(path, encoding="utf-8", errors="replace")]
    import os
    anchor = os.environ.get("ANCHOR", "bench: spot taken")
    t0 = next((ts(l) for l in lines if anchor in l and ts(l)), None)
    if t0 is None:
        return None
    a, b = settle, settle + record
    frames = secs = 0.0
    p95, p99, worst, draws, skipped = [], [], 0.0, [], []
    for l in lines:
        t = ts(l)
        if t is None:
            continue
        d = (t - t0).total_seconds()
        if not (a + 5 <= d <= b):  # a meter line covers the 5 s before it
            continue
        if (m := IV.search(l)):
            n = int(m.group(1))
            p95.append((float(m.group(4)), n)); p99.append((float(m.group(5)), n))
            worst = max(worst, float(m.group(6)))
        elif (m := FPS.search(l)):
            fps, ms = float(m.group(1)), float(m.group(2))
            if int(m.group(3)) < 6000:  # a menu, pause or load screen in the window: not the scene
                skipped.append(d)
                continue
            n = fps * 5
            frames += n; secs += n * ms / 1000; draws.append(int(m.group(3)))
    if not secs:
        return None
    wavg = lambda xs: sum(v * n for v, n in xs) / max(1, sum(n for _, n in xs))
    return dict(avg=frames / secs, ms=1000 * secs / frames, p95=wavg(p95), p99=wavg(p99),
                p99max=max((v for v, _ in p99), default=0), worst=worst,
                draws=sum(draws) / len(draws) if draws else 0, skipped=len(skipped))


def main():
    settle, record = float(sys.argv[1]), float(sys.argv[2])
    rows = []
    for p in sys.argv[3:]:
        r = run(p, settle, record)
        print(p.split("/")[-1], "no data" if r is None else
              f"avg {r['avg']:.1f} fps ({r['ms']:.1f} ms), p95 {r['p95']:.1f} ms, p99 {r['p99']:.1f} ms "
              f"(worst window {r['p99max']:.1f}), longest {r['worst']:.1f} ms, {r['draws']:.0f} draws" + (f", {r['skipped']} non-scene windows left out" if r['skipped'] else ""))
        if r:
            rows.append(r)
    if rows:
        k = len(rows)
        print(f"MEAN of {k}: avg {sum(r['avg'] for r in rows)/k:.1f} fps, p95 {sum(r['p95'] for r in rows)/k:.1f} ms, "
              f"p99 {sum(r['p99'] for r in rows)/k:.1f} ms; spread avg {min(r['avg'] for r in rows):.1f}-{max(r['avg'] for r in rows):.1f}")


if __name__ == "__main__":
    main()
