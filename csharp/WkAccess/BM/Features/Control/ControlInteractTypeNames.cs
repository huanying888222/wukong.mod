using System.Collections.Generic;

namespace WkAccess.BM.Features.Control;

/// <summary>
/// 交互类型 → 现场播报用的中文类别名。
/// <para><b>2026-12-24（模块化重构·Control 第一步）</b>：原先 <see cref="WkAccess.BM.InteractMonitor"/>
/// 与 <see cref="WkAccess.BM.Navigation.EnvironmentScanner"/> 各存一份完全相同的映射表，
/// 两边只是各自用 <c>TryGetValue</c>。这里收成唯一一份，读取方不变、文字不变，
/// 以后新增交互类型只改这一处，不会出现「当场提示叫宝箱、扫描叫箱子」这种分叉。</para>
/// <para>只做「类型 → 类别名」这一项纯映射；具体名解析（特效/拾取物/采集物/精魄）仍由
/// <see cref="WkAccess.BM.InteractMonitor"/> 与 <see cref="WkAccess.BM.Navigation.EnvironmentScanner"/>
/// 从游戏数据读取，本类不碰任何游戏对象。</para>
/// </summary>
public static class ControlInteractTypeNames
{
    static readonly Dictionary<EInteractType, string> Names = new()
    {
        { EInteractType.RebirthPoint,     "土地庙" },
        { EInteractType.StandardObj,      "宝箱" },
        { EInteractType.StrangeBox,       "宝箱" },
        { EInteractType.Collection,       "采集物" },
        { EInteractType.DropItem,         "掉落物" },
        { EInteractType.TaskNpc,          "NPC" },
        { EInteractType.MeditationPoint,  "打坐点" },
        { EInteractType.Rescue,           "救援目标" },
        { EInteractType.BoLangGu,         "拨浪鼓" },
        { EInteractType.RequireItem,      "道具交互" },
        { EInteractType.Focus,            "焦点" },
        { EInteractType.Cricket,          "蟋蟀" },
    };

    /// <summary>取类型类别名；没有登记的类型返回 false（调用方保留原来的「没有名字」分支）。</summary>
    public static bool TryGet(EInteractType type, out string name) => Names.TryGetValue(type, out name!);
}
