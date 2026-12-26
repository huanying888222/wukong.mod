"""Read-only comparison of MSBuild warnings by file/code/message/location and raw line count."""
from pathlib import Path
import re, json, sys
from collections import Counter, defaultdict
root = Path(sys.argv[1])
pat = re.compile(r"^(.*)\((\d+),(\d+)\): warning (\w+): (.*?) \[.*\]$")
files = {
    "initial": "evidence/initial/build-main-Release.log",
    "main-release": "evidence/build/main/Release.log",
    "main-debug": "evidence/build/main/Debug.log",
    "mirror-release": "evidence/build/mirror/Release.log",
    "mirror-debug": "evidence/build/mirror/Debug.log",
}
sets = {}
for kind, rel in files.items():
    rows = []
    raw = (root / rel).read_bytes()
    text = raw.decode("utf-16" if raw.startswith((b"\xff\xfe", b"\xfe\xff")) else "utf-8-sig", errors="replace")
    for line in text.splitlines():
        m = pat.match(line)
        if m:
            path = m.group(1)
            low = path.lower()
            at = low.find("\\wkaccess\\")
            source = path[at + len("\\wkaccess\\"):] if at >= 0 else Path(path).name
            rows.append(dict(file=source.replace("\\", "/"), line=int(m.group(2)), col=int(m.group(3)), code=m.group(4), msg=m.group(5)))
    sets[kind] = rows

def key(x):
    return (x["file"], x["code"], x["msg"], x["col"])

pairs = [("initial", "main-release"), ("initial", "main-debug"), ("main-release", "main-debug"), ("main-release", "mirror-release"), ("mirror-release", "mirror-debug")]
report = {"schema": "pagehelp-warnings-v1", "sets": {}, "comparisons": []}
for kind, rows in sets.items():
    report["sets"][kind] = {"rawWarningLines": len(rows), "distinctWarnings": len(set((x["file"], x["line"], x["col"], x["code"], x["msg"]) for x in rows)), "compilerSummaryWarnings": len(rows) // 2}
for a, b in pairs:
    ca, cb = Counter(key(x) for x in sets[a]), Counter(key(x) for x in sets[b])
    missing = list((ca - cb).elements()); added = list((cb - ca).elements())
    la, lb = defaultdict(list), defaultdict(list)
    for x in sets[a]: la[key(x)].append(x["line"])
    for x in sets[b]: lb[key(x)].append(x["line"])
    moved = []
    for k in sorted(set(la) & set(lb)):
        if sorted(set(la[k])) != sorted(set(lb[k])):
            moved.append({"file": k[0], "code": k[1], "col": k[3], "fromLines": sorted(set(la[k])), "toLines": sorted(set(lb[k]))})
    report["comparisons"].append({"from": a, "to": b, "removed": len(missing), "added": len(added), "moved": moved})
out = json.dumps(report, ensure_ascii=False, indent=2)
Path(sys.argv[2]).write_text(out + "\n", encoding="utf-8")
print(out)
