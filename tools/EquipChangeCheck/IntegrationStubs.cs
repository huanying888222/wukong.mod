using System.Reflection;
namespace WkAccess.A11y.UE { internal interface Marker {} }
namespace CommB1 { internal interface Marker {} }
public class GSUIPage {}
public enum EnPageID { EquipMain, WeaponBuild=46, RoleWeaponBuild=47 }
public enum EEquipSlotType { SoulSkill=7 }
public sealed class BagIndex
{
    public Dictionary<ulong,int> Items = new();
    public int GetEquipIdByUid(ulong uid) => Items.GetValueOrDefault(uid);
}
public record UUserWidget(string Name, object? Entry)
{
    public string GetFName() => Name;
}
public static class EquipLayout
{
    public static string SlotName(int i) => "槽"+i;
    public static string PositionText(int i) => "位置"+i;
}
public static class BagItemTracker
{
    public static int Tracked;
    public static int CurrentSoulSkillId => Tracked;
    public static string ResolveEquipName(int id) => "武器"+id;
    public static string ResolveSoulSkillName(int id) => "精魄"+id;
    public static string? ResolveItemName(int id) => null;
    public static string? ResolveEquipAttributeText(int id) => null;
    public static string? BuildEquipCostTextFromDetail(object detail) => null;
    public static string? BuildKeyCostTextFromDetail(object detail) => null;
    public static void UpdateFromEquipSlot(UUserWidget w) { }
    public static void UpdateFromSoulSkillSlot(UUserWidget w) { }
    public static void UpdateFromSoulSkillEntry(int id) => Tracked=id;
    public static void UpdateFromEquipEntry(int id) => Tracked=id;
    public static object? TryGetEntryDataStore(UUserWidget w) => w.Entry;
    public static int TryGetIdFromDataStore(object? obj) =>
        obj is DSEquipSlot s ? s.EquipSlot?.EquipId ?? s.SoulSkillSlot?.SoulSkillId ?? 0 : 0;
}
public static class NpcInteractAnnouncer { public static string? ResolveItemTier(int id)=>null; }
namespace CsB1
{
    public enum CSMsgCmd { Other, CsCmdActorWearEquipReq, CsCmdActorWearEquipRes, CsCmdActorUnWearEquipReq, CsCmdActorUnWearEquipRes }
    public sealed class CSRpcAsyncRequest
    {
        internal EquipChangeCheck.Program.FakeMsg? CSMsgReq, CSMsgRes;
    }
    public class CSRpc
    {
        public GamePlayer? GamePlayer;
        public void InvokeRpcCallBack(CSRpcAsyncRequest task, bool timeout) {}
        public Action<bool,object,object> CreateOnActorWearEquipCallBack(Action result)
            => (timeout,req,res) => result();
        public Action<bool,object,object> CreateOnActorUnWearEquipCallBack(Action result)
            => (timeout,req,res) => result();
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo? Method(Type t,string name,Type[] args) =>
            t.GetMethod(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static,null,args,null);
        public static MethodInfo? Method(Type t,string name) =>
            t.GetMethod(name, BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static);
    }
    public class HarmonyMethod
    {
        public readonly MethodInfo Method;
        public HarmonyMethod(MethodInfo m) => Method=m;
        public HarmonyMethod(Type t,string n) => Method=AccessTools.Method(t,n)!;
    }
    // 记录生产补丁实际登记的目标与方法，按前缀、原生体、后缀的顺序回放。
    public class Harmony
    {
        public Dictionary<MethodBase,(HarmonyMethod? pre,HarmonyMethod? post)> Hooks = new();
        public void Patch(MethodBase m,HarmonyMethod? prefix=null,HarmonyMethod? postfix=null) => Hooks[m]=(prefix,postfix);
        public void Rpc(Action<bool,object,object> cb,object req,object res)
        {
            var pair=Hooks[cb.Method];
            var args=new object?[]{cb.Method,false,req,res,null}.Take(pair.pre!.Method.GetParameters().Length).ToArray();
            pair.pre.Method.Invoke(null,args);
            cb(false,req,res);
            pair.post?.Method.Invoke(null,new[]{args[^1]});
        }
        public void UiResult(CsB1.CSRpc rpc, CsB1.CSRpcAsyncRequest task, Action inside, bool timeout=false)
        {
            var target=AccessTools.Method(typeof(CsB1.CSRpc),nameof(CsB1.CSRpc.InvokeRpcCallBack))!;
            if (!Hooks.TryGetValue(target,out var pair)) { inside(); return; }
            var args=new object?[]{rpc,task,timeout,null};
            pair.pre!.Method.Invoke(null,args);
            inside();
            pair.post!.Method.Invoke(null,new[]{args[3]});
        }
        public void Weapon(UIWeaponBuild page,string method)
        {
            var target=AccessTools.Method(typeof(UIWeaponBuild),method)!;
            if(Hooks.TryGetValue(target,out var h)) h.post!.Method.Invoke(null,new object[]{page});
        }
    }
}
