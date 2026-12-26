#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""比较教师基线/主副本收尾/镜像收尾的 dotnet 原始警告多重集；不屏蔽/不改写构建日志。"""
import argparse
from collections import Counter
import json
from pathlib import Path
import re


def read_log(path: Path) -> str:
    raw = path.read_bytes()
    if raw.startswith(b"\xff\xfe") or raw.startswith(b"\xfe\xff"):
        return raw.decode("utf-16")
    try:
        return raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return raw.decode("mbcs", errors="replace")


PAT = re.compile(r"^(.*?)\((\d+),(\d+)\): warning (CS\d+): (.*) \[([^\]]+)\]\s*$")


def warnings(path: Path):
    items = []
    for i, line in enumerate(read_log(path).splitlines(), 1):
        m = PAT.match(line.strip())
        if not m:
            continue
        full, ln, col, code, msg, project = m.groups()
        marker = "\\csharp\\WkAccess\\"
        rel = full.split(marker, 1)[1].replace("/", "\\") if marker in full else full.replace("/", "\\")
        items.append((rel, int(ln), int(col), code, msg))
    return items


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True)
    ns = ap.parse_args()
    root = Path(ns.root)
    ev = root / "delivery" / "Feedback" / "evidence"
    pairs = {
        "main-Release": (ev / "00-baseline" / "build-Release" / "build.log", ev / "04-final-integrity" / "builds-main" / "main-Release.log"),
        "main-Debug": (ev / "00-baseline" / "build-Debug" / "build.log", ev / "04-final-integrity" / "builds-main" / "main-Debug.log"),
        "mirror-Release": (ev / "00-baseline" / "build-Release" / "build.log", ev / "03-wiring" / "builds-mirror" / "mirror-Release.log"),
        "mirror-Debug": (ev / "00-baseline" / "build-Debug" / "build.log", ev / "03-wiring" / "builds-mirror" / "mirror-Debug.log"),
    }
    report, ok = {}, True
    lines = []
    for name, (bp, fp) in pairs.items():
        b, f = warnings(bp), warnings(fp)
        # 任务书第5节：按文件、编号、正文与次数比较。行/列只单列说明位置变化，不当作新增/消失警告。
        bc = Counter((x[0], x[3], x[4]) for x in b)
        fc = Counter((x[0], x[3], x[4]) for x in f)
        only_b = list((bc - fc).elements())
        only_f = list((fc - bc).elements())
        positions = []
        bpos = Counter((x[0], x[3], x[4], x[1], x[2]) for x in b)
        fpos = Counter((x[0], x[3], x[4], x[1], x[2]) for x in f)
        for sig in (bc & fc):
            old_pos = sorted((x[3], x[4]) for x in bpos if x[:3] == sig)
            new_pos = sorted((x[3], x[4]) for x in fpos if x[:3] == sig)
            if old_pos != new_pos:
                positions.append({"file": sig[0], "code": sig[1], "text": sig[2], "baselineLineCol": old_pos, "finalLineCol": new_pos})
        entry = {
            "baselineLog": str(bp.relative_to(root)).replace("\\", "/"), "finalLog": str(fp.relative_to(root)).replace("\\", "/"),
            "baselineRawWarningLines": len(b), "finalRawWarningLines": len(f),
            "baselineDistinct": len(bc), "finalDistinct": len(fc), "onlyBefore": len(only_b), "onlyAfter": len(only_f),
            "sameByFileCodeTextCount": bc == fc, "onlyBeforeItems": only_b, "onlyAfterItems": only_f,
            "positionOnlyChanges": positions,
        }
        report[name] = entry
        ok &= bc == fc
        lines.append(f"{name}: raw {len(b)} -> {len(f)}, distinct {len(bc)} -> {len(fc)}, onlyBefore={len(only_b)}, onlyAfter={len(only_f)}, sameFileCodeTextCount={bc == fc}, positionOnlyChanges={len(positions)}")
    out = {"allFourMatchBaselineByFileCodeTextCount": ok, "note": "dotnet 在原日志列两遍、汇总再计一次；按任务书第5节文件/编号/正文/次数作多重集比较，不屏蔽任何警告。路径归一化到 csharp/WkAccess 相对路径；镜像 ModMain 因新增3行，原有CS8604的坐标由670,36移到673,36，仅位置变化且次数仍为2（原日志两遍）。", "modes": report}
    target = ev / "04-final-integrity"
    (target / "warnings-comparison.json").write_text(json.dumps(out, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lines.append("ALL_FOUR_MATCH_BASELINE=" + str(ok))
    (target / "warnings-comparison.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    return 0 if ok else 3


if __name__ == "__main__":
    raise SystemExit(main())
