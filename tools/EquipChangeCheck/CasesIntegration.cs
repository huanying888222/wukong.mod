namespace EquipChangeCheck;

internal static partial class Program
{
    static void RegisterIntegration()
    {
        WeaponBuildAnnouncer.OnAnnounce += text => TestLog.Speaks.Add(text);
        Add("T19","披挂原生请求穿戴","实际 UI 回包后穿上第二件，另一入口重复只报一次",p=>{
            DefineA(); var player=Begin(P(101)); FThreading.Inline=true;
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            var (req,res)=WearMsg(1102);
            req.Head!.Cmd=CsB1.CSMsgCmd.CsCmdActorWearEquipReq;
            res.Head!.Cmd=CsB1.CSMsgCmd.CsCmdActorWearEquipRes;
            var rpc=new CsB1.CSRpc{GamePlayer=player};
            h.UiResult(rpc,new(){CSMsgReq=req,CSMsgRes=res},()=>Lab.Worn(player,P(101),P(102)));
            p.Eq("披挂穿戴回包","触发齐天套装2件套效果",Lab.Shown());
            h.Rpc(rpc.CreateOnActorWearEquipCallBack(()=>{}),req,res);
            p.Eq("双入口不重复","触发齐天套装2件套效果",Lab.Shown());
        });
        Add("T20","披挂原生请求卸下","回调中更新穿戴，按后值结算",p=>{
            DefineA(); var player=Begin(P(101),P(102)); FThreading.Inline=true;
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            var req=new FakeMsg {Head=new FakeHead{Cmd=CsB1.CSMsgCmd.CsCmdActorUnWearEquipReq}, ActorUnWearEquip=new FakeBox { Req=new FakeUnWearReq{EquipUid=1102} } };
            var res=new FakeMsg {Head=new FakeHead{Cmd=CsB1.CSMsgCmd.CsCmdActorUnWearEquipRes}, ActorUnWearEquip=new FakeBox { Res=new FakeRes() } };
            h.UiResult(new(){GamePlayer=player},new(){CSMsgReq=req,CSMsgRes=res},()=>Lab.Worn(player,P(101)));
            p.Eq("披挂卸下回包","失去齐天套装2件套效果",Lab.Shown());
        });
        Add("T21","无关或过期回包","其他物品、其他玩家、流水错、超时、失败或错误应答不能借用实际穿戴",p=>{
            DefineA(); var player=Begin(P(101)); FThreading.Inline=true;
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            var (req,res)=WearMsg(1102);
            var task=new CsB1.CSRpcAsyncRequest{CSMsgReq=req,CSMsgRes=res};
            var rpc=new CsB1.CSRpc{GamePlayer=player};
            Lab.Worn(player,P(101),P(102));
            res.Head!.Cmd=CsB1.CSMsgCmd.CsCmdActorWearEquipRes;
            h.UiResult(rpc,task,()=>{});
            req.Head!.Cmd=CsB1.CSMsgCmd.CsCmdActorWearEquipReq;
            h.UiResult(new(){GamePlayer=new GamePlayer()},task,()=>{});
            h.UiResult(rpc,task,()=>{},true);
            res.Head.Txnid++;
            h.UiResult(rpc,task,()=>{});
            res.Head.Txnid--; res.Head.Ret=1;
            h.UiResult(rpc,task,()=>{});
            res.Head.Ret=0;res.Head.Cmd=CsB1.CSMsgCmd.CsCmdActorUnWearEquipRes;
            h.UiResult(rpc,task,()=>{});
            p.Eq("错误回包静默","静默",Lab.Shown());
            res.Head.Cmd=CsB1.CSMsgCmd.CsCmdActorWearEquipRes;
            h.UiResult(rpc,task,()=>{});
            p.Eq("正确回包仍可用","触发齐天套装2件套效果",Lab.Shown());
        });
        Add("T01","旧穿戴成功不能代报新装备","第1件仍在身上，先到第1件的旧成功，再到第2件",p=>{
            DefineA(); var player=Begin(P(101));
            Lab.Worn(player,P(101),P(102));
            Lab.Wear(1101);
            p.Eq("旧穿戴静默","静默",Lab.Shown());
            Lab.Wear(1102);
            p.Eq("真正穿戴","触发齐天套装2件套效果",Lab.Shown());
        });
        Add("T02","旧卸下不能代报别的装备","旧件早已不在身上，新的卸下成功尚未来",p=>{
            DefineA(); var player=Begin(P(101),P(102));
            Lab.Worn(player,P(101));
            Lab.UnWear(1103);
            p.Eq("旧卸下静默","静默",Lab.Shown());
            Lab.UnWear(1102);
            p.Eq("真正卸下","失去齐天套装2件套效果",Lab.Shown());
        });
        Add("T03","回调体内更新穿戴并回收请求","游戏线程立即执行，回调前一件，回调后两件",p=>{
            DefineA(); var player=Begin(P(101));
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            p.Eq("两条生成闭包","2",h.Hooks.Keys.Count(k=>k.Name.StartsWith("<CreateOnActor")).ToString());
            p.Eq("一条披挂入口","1",h.Hooks.Keys.Count(k=>k.Name=="InvokeRpcCallBack").ToString());
            FThreading.Inline=true;
            var (req,res)=WearMsg(1102);
            var cb=new CsB1.CSRpc().CreateOnActorWearEquipCallBack(()=>{
                Lab.Worn(player,P(101),P(102)); req.ActorWearEquip=null;
            });
            h.Rpc(cb,req,res);
            p.Eq("处理后才取穿戴","触发齐天套装2件套效果",Lab.Shown());
        });
        Add("T04","回调中重启旧结果作废","前缀解码后重启，再返回旧成功",p=>{
            DefineA(); var player=Begin(P(101));
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            var (req,res)=WearMsg(1102);
            var cb=new CsB1.CSRpc().CreateOnActorWearEquipCallBack(()=>{
                EquipChangeAnnouncer.Stop(); EquipChangeAnnouncer.Start(); Lab.Worn(player,P(101),P(102));
            });
            h.Rpc(cb,req,res); TestDispatch.Flush();
            p.Eq("旧响应无效","静默",Lab.Shown());
            Lab.Wear(1102); p.Eq("新轮正常","触发齐天套装2件套效果",Lab.Shown());
        });
        Add("T05","卸下结算时已更新","请求在回调内回收，保留有效标量",p=>{
            DefineA(); var player=Begin(P(101),P(102));
            Lab.Worn(player,P(101)); FThreading.Inline=true;
            var h=new Harmony(); EquipChangeResultPatch.Apply(h);
            var req=new FakeMsg { ActorUnWearEquip=new FakeBox { Req=new FakeUnWearReq{EquipUid=1102} } };
            var res=new FakeMsg { ActorUnWearEquip=new FakeBox { Res=new FakeRes() }, Head=new FakeHead() };
            h.Rpc(new CsB1.CSRpc().CreateOnActorUnWearEquipCallBack(()=>req.ActorUnWearEquip=null),req,res);
            p.Eq("一次失去","失去齐天套装2件套效果",Lab.Shown());
        });
        Add("T06","穿戴表缺少同款实例编号","已穿编号未知，不能反推未装备",p=>{
            DefineFocusGear(); var player=Begin(Lab.Piece(1101,0)); ShowEquipList(1);
            p.Eq("未知不猜","披挂1101",Focus(EquipEntry(1101,5001),1101,"披挂1101"));
        });
        Add("T07","精魄实例未就绪","已穿精魄只有配置编号",p=>{
            var player=Begin(); ShowEquipList(1);
            player.Actor!.Wear!.WearSoulSkill!.SoulSkillId=3101;
            p.Eq("精魄未知","精魄3101",Focus(SoulEntry(3101,8001),3101,"精魄3101"));
        });
        Add("T08","真实提取入口","同款两件，先主槽再二级，保留详情跟踪",p=>{
            DefineFocusGear(); Begin(Lab.Piece(1101,5001)); ShowEquipList(1);
            p.Eq("主槽","槽1：主槽，位置1",Extracted.Invoke(new("BI_EquipSlotItem_1",EquipEntry(1101,5001)))!);
            p.Eq("已穿","披挂1101，已装备",Extracted.Invoke(new("BI_EquipItem_C_123",EquipEntry(1101,5001)))!);
            p.Eq("未穿","披挂1101，未装备",Extracted.Invoke(new("BI_EquipItem_C_123",EquipEntry(1101,5002)))!);
            p.Eq("详情跟踪","1101",BagItemTracker.Tracked.ToString());
        });
        Add("T09","精魄和空格","精魄入口合读，空条目保留",p=>{
            var player=Begin(); ShowEquipList(1);
            player.Actor!.Wear!.WearSoulSkill=new(){Uid=8001,SoulSkillId=3101};
            p.Eq("精魄","精魄3101，已装备",Extracted.Invoke(new("BI_EquipItem_RZD_C_44",SoulEntry(3101,8001)))!);
            p.Eq("空格","装备 (空)",Extracted.Invoke(new("BI_EquipItem_C_45",EquipEntry(0,0)))!);
        });

        const string uid="OnChangeSelectDetailEquipUid", id="OnChangeSelectDetailEquipItemId";
        static (Harmony,UIWeaponBuild) Open(bool role=true,int type=0)
        {
            DefineFocusGear(); var player=Begin(Lab.Piece(1101,5001));
            var bag=player.BagHelper.Items;
            bag[5001]=1101; bag[5002]=1101; bag[6001]=1102;
            var page=WeaponPage(role,type);
            SelectWeapon(page,1101,5001);
            var h=new Harmony(); WeaponBuildPatch.Apply(h);
            h.Weapon(page,"OnUIPageConstructImpl");
            return (h,page);
        }
        Add("T10","同款武器只变实例","已穿→未穿→重复通知→已穿，物品编号不变",p=>{
            var (h,page)=Open();
            SelectWeapon(page,1101,5002); h.Weapon(page,uid); h.Weapon(page,uid); h.Weapon(page,id);
            SelectWeapon(page,1101,5001); h.Weapon(page,uid);
            p.Eq("两次移动各一句","武器1101，未装备 | 武器1101，已装备",Lab.Shown());
        });
        Add("T11","不同武器错开刷新","先更新实例，后更新编号，不能先读旧武器",p=>{
            var (h,page)=Open();
            SelectWeapon(page,1101,6001); h.Weapon(page,uid);
            p.Eq("先不读旧名","静默",Lab.Shown());
            SelectWeapon(page,1102,6001); h.Weapon(page,id); h.Weapon(page,id);
            p.Eq("新名称一次","武器1102，未装备",Lab.Shown());
        });
        static void Finish(Harmony h, UIWeaponBuild page)
        {
            var detail=page.Store.EquipDetailCompare.SelectEquipDetail;
            var method=AccessTools.Method(typeof(DSEquipDetail),"UpdateDetailActionType")!;
            h.Hooks[method].post!.Method.Invoke(null,new object[]{detail});
        }
        Add("T17","铸造与更换共用正式回调","同一个编号，真铸造后进角色页，再切同款不同实例",p=>{
            var (h,page)=Open(false);
            page.Store.ItemPanel=new { InnerActiveItem=new { EquipId=1102,IsBuild=false,CurEquipUid=0UL } };
            SelectWeapon(page,1102,0);
            page.Store.EquipDetailCompare.SelectEquipDetail.DetailActionType.Value="LongPressAction";
            h.Weapon(page,id);
            p.Eq("等待铸造详情","静默",Lab.Shown());
            Finish(h,page); Finish(h,page);
            p.Eq("只报可铸造","武器1102，可铸造",Lab.Shown());
            var (h2,role)=Open();
            role.Store.EquipDetailCompare.SelectEquipDetail.DetailActionType.Value="LongPressAction";
            SelectWeapon(role,1102,6001); h2.Weapon(role,id); Finish(h2,role);
            SelectWeapon(role,1101,5001); h2.Weapon(role,id);
            SelectWeapon(role,1101,5002); h2.Weapon(role,uid); Finish(h2,role);
            p.Eq("没有串报","武器1102，可铸造 | 武器1102，未装备 | 武器1101，已装备 | 武器1101，未装备",Lab.Shown());
        });
        Add("T18","跨页迟到通知","离开铸造页后原详情才到，不能盖住披挂页",p=>{
            var (h,page)=Open(false);
            SelectWeapon(page,1102,0); h.Weapon(page,id);
            var (h2,role)=Open();
            SelectWeapon(role,1101,5002); h2.Weapon(role,uid);
            Finish(h,page); h.Weapon(page,id); Finish(h2,role);
            p.Eq("只读披挂","武器1101，未装备",Lab.Shown());
        });
        Add("T12","真正铸造和树视图","相同事件不附穿戴状态",p=>{
            foreach(var (role,type) in new[]{(false,0),(true,1)}){
                var (h,page)=Open(role,type);
                SelectWeapon(page,1101,5002); h.Weapon(page,uid);
                SelectWeapon(page,1102,6001); h.Weapon(page,id); Finish(h,page);
            }
            p.Eq("保留原名","武器1102 | 武器1102",Lab.Shown());
        });
        Add("T13","离开的角色武器页迟到","旧页失去顶层，迟到事件不能盖住新页",p=>{
            var (h,page)=Open();
            GSG.UIMgr!.Show(new OtherPage());
            SelectWeapon(page,1102,6001); h.Weapon(page,id);
            p.Eq("旧页静默","静默",Lab.Shown());
        });
        Add("T15","武器详情混入前一件实例","编号和实例所属武器冲突时保留名称",p=>{
            var (_,page)=Open();
            SelectWeapon(page,1101,6001);
            p.Eq("不猜穿戴","武器1101",WeaponSuffix(page,1101,"武器1101"));
        });
        Add("T16","旧页视图回调","已返回其它页面，原武器页迟到的树视图通知静默",p=>{
            var (h,page)=Open();
            GSG.UIMgr!.Show(new OtherPage());
            page.Store.WeaponBuildPageType.Value=1;
            h.Weapon(page,"OnChangeWeaponBuildPageType");
            p.Eq("旧视图静默","静默",Lab.Shown());
        });
        Add("T14","重开武器页相同编号","旧页迟到不能串入新页或消耗新页去重",p=>{
            var (h,page)=Open();
            var (_,next)=Open();
            SelectWeapon(page,1102,6001); h.Weapon(page,id);
            p.Eq("旧实例静默","静默",Lab.Shown());
            SelectWeapon(next,1102,6001); h.Weapon(next,id);
            p.Eq("新页正常","武器1102，未装备",Lab.Shown());
        });
    }
}
