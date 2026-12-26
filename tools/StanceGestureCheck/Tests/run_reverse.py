#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""AD659-42 逐项单故障反向验证。

每个变体只在本副本 _stance-work/reverse/Vxx 下建立独立 .cs 源副本，只改一处语义
（V07 是同一“键盘被误当 DPad 来源”故障的两处必需改动），调用工具真实编译并在
指定用例返回 3、命中指定断言代码。工具构建失败/旧产物/工具错误都不算检出。
"""
import argparse
import json
import pathlib
import shutil
import subprocess
import sys
import time

HERE = pathlib.Path(__file__).resolve().parent
TOOL = HERE.parent
REPO = HERE.parents[2]


def edit(path, old, new):
    return {"path": path, "old": old, "new": new}


GATE = r"A11yMod\Patches\StanceGestureGate.cs"
POLICY = r"A11yMod\Features\Control\StanceGesturePolicy.cs"
XINPUT = r"BM\Navigation\XInputPoller.cs"

VARIANTS = [
    {
        "id": "V01",
        "error": "前两下偷切（DPad 按住时原生动作直接放行）",
        "case": "T01",
        "code": "T.0.199.199.req1",
        "edits": [edit(GATE,
            "                if (_captured == null && Policy.Pending == direction)\n"
            "                    _captured = new Captured { Instance = __instance, ActionId = __0, TriggerEvent = __1, Value = __2 };\n"
            "                __result = false;\n"
            "                return false;\n",
            "                if (_captured == null && Policy.Pending == direction)\n"
            "                    _captured = new Captured { Instance = __instance, ActionId = __0, TriggerEvent = __1, Value = __2 };\n"
            "                return true; // INJECTED FAULT V01: let first two DPad presses run native\n")],
    },
    {
        "id": "V02",
        "error": "延迟首扫（左第一下松开后反馈被异步推迟）",
        "case": "T01",
        "code": "T.0.199.199.fb1",
        "edits": [edit(XINPUT,
            "                FThreading.RunOnGameThread(NavMenu.OnShortPress);\n",
            "                System.Threading.Tasks.Task.Delay(80).ContinueWith(_ => FThreading.RunOnGameThread(NavMenu.OnShortPress)); // INJECTED FAULT V02\n")],
    },
    {
        "id": "V03",
        "error": "双击等第三下（右锁定询问被延迟到第三次松开）",
        "case": "T12",
        "code": "T12.04",
        "edits": [edit(XINPUT,
            "                           && NavMenu.CurrentMode == NavMenu.Mode.Idle && NavMenu.IsInteractLocked\n"
            "                           && ControlGestureRules.IsDoublePress(nowRelR, _rightReleasedAt, DOUBLE_PRESS_MS);\n",
            "                           && NavMenu.CurrentMode == NavMenu.Mode.Idle && NavMenu.IsInteractLocked\n"
            "                           && StanceGestureGate.Ledger.Count >= 2 /* INJECTED FAULT V03: wait for third press */\n"
            "                           && ControlGestureRules.IsDoublePress(nowRelR, _rightReleasedAt, DOUBLE_PRESS_MS);\n")],
    },
    {
        "id": "V04",
        "error": "确认框串入切棍（确认框内 DPad 原生调用被放行）",
        "case": "T12",
        "code": "T12.11",
        "edits": [edit(GATE,
            "            if ((_heldMask & bit) != 0)\n"
            "            {\n",
            "            if ((_heldMask & bit) != 0)\n"
            "            {\n"
            "                if (global::WkAccess.BM.Navigation.NavMenu.CurrentMode == global::WkAccess.BM.Navigation.NavMenu.Mode.TeleportConfirm) return true; // INJECTED FAULT V04\n")],
    },
    {
        "id": "V05",
        "error": "201毫秒仍凑成三连（窗口上界由200放宽到201）",
        "case": "T03",
        "code": "T.0.201.201.cnt2",
        "edits": [edit(POLICY,
            "    internal const long ReleaseWindowMs = 200;\n",
            "    internal const long ReleaseWindowMs = 201; // INJECTED FAULT V05\n")],
    },
    {
        "id": "V06",
        "error": "未成功就念（第三下发出请求即读目标词，不等Success）",
        "case": "K10",
        "code": "K10.03",
        "edits": [edit(GATE,
            "            if (_captured != null)\n"
            "            {\n"
            "                ReplayCaptured();\n"
            "            }\n",
            "            if (_captured != null)\n"
            "            {\n"
            "                ReplayCaptured();\n"
            "                global::WkAccess.A11y.A11yTolk.Speak(StanceName(direction), true); // INJECTED FAULT V06: request treated as success\n"
            "            }\n")],
    },
    {
        "id": "V07",
        "error": "屏蔽键盘（键盘Z/X/C被误认成DPad来源并拦截）",
        "case": "T14",
        "code": "T14.0.pass",
        "edits": [
            edit(GATE,
                "        if (!_active) return;\n"
                "        _lastKeyWasGamepad = false;\n"
                "        _captured = null;\n",
                "        if (!_active) return;\n"
                "        _lastKeyWasGamepad = true; _heldMask |= 7; // INJECTED FAULT V07: classify keyboard as DPad\n"
                "        _captured = null;\n"),
            edit(GATE,
                "        if (!_lastKeyWasGamepad) return false;\n"
                "        try { return BGW_EnhancedInputMgrV2.GetCurrentInputType() == EGSInputType.Gamepad; }\n"
                "        catch { return true; }",
                "        return true; // INJECTED FAULT V07: ignore key device"),
        ],
    },
    {
        "id": "V08",
        "error": "屏蔽下键（十字键下被新接线提前吞掉）",
        "case": "T16",
        "code": "T16.01",
        "edits": [edit(XINPUT,
            "            else if (key.Equals(EKeys.Gamepad_DPad_Down))\n"
            "            {\n"
            "                if (_dpDownHeld) return;\n",
            "            else if (key.Equals(EKeys.Gamepad_DPad_Down))\n"
            "            {\n"
            "                return; // INJECTED FAULT V08: swallow Down before original handler\n"
            "                if (_dpDownHeld) return;\n")],
    },
    {
        "id": "V09",
        "error": "200毫秒闭区间被误拒（窗口上界由200缩到199）",
        "case": "T02",
        "code": "T.0.200.200.cnt2",
        "edits": [edit(POLICY,
            "    internal const long ReleaseWindowMs = 200;\n",
            "    internal const long ReleaseWindowMs = 199; // INJECTED FAULT V09\n")],
    },
    {
        "id": "V10",
        "error": "长按被当作短按续账（忽略shortPress=false）",
        "case": "K04",
        "code": "K04.02",
        "edits": [edit(POLICY,
            "        if (!eligible || !shortPress || !downEligible || nowMs < downAt)\n",
            "        if (!eligible || !downEligible || nowMs < downAt) // INJECTED FAULT V10: ignore shortPress\n")],
    },
    {
        "id": "V11",
        "error": "传送询问未优先清账（双击后仍把第二下计入三连）",
        "case": "K07",
        "code": "K07.0.399.count",
        "edits": [edit(POLICY,
            "        if (teleportRequested)\n",
            "        if (false /* INJECTED FAULT V11: ignore teleportRequested */)\n")],
    },
]


def copy_sources(src, dst):
    if dst.exists():
        shutil.rmtree(dst)
    dst.mkdir(parents=True)
    count = 0
    for p in src.rglob("*.cs"):
        rel = p.relative_to(src)
        if any(part.lower() in ("bin", "obj") for part in rel.parts):
            continue
        q = dst / rel
        q.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(p, q)
        count += 1
    return count


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", action="append", default=[])
    ap.add_argument("--main-root", default=str(REPO / "csharp" / "WkAccess"))
    ap.add_argument("--wired-root", default=str(REPO / "csharp" / "WkAccess"))
    ap.add_argument("--out", default=str(REPO / "_stance-work" / "reverse"))
    args = ap.parse_args()
    out = pathlib.Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    wanted = set(args.only)
    selected = [v for v in VARIANTS if not wanted or v["id"] in wanted]
    wired = pathlib.Path(args.wired_root).resolve()
    if selected and not wired.is_dir():
        print("missing wired-root (temporary full mirror):", wired)
        return 2
    summary = []
    all_ok = True
    for v in selected:
        vid = v["id"]
        vd = out / vid
        if vid not in [x["id"] for x in VARIANTS]:
            print("unknown", vid)
            return 2
        mod = vd / "csharp" / "WkAccess"
        n = copy_sources(wired, mod)
        ok_edits = True
        for e in v["edits"]:
            p = mod / pathlib.Path(e["path"])
            text = p.read_text(encoding="utf-8").replace("\r\n", "\n")
            old = e["old"].replace("\r\n", "\n")
            cnt = text.count(old)
            if cnt != 1:
                print(f"{vid}: edit anchor count {cnt} in {p}")
                ok_edits = False
                break
            p.write_text(text.replace(old, e["new"].replace("\r\n", "\n")), encoding="utf-8", newline="\n")
        if not ok_edits:
            all_ok = False
            summary.append({"id": vid, "error": v["error"], "status": "TOOL_ERROR", "reason": "bad edit anchor"})
            continue
        reports = vd / "_reports"
        build = vd / "_build"
        if reports.exists():
            shutil.rmtree(reports)
        if build.exists():
            shutil.rmtree(build)
        cmd = [
            "powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
            "-File", str(TOOL / "run.ps1"),
            "-ModRoot", str(mod), "-BuildRoot", str(build), "-ReportRoot", str(reports),
            "--case", v["case"],
        ]
        started = time.time()
        cp = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=900)
        raw = cp.stdout.decode("utf-8", "replace")
        (vd / "run.out.txt").write_text(raw, encoding="utf-8")
        results = list(reports.glob("run-*/results.json")) if reports.exists() else []
        observed_code = None
        status = None
        wired_report = None
        if results:
            data = json.loads(max(results, key=lambda p: p.stat().st_mtime).read_text(encoding="utf-8"))
            wired_report = data.get("wired")
            if data.get("results"):
                observed_code = data["results"][0].get("FailureCode")
                status = data["results"][0].get("Status")
        dll = build / "bin" / "Release" / "net8.0" / "StanceGestureCheck.dll"
        entry = {
            "id": vid,
            "error": v["error"],
            "case": v["case"],
            "expectedFailureCode": v["code"],
            "observedFailureCode": observed_code,
            "observedStatus": status,
            "toolExit": cp.returncode,
            "buildSucceeded": cp.returncode in (0, 3) and dll.exists(),
            "freshDllExists": dll.exists(),
            "wiredDetected": wired_report,
            "sourceCopies": n,
            "seconds": round(time.time() - started, 2),
            "ok": cp.returncode == 3 and dll.exists() and status == "FAIL" and observed_code == v["code"] and wired_report is True,
        }
        entry["status"] = "CAUGHT" if entry["ok"] else "NOT_CAUGHT"
        summary.append(entry)
        all_ok &= entry["ok"]
        print(f"{vid} {entry['status']} exit={cp.returncode} code={observed_code} expected={v['code']} :: {v['error']}", flush=True)
    (out / "reverse-summary.json").write_text(json.dumps({"variants": summary, "allCaught": all_ok}, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"TOTAL {len(summary)} caught={sum(1 for x in summary if x.get('ok'))} allCaught={all_ok} summary={out / 'reverse-summary.json'}")
    return 0 if all_ok else 1


if __name__ == "__main__":
    sys.exit(main())
