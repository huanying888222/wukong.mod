using ResB1;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CommB1;
using HarmonyLib;
using WkAccess.A11yMod;

class RewardTest
{
    static void Assert(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }

    static MethodInfo Method(string type, string name)
    {
        return typeof(SettingGroup).Assembly.GetType("WkAccess.A11yMod.Loot." + type, true)
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
    }

    static void TestRules()
    {
        var result = new AwardList();
        result.Awards.Add(new ItemOne {Id=11, Num=19});
        result.Awards.Add(new ItemOne {Id=12, Num=23});
        result.Awards.Add(new ItemOne {Id=13, Num=2});
        var kill = Method("RewardRules", "ForKill");
        for (int mask = 0; mask < 4; mask++)
        {
            bool exp = (mask & 1) != 0, spirit = (mask & 2) != 0;
            var copy = (AwardList)kill.Invoke(null, new object[]{result,11,12,exp,spirit});
            Assert(copy.Awards[0].Num == (exp ? 38 : 19) && copy.Awards[1].Num == (spirit ? 46 : 23)
                && copy.Awards[2].Num == 2 && result.Awards[0].Num == 19 && result.Awards[1].Num == 23, "kill " + mask);
        }
        foreach (int n in new[]{-1,0,int.MaxValue})
        {
            result.Awards[0].Num = n;
            Assert(ReferenceEquals(kill.Invoke(null, new object[]{result,11,12,true,true}),result),"range");
        }
        result.Awards[0].Num = 1;
        Assert(ReferenceEquals(kill.Invoke(null, new object[]{result,12,12,true,true}),result),"same ID");
        result.Awards.Add(result.Awards[0]);
        Assert(ReferenceEquals(kill.Invoke(null, new object[]{result,11,12,true,true}),result),"duplicate");
        Console.WriteLine("PASS 4 multiplier combinations, boundaries and originals");
    }

    static void NoOp() {}

    static void TestOptions()
    {
        var create = Method("RewardOptions","CreateGroup");
        var start = Method("RewardOptions","Start");
        var stop = Method("RewardOptions","Stop");
        var h = new Harmony("test.reward.local");
        var other = new Harmony("test.reward.foreign");
        var unit = AccessTools.TypeByName("CsB1.CSRpc").GetMethod("HandleBagDropUnitAwardReq");
        var buff = unit.DeclaringType.GetMethod("AppendBuffAdditionDrop");
        var build = typeof(SettingsRegistry).GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic);
        for (int i=0;i<2;i++)
        {
            build.Invoke(null,null);
            Assert(SettingsRegistry.Groups.Count(g => g.Items.Any(d => d.Key == "loot.v1.Exp")) == 1, "registry");
            Assert(SettingsRegistry.Groups.Last().Items.Count == 2, "menu count");
        }
        var group = SettingsRegistry.Groups.Last();
        Console.WriteLine("PASS registry x2: " + group.Name + " / " + string.Join(", ",group.Items.Select(d => d.Name)));
        start.Invoke(null, new object[]{h});
        Assert(group.Items.Count == 2 && group.Items.All(d => !d.ReadBool()) && !h.GetPatchedMethods().Any(), "default");
        for (int i=0;i<2;i++)
        foreach (var d in group.Items)
        {
            var reason = d.VetoSetBool(true);
            Assert(reason == null, d.Key + " " + reason);
            d.ApplyBool(true);
            Assert(d.ReadBool(), "set " + d.Key);
            d.ApplyBool(false);
            Assert(!d.ReadBool(), "off " + d.Key);
        }
        var info = Harmony.GetPatchInfo(unit);
        Assert(info.Prefixes.Count == 0 && info.Postfixes.Count == 1 && info.Finalizers.Count == 0 &&
            h.GetPatchedMethods().Count() == 1, "duplicate patches");
        stop.Invoke(null,null);
        h.UnpatchAll(h.Id);
        Console.WriteLine("PASS default off, enabled twice, no duplicate hooks, removed");
        group = (SettingGroup)create.Invoke(null,null);
        group.Items[1].ApplyBoolFromConfig(true);
        start.Invoke(null,new object[]{h});
        Assert(group.Items[1].ReadBool() && !group.Items[0].ReadBool() && h.GetPatchedMethods().Count()==1, "restore");
        other.Patch(buff,prefix:new HarmonyMethod(typeof(RewardTest),"NoOp"));
        Assert(group.Items.All(d => d.VetoSetBool(true) != null), "foreign buff");
        stop.Invoke(null,null);
        h.UnpatchAll(h.Id);
        Assert(!group.Items[1].ReadBool() && other.GetPatchedMethods().Count()==1, "foreign owner");
        other.UnpatchAll(other.Id);
        Console.WriteLine("PASS restore, conflict rejection, foreign patch preserved");
    }

    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == new AssemblyName(e.Name).Name);
            if (loaded != null) return loaded;
            foreach (var dir in args.Take(3).Concat(new[]{Path.Combine(args[1],"Mods","WkAccess")}))
            {
                var path = Path.Combine(dir, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(path)) return dir == args[0] ? Assembly.Load(File.ReadAllBytes(path)) : Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            using (var stream = File.OpenRead(args[3]))
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var reader = new BinaryReader(stream))
            {
                Assert(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") ==
                    "CBA6127DF85FE6AEDF5A71B398F268C8A963C7B19582C3CAC087462518358E9A", "build 21393610 required");
                stream.Position = 420873824;
                Assert(Assembly.Load(reader.ReadBytes(3836416)).GetName().Name == "GSE.ProtobufDB", "game data");
            }
            Assembly.Load(File.ReadAllBytes(Path.Combine(args[0], "B1UI_GSE.Script.dll")));
            TestRules();
            TestOptions();
            return 0;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
}
