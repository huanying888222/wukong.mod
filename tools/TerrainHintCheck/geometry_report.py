#!/usr/bin/env python3
"""从本方 bundled-marks.json / bundled-paths.json 重现八处入口的静态几何证据。只读数据，不运行游戏。"""
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = Path(__file__).resolve().parent / "reports" / "geometry"
OUT.mkdir(parents=True, exist_ok=True)
sys.stdout.reconfigure(encoding="utf-8")

marks = [m for m in json.loads((ROOT / "csharp/WkAccess/bundled-marks.json").read_text(encoding="utf-8")) if m.get("manual") == 1]
ref = [m for m in json.loads((Path(__file__).resolve().parent / "manual-points.json").read_text(encoding="utf-8")) if m.get("manual") == 1]
paths = json.loads((ROOT / "csharp/WkAccess/bundled-paths.json").read_text(encoding="utf-8"))
PRIMARY = [49, 74, 165, 202, 205, 119, 145, 263]  # 由下列全表最近邻计算复核，不用于生产匹配
UNCERTAIN = {
    1: "拼接折线的两段来自同一趟实录，接缝要由游戏交互搬过石缝；记录明确写整条尚未实跟走。双向数据。",
    2: "实录正向用户走过；反向未实测，只是数据未写 oneway。折线末点比入口锚点早约2.1m，入口在折线延长线上。",
    3: "实走轨迹烘焙，记录状态为未实跑验证；路线的两端都是石缝锚点（数据允许双向），反向路线另见路径下标4。",
    4: "NavMesh 夹 5.5m 网滑实轨迹；oneway=true，反向不命中内置路线。入口为轨迹顶点，非本批实机重测。",
    5: "实录含约16.9m滑道；oneway=true，反向不命中内置路线。文案称约17米，静态几何是作者原数据，不改写。",
    6: "NavMesh 规划，记录未实机走完最后28m雪坡；oneway=true，反向不命中内置路线。同尾段还见下标120。",
    7: "同趟实录的发起导航与换层重算两折线拼接；oneway=true 对应约292m下降滑坡，反向不命中内置路线。",
    8: "实走轨迹+两段导航拼接，跳崖是剧情过场；oneway=true，反向不命中内置路线。静态地址为崖边点，不是过场落点。",
}


def finite(*vals):
    return all(isinstance(v, (int, float)) and math.isfinite(v) for v in vals)


def dist(a, b):
    return math.sqrt(sum((float(a[k]) - float(b[k])) ** 2 for k in ("x", "y", "z")))


def route_geometry(path, mark):
    pts = path["points"]
    cum = [0.0]
    for i in range(1, len(pts)):
        cum.append(cum[-1] + math.hypot(pts[i]["x"] - pts[i - 1]["x"], pts[i]["y"] - pts[i - 1]["y"]))

    def at(progress):
        if progress <= 0:
            return pts[0]
        if progress >= cum[-1]:
            return pts[-1]
        for i in range(1, len(pts)):
            if cum[i] >= progress:
                t = (progress - cum[i - 1]) / (cum[i] - cum[i - 1]) if cum[i] > cum[i - 1] else 0
                return {k: pts[i - 1][k] + t * (pts[i][k] - pts[i - 1][k]) for k in ("x", "y", "z")}
        return pts[-1]

    nearest = None
    for i in range(len(pts) - 1):
        a, b = pts[i], pts[i + 1]
        dx, dy, dz = b["x"] - a["x"], b["y"] - a["y"], b["z"] - a["z"]
        l2 = dx * dx + dy * dy
        if l2 == 0:
            continue
        raw_t = ((mark["x"] - a["x"]) * dx + (mark["y"] - a["y"]) * dy) / l2
        t = min(1.0, max(0.0, raw_t))
        qx, qy, qz = a["x"] + t * dx, a["y"] + t * dy, a["z"] + t * dz
        dh, dzv = math.hypot(mark["x"] - qx, mark["y"] - qy), abs(mark["z"] - qz)
        cand = {"segmentIndex0": i, "rawT": raw_t, "clampedT": t, "horizontalCm": round(dh, 3), "verticalCm": round(dzv, 3),
                "totalCm": round(math.hypot(dh, dzv), 3), "dx": dx, "dy": dy, "dz": dz,
                "tangent": [round(dx / math.hypot(dx, dy), 6), round(dy / math.hypot(dx, dy), 6)]}
        if nearest is None or (dh, dzv) < (nearest["horizontalCm"], nearest["verticalCm"]):
            nearest = cand

    # 完全复现生产 TerrainHint: 对每 0.1cm 采样的沿路进度，取累计长度严格大于进度的首个路径顶点。
    hits = []
    worst_h = worst_z = worst_lat = 0.0
    sample = 0.0
    while sample <= cum[-1]:
        p = at(sample)
        nxt = next((pts[i] for i in range(len(pts)) if cum[i] > sample + 1e-9), None)
        if nxt is not None:
            ux, uy, uz = mark["x"] - p["x"], mark["y"] - p["y"], mark["z"] - p["z"]
            vx, vy = nxt["x"] - p["x"], nxt["y"] - p["y"]
            hh = math.hypot(ux, uy)
            vv = math.hypot(vx, vy)
            if hh <= 250 and abs(uz) <= 180 and vv > 0 and ux * vx + uy * vy > 0 and abs(ux * vy - uy * vx) / vv <= 120:
                hits.append(sample)
                worst_h, worst_z, worst_lat = max(worst_h, hh), max(worst_z, abs(uz)), max(worst_lat, abs(ux * vy - uy * vx) / vv)
        sample = round(sample + 0.1, 4)
    return {"cumulativeCm": [round(v, 3) for v in cum], "nearest": nearest,
            "forwardNextVertexHit": {
                "hitCountAt0_1cm": len(hits),
                "fromCm": round(hits[0], 1) if hits else None,
                "toCm": round(hits[-1], 1) if hits else None,
                "allFree": bool(hits),
                "maxHorizontalCmInHit": round(worst_h, 3) if hits else None,
                "maxVerticalCmInHit": round(worst_z, 3) if hits else None,
                "maxLateralCmInHit": round(worst_lat, 3) if hits else None,
            }}, at


