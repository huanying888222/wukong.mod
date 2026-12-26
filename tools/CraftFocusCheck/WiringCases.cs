using System.Reflection;
using HarmonyLib;
using WkAccess.A11yMod.Patches;
using WkAccess.BM.UI;

namespace CraftFocusCheck;

internal static class WiringCases
{
    public static IEnumerable<TestCase> Create()
    {
        yield return new TestCase
        {
            Id = "I01", Group = "接线/生命周期", Title = "根据信息和详情回调验证五个后置；经注册后置的构造→选中→详情完成整条回放",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(16001, "接线棍");
                CraftFocus.DetailUpdatesObserved = false;
                var h = new Harmony("CraftFocusCheck");
                WeaponBuildPatch.Apply(h);
                c.Input = "对真实 WeaponBuildPatch.Apply 注入假 Harmony，记下实际注册的 postfix 并反射调用";
                c.Expected = "5 个游戏回调钩子；DetailUpdatesObserved=true；经注册后置完整播报：接线棍，可铸造";
                c.Same("钩子数", "5", h.Patches.Count.ToString());
                c.Seq("注册目标", new[]
                {
                    "UIWeaponBuild.OnUIPageConstructImpl",
                    "UIWeaponBuild.OnChangeSelectDetailEquipUid",
                    "UIWeaponBuild.OnChangeSelectDetailEquipItemId",
                    "UIWeaponBuild.OnChangeWeaponBuildPageType",
                    "DSEquipDetail.UpdateDetailActionType",
                }, h.Patches.Select(p => p.Original.DeclaringType?.Name + "." + p.Original.Name));
                c.True("详情钩成功后开启观察", CraftFocus.DetailUpdatesObserved);
                c.True("每条均注册后置", h.Patches.All(p => p.Postfix != null));

                var stage = w.Weapon();
                var construct = h.Patches.Single(p => p.Original.Name == "OnUIPageConstructImpl").Postfix!;
                var select = h.Patches.Single(p => p.Original.Name == "OnChangeSelectDetailEquipItemId").Postfix!;
                var detail = h.Patches.Single(p => p.Original.Name == "UpdateDetailActionType").Postfix!;
                construct.Invoke(null, new object[] { stage.Page });
                stage.ResetSelect(16001, 0, "LongPressAction", true);
                stage.Candidate(16001);
                select.Invoke(null, new object[] { stage.Page });
                detail.Invoke(null, new object[] { stage.Select });
                c.Actual = w.WeaponSaid.Count == 0 ? "<静默>" : string.Join(" | ", w.WeaponSaid);
                c.Same("经真实后置的整句/次数", "接线棍，可铸造", c.Actual);
            },
        };
        yield return new TestCase
        {
            Id = "I02", Group = "接线/生命周期", Title = "详情完成后置同时转发披挂强化；BUI焦点后通过该真实回调完成并只播一次",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(16002, "接线甲");
                var h = new Harmony("CraftFocusCheck");
                CraftFocus.DetailUpdatesObserved = false;
                WeaponBuildPatch.Apply(h);
                var stage = w.Equip();
                stage.ResetSelect(16002, 902, "LongPressAction", true);
                DSEquipBuild.CanEquipBuildResult = true;
                stage.Focus(stage.MakeCell(16002, 902));
                c.Same("后置到来前静默", "0", w.EquipSaid.Count.ToString());
                var detail = h.Patches.Single(p => p.Original.Name == "UpdateDetailActionType").Postfix!;
                detail.Invoke(null, new object[] { stage.Select });
                detail.Invoke(null, new object[] { stage.Select });
                c.Input = "同一真实 DSEquipDetail.UpdateDetailActionType 后置连续调用两次";
                c.Expected = "接线甲，1行1格，共4格，可强化";
                c.Actual = w.EquipSaid.Count == 0 ? "<静默>" : string.Join(" | ", w.EquipSaid);
                c.Same("仅一次可强化播报", c.Expected, c.Actual);
            },
        };
        yield return new TestCase
        {
            Id = "I03", Group = "接线/生命周期", Title = "Stop作废旧待播；重启/重复构造不叠加，旧详情回调不能借新页复活",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(16003, "旧轮棍");
                w.AddEquip(16004, "新轮棍");
                var old = w.Weapon();
                old.Built();
                old.ResetSelect(16003, 0, "LongPressAction", true);
                old.Candidate(16003);
                old.Selection();
                c.Same("旧轮等待中", "0", w.WeaponSaid.Count.ToString());
                WeaponBuildAnnouncer.Stop();
                old.Finalize();
                c.Same("Stop后旧完成回调无声", "0", w.WeaponSaid.Count.ToString());

                var fresh = w.Weapon();
                fresh.Built();
                fresh.ResetSelect(16004, 0, "LongPressAction", true);
                fresh.Candidate(16004);
                fresh.Selection();
                fresh.Finalize();
                TestHooks.WeaponDetailUpdated(old.Select);
                // 重复构造同一页只重置基线，不叠加旧播报；当前同名同ID回调仍按原去重。
                fresh.Built();
                fresh.Selection();
                fresh.Finalize();
                c.Input = "旧页 pending→Stop→旧完成；新页构造→选中→完成→旧完成→同页重复构造/同ID回调";
                c.Expected = "新轮棍，可铸造";
                c.Actual = w.WeaponSaid.Count == 0 ? "<静默>" : string.Join(" | ", w.WeaponSaid);
                c.Same("只新轮一次", c.Expected, c.Actual);
            },
        };
        yield return new TestCase
        {
            Id = "I04", Group = "接线/生命周期", Title = "既有OnAnnounce委托可退订：退订后新完成回调不再送到旧听者",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                int extra = 0;
                Action<string> listener = _ => extra++;
                WeaponBuildAnnouncer.OnAnnounce += listener;
                var s = w.Weapon();
                s.Built();
                w.AddEquip(16005, "听者甲");
                w.AddEquip(16006, "听者乙");
                s.ResetSelect(16005, 0, "LongPressAction", true);
                s.Candidate(16005);
                s.Selection();
                s.Finalize();
                WeaponBuildAnnouncer.OnAnnounce -= listener;
                s.ResetSelect(16006, 0, "LongPressAction", true);
                s.Candidate(16006);
                s.Selection();
                s.Finalize();
                c.Input = "订阅局部听者→第一次播报→退订→第二次播报";
                c.Expected = "世界听者收到2次；退订听者仅1次";
                c.Actual = $"world={w.WeaponSaid.Count}, extra={extra}";
                c.Same("世界听者两次", "2", w.WeaponSaid.Count.ToString());
                c.Same("退订听者只第一次", "1", extra.ToString());
                c.Seq("两句原文", new[] { "听者甲，可铸造", "听者乙，可铸造" }, w.WeaponSaid);
            },
        };
        yield return new TestCase
        {
            Id = "I05", Group = "接线/生命周期", Title = "原N/Y共用详情出口仍在；新增局部逻辑无定时器/线程/延时调用",
            Body = (c, repo) =>
            {
                string prod = Path.Combine(repo, "csharp", "WkAccess");
                string key = File.ReadAllText(Path.Combine(prod, "A11yMod", "KeyBindings.cs"));
                string spell = File.ReadAllText(Path.Combine(prod, "BM", "UI", "SpellBuildAnnouncer.cs"));
                string equip = File.ReadAllText(Path.Combine(prod, "BM", "UI", "EquipBuildAnnouncer.cs"));
                string weapon = File.ReadAllText(Path.Combine(prod, "BM", "UI", "WeaponBuildAnnouncer.cs"));
                string patch = File.ReadAllText(Path.Combine(prod, "A11yMod", "Patches", "UIWeaponBuild.cs"));
                string newLogic = File.ReadAllText(Path.Combine(prod, "A11yMod", "Features", "Page", "TransformDetail.cs"))
                    + File.ReadAllText(Path.Combine(prod, "BM", "UI", "CraftShopFocus.cs"))
                    + File.ReadAllText(Path.Combine(prod, "BM", "UI", "CraftFocus.cs"))
                    + File.ReadAllText(Path.Combine(prod, "A11yMod", "Features", "Page", "CraftFocusPolicy.cs"));
                c.Input = "仅补充核对未改的 KeyBindings N/Y 调用点与本组新增/修改文件的事件/延时关键字";
                c.Expected = "三处原详情方法仍由同一 SpeakCurrentItemDescription 调用；新增逻辑无 Timer/Thread/Task/DelayInvoke/Stopwatch；无新 A11yTolk.Speak";
                c.Actual = "见逐项布尔断言";
                bool keyConnected = key.Contains("var spellDesc = SpellBuildAnnouncer.GetCurrentDescription();", StringComparison.Ordinal)
                    && key.Contains("var wbDesc = WeaponBuildAnnouncer.GetCurrentDescription();", StringComparison.Ordinal)
                    && key.Contains("var ebDesc = EquipBuildAnnouncer.GetCurrentDescription();", StringComparison.Ordinal);
                c.True("原N/Y详情调用链仍在", keyConnected);
                c.True("Spell返回原串仍只交给既有详情出口", spell.Contains("if (isTransform) desc = TransformDetail.InsertMovePauses(desc);", StringComparison.Ordinal)
                    && !spell.Contains("A11yTolk.Speak", StringComparison.Ordinal));
                c.True("披挂焦点只在既有一次OnAnnounce前合句", equip.Contains("CraftFocusPolicy.AppendStatus(_pendingText!, facts)", StringComparison.Ordinal)
                    && equip.Split("OnAnnounce?.Invoke").Length == 4);
                c.True("兵器焦点合句仍走既有OnAnnounce", weapon.Contains("CraftFocusPolicy.AppendStatus(_pendingName!, facts)", StringComparison.Ordinal)
                    && weapon.Contains("AnnounceSelection(finalText);", StringComparison.Ordinal));
                c.True("新增详情完成钩只挂原游戏更新方法", patch.Contains("DSEquipDetail", StringComparison.Ordinal)
                    && patch.Contains("UpdateDetailActionType", StringComparison.Ordinal)
                    && patch.Contains("HookDetailUpdated(harmony)", StringComparison.Ordinal));
                string[] banned = { "System.Threading", "Task.", "Task<", "Timer", "Thread.", "Thread(", "Thread ", "DelayInvoke", "Stopwatch", "BackgroundWorker", "new Thread" };
                var found = banned.Where(token => newLogic.Contains(token, StringComparison.Ordinal)).ToList();
                c.Same("新增逻辑无定时器/线程/延时", "", string.Join(" | ", found));
                c.True("局部逻辑沿用原出口", !newLogic.Contains("A11yTolk.", StringComparison.Ordinal)
                    && !newLogic.Contains("OnAnnounce", StringComparison.Ordinal));
            },
        };
    }
}
