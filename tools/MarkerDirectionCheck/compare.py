#!/usr/bin/env python3
"""Compare before-snapshot and after-candidate timing observations for identical inputs."""
import argparse
import json
from pathlib import Path
import sys


def main(argv=None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    ap = argparse.ArgumentParser()
    ap.add_argument("--before", required=True)
    ap.add_argument("--after", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args(argv)
    before = Path(args.before).resolve()
    after = Path(args.after).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    bobs = json.loads((before / "observations.json").read_text(encoding="utf-8"))
    aobs = json.loads((after / "observations.json").read_text(encoding="utf-8"))
    fields = ["TickAtMs", "DistanceAtTickMeters", "TickKinds", "PlayAtMs", "StopAtMs",
              "ActualGapsMs", "TheoreticalIntervalAtPlayMs", "TotalTicks", "PlayCount", "NonPlayPollCount"]
    bmap = {o["Name"]: o for o in bobs}
    amap = {o["Name"]: o for o in aobs}
    names = sorted(set(bmap) & set(amap))
    rows = []
    all_ok = True
    for name in names:
        diff_fields = [f for f in fields if bmap[name].get(f) != amap[name].get(f)]
        rows.append({
            "name": name,
            "identical": not diff_fields,
            "differentFields": diff_fields,
            "ticks": len(bmap[name]["TickAtMs"]),
            "playCount": bmap[name]["PlayCount"],
            "actualGapsMs": bmap[name]["ActualGapsMs"],
            "playAtMs": bmap[name]["PlayAtMs"],
        })
        if diff_fields:
            all_ok = False
    missing = sorted(set(bmap) ^ set(amap))
    if missing or not names:
        all_ok = False
    bres = json.loads((before / "results.json").read_text(encoding="utf-8"))
    ares = json.loads((after / "results.json").read_text(encoding="utf-8"))
    summary = {
        "beforeDir": str(before), "afterDir": str(after),
        "beforeBuild": bres.get("build"), "afterBuild": ares.get("build"),
        "beforePassed": bres.get("passed"), "beforeTotal": bres.get("total"),
        "afterPassed": ares.get("passed"), "afterTotal": ares.get("total"),
        "scenariosCompared": names, "missing": missing, "identical": all_ok, "rows": rows,
    }
    (out / "comparison.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    lines = [
        f"修前构建 {summary['beforeBuild']}：{summary['beforePassed']}/{summary['beforeTotal']}；"
        f"修后构建 {summary['afterBuild']}：{summary['afterPassed']}/{summary['afterTotal']}",
        f"逐字段完全一致的相同时间序列：{len(names) if all_ok else 0}/{len(names)}，缺失={missing}",
    ]
    for r in rows:
        lines.append(f"{r['name']}：{'一致' if r['identical'] else '不一致 '+','.join(r['differentFields'])}；"
                     f"拍点{r['ticks']}，发声{r['playCount']}次，间隔{r['actualGapsMs']}")
    (out / "comparison.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    return 0 if all_ok and bres.get("failed") == 0 and ares.get("failed") == 0 else 3


if __name__ == "__main__":
    sys.exit(main())
