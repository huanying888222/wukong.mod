using System.Reflection;
using WkAccess.A11y;
using CommB1;
using CsB1;
using ResB1;

namespace WkAccess.A11yMod.Assist;

// Scope the hooks to the local game's real drop requests. No edits to the shared tables or save.
internal sealed class GameRewards : IDisposable
{
    internal const string Drop = "assist.rareDrops", Exp = "assist.experience", Will = "assist.will";
    private static GameRewards? _active;
    [ThreadStatic] private static Request? _request;
    private readonly Harmony _hooks;
    internal GameRewards(Harmony harmony) => _hooks = harmony;
    private readonly List<(MethodInfo Target,MethodInfo Patch)> _installed=new();
    private bool _playing, _failed, _disposed, _drops, _scale;
    private GamePlayer? _player;
    private sealed class Request
    {
        public readonly GamePlayer Player;
        public readonly bool Unit;
        public bool Scaled;
        internal Request(GamePlayer player,bool unit) => (Player,Unit)=(player,unit);
    }

    private void Patch(Type type,string method,int parameters,string? before=null,string? after=null,string? end=null)
    {
        var original=AccessTools.Method(type,method);
        if (original==null || original.GetParameters().Length!=parameters) throw new MissingMethodException(type.FullName,method);
        HarmonyMethod? Callback(string? name)
        {
            if (name==null) return null;
            var patch=AccessTools.Method(typeof(GameRewards),name) ?? throw new MissingMethodException(name);
            _installed.Add((original,patch));
            return new HarmonyMethod(patch);
        }
        _hooks.Patch(original,prefix:Callback(before),postfix:Callback(after),finalizer:Callback(end));
    }

    internal bool NeedsBinding => !_disposed && !_failed &&
        (!_playing || !ReferenceEquals(_player, GSG.GamePlayer));

    internal void Refresh(bool drops, bool scale)
    {
        _playing=false;
        if (_disposed) return;
        if (_drops != drops || _scale != scale)
        {
            Clear();
            (_drops, _scale) = (drops, scale);
        }
        if (!FThreading.IsInGameThread() || GSG.Context==null ||
            !GSG.IsPlayerReady() || GSG.GamePlayer is not { } player || !player.IsLocalPlayer())
        { _player=null; return; }
        if (_failed) return;
        if (_installed.Count==0)
        {
            try
            {
                Patch(typeof(CSRpc),"HandleBagDropUnitAwardReq",3,nameof(Begin),end:nameof(End));
                if (drops && !CombatAssists.ExternalDrops)
                {
                    Type drop=typeof(GSG).Assembly.GetType("b1.DropUtil",true)!;
                    Patch(typeof(CSRpc),"HandleBagDropCollectionAwardReq",3,nameof(Begin),end:nameof(End));
                    Patch(typeof(CSRpc),"HandleBagCommDropReq",3,nameof(Begin),end:nameof(End));
                    Patch(drop,"CalcRandonAwardList",2,nameof(BeforeRoll));
                }
                if (scale) Patch(typeof(CSRpc),"AppendBuffAdditionDrop",2,after:nameof(AfterBonuses));
                _active=this;
                A11yLog.Info($"[GameRewards] 原生结算已接入，稀有掉落={drops}，倍率={scale}");
            }
            catch(Exception error)
            {
                Clear(); _failed=true;
                CombatAssists.Fault("assist.attach",error);
                return;
            }
        }
        _player=player;
        _playing=true;
    }

    private bool Local(GamePlayer player) => !_disposed && _playing && CombatAssists.InWorld &&
        ReferenceEquals(player,_player) && player!=null && ReferenceEquals(player,GSG.GamePlayer) &&
        player.IsLocalPlayer() && GSG.IsPlayerReady() && player.RoleData?.RoleCs?.Bag!=null;

