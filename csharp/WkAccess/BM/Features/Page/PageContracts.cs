using System;

namespace WkAccess.BM.Features.Page;

/// <summary>行囊二级分类变化的裁决：忽略、只建基线、播报。</summary>
public enum PageBagTabDecision
{
    Skip,
    Baseline,
    Announce,
}

/// <summary>物品/装备/精魄/天赋聚焦跟踪的种类。</summary>
public enum PageItemFocusKind
{
    None,
    BagItem,
    Equip,
    Talent,
    SoulSkill,
}

/// <summary>设置页"能改值"的行种类（由控件类名前缀判定）。</summary>
public enum PageSettingsRowKind
{
    None,
    Slider,
    Fixed,
    Menu,
}

/// <summary>一次设置值变化通知的裁决：不念，或给出这一句的文本。</summary>
public readonly struct PageSettingsValueDecision
{
    public PageSettingsValueDecision(bool announce, string? text)
    {
        Announce = announce;
        Text = text;
    }

    public bool Announce { get; }
    public string? Text { get; }
}

internal interface IItemFocusPolicy
{
    PageItemFocusKind Classify(string? type, Func<bool> equip, Func<bool> soul, Func<bool> item);
}

internal interface IBagTabPolicy
{
    int LastTab { get; }
    void SetBaseline(int? currentTab);
    void Reset();
    PageBagTabDecision OnTabChanged(int tab);
    string ResolveName(string? text, int tab);
}

internal interface IBagFocusPolicy
{
    void Arm(DateTime now);
    void Reset();
    bool ShouldEat(string? name, Func<bool> isOpen, Func<DateTime> now);
}

internal enum PageBuyState { Other, SoldOut, Limit, Materials }

internal interface IShopCellPolicy
{
    int CurrentItemId { get; }
    void Remember(int itemId, int goodsId, int row, int col);
    void Forget();
    bool SameCellAsLast(int itemId, int goodsId, int row, int col);
    string? BuyHint(PageBuyState status);
}

internal interface ISettingsRowPolicy
{
    PageSettingsRowKind ClassifyRow(string? name);
    PageSettingsValueDecision EvaluateValueChange(bool isUiInit, bool valueNull, bool sameValue,
        Func<string?> resolveName, Func<string, bool> looksLikeLocKey, Func<bool> settingPageOpen);
    bool ShouldSpeakSliderRelease(PageSettingsRowKind kind, string? value, string? lastValue);
}

/// <summary>只有启动装配点可以提供页面策略，重复初始化沿用原实例。</summary>
internal sealed class PageRules
{
    static PageRules? _current;
    internal static PageRules Current => _current ??
        throw new InvalidOperationException("页面规则尚未装配");
    internal static void Install(PageRules rules) => _current = rules;

    internal Func<int, GSUIPage?> FindPage { get; }
    internal IItemFocusPolicy Items { get; }
    internal IBagTabPolicy Tabs { get; }
    internal IBagFocusPolicy Focus { get; }
    internal IShopCellPolicy Shop { get; }
    internal ISettingsRowPolicy Settings { get; }

    internal PageRules(IItemFocusPolicy items, IBagTabPolicy tabs, IBagFocusPolicy focus,
        IShopCellPolicy shop, ISettingsRowPolicy settings, Func<int, GSUIPage?> findPage)
    {
        FindPage = findPage;
        Items = items;
        Tabs = tabs;
        Focus = focus;
        Shop = shop;
        Settings = settings;
    }
}
