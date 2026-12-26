#!/usr/bin/env python3
"""比较 AD659-05 语音复查快捷键的四份隔离构建日志：按文件/编号/正文/次数，多重集比较，不屏蔽警告。"""
from __future__ import annotations
import collections, json, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EV = ROOT / "evidence"
LOG = EV / "03-builds"
BASELINE = EV / "00-baseline"
RX = re.compile(r"^(?P<file>.*?)\((?P<line>\d+),(?P<col>\d+)\): warning (?P<code>CS\d+): (?P<msg>.*) \[[^\]]+\]\s*$")

def parse(path: Path):
    raw = []
    data = path.read_bytes()
    enc = "utf-16" if data.startswith((b"\xff\xfe", b"\xfe\xff")) else "utf-8-sig"
    for line in data.decode(enc, errors="replace").splitlines():
        m = RX.match(line.strip())
        if not m: continue
        d = m.groupdict()
        p = Path(d["file"])
        # 只保留相对 WkAccess 的路径，避免绝对根造成基线与收尾/镜像假差异。
        try: rel = p.relative_to(ROOT / "csharp" / "WkAccess").as_posix()
        except ValueError:
            try: rel = p.relative_to(ROOT / ".rkwork" / "wiring-mirror" / "csharp" / "WkAccess").as_posix()
            except ValueError: rel = p.name
        raw.append(dict(file=rel, line=int(d["line"]), col=int(d["col"]), code=d["code"], msg=d["msg"]))
    # dotnet build 把同一条警告逐条打两遍；成对折回真实编译警告次数。
    exact = collections.Counter((x["file"], x["line"], x["col"], x["code"], x["msg"]) for x in raw)
    if any(v % 2 for v in exact.values()):
        raise RuntimeError(f"{path}: warning 行不是成对重复，不能安全折算: {[(k[0],k[1],v) for k,v in exact.items() if v%2]}")
    return collections.Counter({k: v // 2 for k, v in exact.items()}), raw

def key(x): return (x[0], x[3], x[4])  # file, code, body
def normalize(counter):
    out = collections.Counter()
    for (file, line, col, code, msg), n in counter.items(): out[(file, code, msg)] += n
    return out

def compare(name, base_path, after_path):
    braw, b = parse(base_path); araw, a = parse(after_path)
    bn, an = normalize(braw), normalize(araw)
    only_b = bn - an; only_a = an - bn
    # 再按文件/编号/正文/次数判断哪些只是位置变化。
    positions = []
    for k in sorted(set(bn) & set(an)):
        if bn[k] != an[k]: continue
        bp = sorted((line, col) for file, line, col, code, msg in braw if (file, code, msg) == k)
        ap = sorted((line, col) for file, line, col, code, msg in araw if (file, code, msg) == k)
        if bp != ap:
            positions.append(dict(file=k[0], code=k[1], count=bn[k], before=bp, after=ap))
    r = dict(name=name, baseline_log=str(base_path.relative_to(ROOT)), after_log=str(after_path.relative_to(ROOT)),
             baseline_raw_rows=len(b), after_raw_rows=len(a), baseline_warnings=sum(bn.values()), after_warnings=sum(an.values()),
             only_before=[dict(file=k[0], code=k[1], msg=k[2], count=v) for k, v in only_b.items()],
             only_after=[dict(file=k[0], code=k[1], msg=k[2], count=v) for k, v in only_a.items()],
             same=(not only_b and not only_a), position_only_changes=positions)
    return r

def main():
    pairs = [
        ("main-Release-vs-baseline", BASELINE / "build-Release" / "build.log", LOG / "main-Release" / "build.log"),
        ("main-Debug-vs-baseline", BASELINE / "build-Debug" / "build.log", LOG / "main-Debug" / "build.log"),
        ("mirror-Release-vs-baseline", BASELINE / "build-Release" / "build.log", LOG / "mirror-Release" / "build.log"),
        ("mirror-Debug-vs-baseline", BASELINE / "build-Debug" / "build.log", LOG / "mirror-Debug" / "build.log"),
    ]
    results = [compare(*p) for p in pairs]
    out = dict(suite="ReviewShortcutCheck-warning-comparison", same_multiset=all(r["same"] for r in results), results=results)
    (EV / "warnings-comparison.json").write_text(json.dumps(out, ensure_ascii=False, indent=2), encoding="utf-8")
    lines = []
    for r in results:
        lines.append(f'{r["name"]}: same={r["same"]} baseline_warnings={r["baseline_warnings"]} after_warnings={r["after_warnings"]} only_before={len(r["only_before"])} only_after={len(r["only_after"])} position_only={len(r["position_only_changes"])}')
        for p in r["position_only_changes"]:
            lines.append(f'  position-only: {p["file"]} {p["code"]} count={p["count"]} {p["before"]} -> {p["after"]}')
    (EV / "warnings-comparison.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    return 0 if out["same_multiset"] else 1

if __name__ == "__main__":
    raise SystemExit(main())