    private static void Begin(CSRpc __instance,GamePlayer __0,MethodBase __originalMethod,out Request? __state)
    {
        __state=null;
        if (!FThreading.IsInGameThread()) return;
        __state=_request;
        _request=null;
        try
        {
            if (_active?.Local(__0)==true && ReferenceEquals(__instance,__0.Rpc))
                _request=new Request(__0,__originalMethod.Name=="HandleBagDropUnitAwardReq");
        }
        catch(Exception e) { CombatAssists.Fault("assist.request",e); }
    }

    private static void End(Request? __state)
    {
        if (FThreading.IsInGameThread()) _request=_active==null?null:__state;
    }

    // CalcRandonAwardList is called only after IsDropLimitParamMatch and the separate unique roll.
    private static void BeforeRoll(ref CommDropRuleDesc __0,object __1)
    {
        if (!FThreading.IsInGameThread() || _request is not { } request || _active is not { } owner) return;
        try
        {
            if (!CombatAssists.Enabled(Drop) || !owner.Local(request.Player) ||
                __1?.GetType().FullName!="b1.PlayerDropParam" ||
                __1.GetType().GetProperty("PlayerMgr")?.GetValue(__1) is not PlayerDataMgr mgr ||
                !ReferenceEquals(mgr.Player,request.Player) || Guaranteed(__0) is not { } copy) return;
            __0=copy;
            A11yLog.Info($"[GameRewards] 已应用稀有掉落规则 {copy.DropId}，物品 {copy.RandDrop[0].ItemId}");
        }
        catch(Exception e) { CombatAssists.Fault("assist.roll",e); }
    }

    // Keep the live input and all non-rate fields unchanged. Also exercised
    // against this build's protobuf classes in the isolated loader test.
    internal static CommDropRuleDesc? Guaranteed(CommDropRuleDesc original)
    {
        if (original?.RandDrop?.Count != 1) return null;
        var item = original.RandDrop[0];
        if (item == null || !GameAssistRules.Matches(original.DropId,item.ItemId,(int)original.RollType,
            original.GroupDropRate,item.Rate,item.MinNum,item.MaxNum,original.RandDrop.Count)) return null;
        var copy = original.Clone();
        if (ReferenceEquals(copy,original) || ReferenceEquals(copy.RandDrop[0],item)) return null;
        copy.GroupDropRate = 10000;
        copy.RandDrop[0].Rate = 10000;
        return copy;
    }

    private static void AfterBonuses(GamePlayer __0,List<ItemOne> __1)
    {
        if (!FThreading.IsInGameThread() || _request is not {Unit:true,Scaled:false} request ||
            _active is not { } owner) return;
        try
        {
            if (!ReferenceEquals(request.Player,__0) || !owner.Local(__0) || __1==null) return;
            request.Scaled=true;
            int exp=CombatAssists.Experience,will=CombatAssists.Will;
            if (exp==1 && will==1) return;
            int expId=GameDBRuntime.GetItemIdByType((ItemType)2);
            int willId=GameDBRuntime.GetSpiritItemId((MoneyType)1);
            // The game merges duplicate items in unit rewards. Reject unexpected duplicates.
            ItemOne? experience=null,money=null;
            foreach (var item in __1)
            {
                if (item==null) return;
                if (item.Id==expId) { if (experience!=null) return; experience=item; }
                if (item.Id==willId) { if (money!=null) return; money=item; }
            }
            if (experience!=null) experience.Num=GameAssistRules.Scale(experience.Id,experience.Num,expId,willId,exp,will);
            if (money!=null) money.Num=GameAssistRules.Scale(money.Id,money.Num,expId,willId,exp,will);
        }
        catch(Exception e) { CombatAssists.Fault("assist.scale",e); }
    }

    internal void Suspend()
    {
        _playing = false;
        _player = null;
        _request = null;
    }

    public void Clear()
    {
        _playing=false; _failed=false; _player=null;
        if (ReferenceEquals(_active,this)) { _active=null; _request=null; }
        foreach (var hook in _installed)
            try { _hooks.Unpatch(hook.Target,hook.Patch); }
            catch(Exception e) { CombatAssists.Fault("assist.remove",e); }
        _installed.Clear();
    }
    public void Dispose() { _disposed=true; Clear(); }
}