report = {"note": "静态几何证据；坐标/路径来自本副本数据，不代表真实设备验证。", "markCount": len(marks), "referenceManualCount": len(ref), "items": []}
md = [
    "# 八处入口逐点几何证据", "",
    "数据来源：本副本 `csharp/WkAccess/bundled-marks.json` 的 manual=1 八条与 `bundled-paths.json` 全287条；参考仅用于确认八条加项原文。",
    "坐标单位：厘米。`路线#` 为 JSON 数组人类序号（括号内0起下标）。方向是数据列出的前进顺序；`oneway` 是数据原值，不把单向改成双向。",
    "", "|点|入口/来源|路线# / oneway|水平 / 高差 / 三维近距|行进切线(平面单位向量)|正向下一顶点命中沿线区间|", "|---:|---|---|---:|---|---|",
]
for n, m in enumerate(marks, 1):
    assert m == {**ref[n - 1], "manual": 1}, f"参考 manual #{n} 不再原文一致"
    pi = PRIMARY[n - 1]
    p = paths[pi]
    assert p["map"] == m["map"]
    rg, _ = route_geometry(p, m)
    near = rg["nearest"]
    hit = rg["forwardNextVertexHit"]
    item = {
        "point": n, "map": m["map"], "x": m["x"], "y": m["y"], "z": m["z"], "note": m["note"], "source": m["source"],
        "primaryRouteIndex0": pi, "primaryRouteNumber1": pi + 1, "oneway": bool(p.get("oneway", False)),
        "routeNoteFirstLine": p.get("note", "").splitlines()[0][:220],
        "nearest": near, "nearestCumulativeCm": rg["cumulativeCm"], "forwardNextVertexHit": hit,
        "directionCheck": "列出的前进方向有可达命中区间" if hit["allFree"] else "列出的前进方向未找到命中（需停下核实）",
        "uncertainty": UNCERTAIN[n],
    }
    assert hit["allFree"], f"manual #{n} forward route has no hit"
    report["items"].append(item)
    md.append(f"|{n}|{m['note']}｜{m['source']}|#{pi + 1}（{pi}） / `{item['oneway']}`|{near['horizontalCm']:.1f} / {near['verticalCm']:.1f} / {near['totalCm']:.1f}|({near['tangent'][0]:.3f}, {near['tangent'][1]:.3f}) @段{near['segmentIndex0']} t={near['rawT']:.3f}|{hit['fromCm']:.1f}..{hit['toCm']:.1f} cm（{hit['hitCountAt0_1cm']} samples）|")

md += ["", "## 逐点方向、落差与不确定点", ""]
for it in report["items"]:
    md += [f"### {it['point']}. {it['note']}（{it['source']}）", "",
           f"- 位置：`{it['map']}` ({it['x']}, {it['y']}, {it['z']})；主近邻路线 #{it['primaryRouteNumber1']}（数组下标 {it['primaryRouteIndex0']}），oneway=`{it['oneway']}`。",
           f"- 路线首行：{it['routeNoteFirstLine']}",
           f"- 近邻段 {it['nearest']['segmentIndex0']}（0起），未截断 t={it['nearest']['rawT']:.3f}；水平 {it['nearest']['horizontalCm']:.1f}cm，高差 {it['nearest']['verticalCm']:.1f}cm；行进切线 ({it['nearest']['tangent'][0]:.4f}, {it['nearest']['tangent'][1]:.4f})。",
           f"- 正向仿真（每0.1cm采样，下一顶点=累计长度严格大于沿路进度的首个顶点）：命中 {it['forwardNextVertexHit']['fromCm']:.1f}..{it['forwardNextVertexHit']['toCm']:.1f}cm；命中样本最大水平 {it['forwardNextVertexHit']['maxHorizontalCmInHit']:.2f}cm、高差 {it['forwardNextVertexHit']['maxVerticalCmInHit']:.2f}cm、横向 {it['forwardNextVertexHit']['maxLateralCmInHit']:.2f}cm。",
           f"- 方向/不确定：{it['uncertainty']}", ""]

(OUT / "geometry-evidence.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
(OUT / "geometry-evidence.md").write_text("\n".join(md) + "\n", encoding="utf-8")
print(f"wrote {len(report['items'])} points; json and md under {OUT}")
