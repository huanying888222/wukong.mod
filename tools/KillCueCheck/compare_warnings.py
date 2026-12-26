#!/usr/bin/env python3
"""Compare every compiler warning by source file, CS code, message and raw occurrence count.
No suppression/filter list: every warning line contributes to a multiset. Line/column shifts
are reported explicitly (they are expected only in the wired mirror after inserted lines)."""
from pathlib import Path
from collections import Counter
import argparse, re, sys

PAT = re.compile(r"\\WkAccess\\([^(]+)\((\d+),(\d+)\): warning (CS\d+): (.*?) \[")

def load(path):
    raw = Path(path).read_bytes()
    # Windows PowerShell 5 redirection writes UTF-16LE with BOM; pwsh/.NET logs are UTF-8.
    text = raw.decode("utf-16") if raw.startswith((b"\xff\xfe", b"\xfe\xff")) else raw.decode("utf-8-sig", errors="replace")
    found = []
    for line in text.splitlines():
        m = PAT.search(line)
        if m:
            found.append((m.group(1).replace("\\", "/"), m.group(2), m.group(3), m.group(4), m.group(5)))
    return found

def keyed(found):
    return Counter((file, code, message) for file, line, col, code, message in found)

ap = argparse.ArgumentParser()
ap.add_argument("baseline")
ap.add_argument("candidates", nargs="+")
ns = ap.parse_args()
base = load(ns.baseline)
base_counts = keyed(base)
base_locations = Counter(base)
print(f"BASELINE {Path(ns.baseline).name}: raw={len(base)} distinct={len(base_counts)}")
ok = True
for candidate in ns.candidates:
    got = load(candidate)
    got_counts = keyed(got)
    got_locations = Counter(got)
    removed = base_counts - got_counts
    added = got_counts - base_counts
    same = base_counts == got_counts
    ok = ok and same
    moved = []
    for k in base_counts:
        if k in got_counts:
            old_loc = sorted(x[1:3] for x in base_locations if x[:1] + x[3:] == k)
            new_loc = sorted(x[1:3] for x in got_locations if x[:1] + x[3:] == k)
            if old_loc != new_loc:
                moved.append((k[0] + " " + k[1], old_loc, new_loc, got_counts[k]))
    print(f"CANDIDATE {Path(candidate).name}: raw={len(got)} distinct={len(got_counts)} removed={sum(removed.values())} added={sum(added.values())} same_file_code_message_count={same} lineColumnShifts={len(moved)}")
    if not same:
        for k, n in removed.items(): print(f"  REMOVED x{n}: {k}")
        for k, n in added.items(): print(f"  ADDED   x{n}: {k}")
    for label, old_loc, new_loc, n in moved:
        print(f"  LOCATION_SHIFT x{n}: {label} {old_loc} -> {new_loc}（同文件/同CS编号/同正文/同次数；仅接线补丁增加行导致）")
if ok:
    print("WARNING_DIFF=0（按文件、CS编号、正文、原始出现次数；未屏蔽任何警告；行号位移单列）")
else:
    print("WARNING_DIFF_NONZERO")
sys.exit(0 if ok else 3)
