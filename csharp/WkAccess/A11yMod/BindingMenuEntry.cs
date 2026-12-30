using UnrealEngine.SlateCore;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>沿用 AD659 WkKeyMenu.EntryView。键鼠入口决定按钮样式，当前页面的最后一行决定摆放位置。</summary>
internal abstract class BindingMenuEntry : GSUIView
{
    readonly GSUIView _parent;
    readonly UTextBlock _text;
    internal readonly BUI_Button Button;
    internal readonly BUI_Button? Inner;
    internal readonly string Label;
    internal bool Attached { get; private set; }
    internal bool HasButton => Attached && !Button.IsDestroyed && Button.Address != IntPtr.Zero;
    internal bool Visible => HasButton && Button.IsVisible();

    protected BindingMenuEntry(GSUIView parent, string name, string label, UUserWidget template,
        BUI_Button original, UUserWidget placement, int offset, int? padFirstRow = null)
    {
        _parent = parent;
        Label = label;
        var widget = UGSE_UMGFuncLib.CreateUserWidgetWithClass(template, new TSubclassOf<UObject>(template.GetClass()))
            ?? throw new InvalidOperationException("改键按钮创建失败");
        var oldInner = GSUIUtil.FindChildWidget(template, "BI_Btn") as UUserWidget;
        if (widget.Address == template.Address || widget.Address == original.Address
            || widget.Address == oldInner?.Address || widget.Address == placement.Address)
            throw new InvalidOperationException("拒绝移动原生按钮");
        try
        {
            Button = widget as BUI_Button ?? throw new InvalidOperationException("入口不是按钮");
            Inner = GSUIUtil.FindChildWidget(widget, "BI_Btn") as BUI_Button;
            _text = GSUIUtil.FindChildWidget(Inner ?? widget, "TxtName") as UTextBlock
                ?? throw new InvalidOperationException("入口标签缺失");
            var oldText = GSUIUtil.FindChildWidget(oldInner ?? template, "TxtName");
            if ((Inner != null && (Inner.Address == original.Address || Inner.Address == oldInner?.Address
                || Inner.Address == Button.Address || Inner.Address == template.Address))
                || _text.Address == oldText?.Address || _text.Address == Button.Address || _text.Address == Inner?.Address)
                throw new InvalidOperationException("拒绝改写原生控件");
            Init(new FName(name), parent, widget);
            var panel = placement.GetParent() ?? throw new InvalidOperationException("原生入口容器缺失");
            panel.AddChild(widget);
            Position(placement, offset, padFirstRow);
            widget.SetVisibility(ESlateVisibility.SelfHitTestInvisible);
            if (Inner != null) Button.InitBindSetBtnState(Inner);
            BindButton(Button);
            if (Inner != null) BindButton(Inner);
            Caption(Label);
            Attached = true;
        }
        catch
        {
            try { widget.RemoveFromParent(); } catch { }
            ForgetView();
            throw;
        }
    }

    internal void Position(UUserWidget placement, int offset, int? padFirstRow)
    {
        GSUIPanelSlotHelper.WidgetSlotCopy(placement, Button);
        // 原生控制器四行之后只有约两行可见。三项等比缩放，首尾靠边，中项跨两行居中。
        // 只变换新按钮，焦点和鼠标命中区域跟着按钮走，不缩放游戏原有的设置。
        const float scale = 0.64f;
        float steps = offset;
        if (padFirstRow.HasValue)
        {
            Button.SetRenderScale(new FVector2D(scale, scale));
            if (Button.Slot is UGridSlot grid)
            {
                grid.SetRow(padFirstRow.Value + (offset == 3 ? 1 : 0));
                grid.SetColumn(0);
                grid.SetRowSpan(offset == 2 ? 2 : 1);
                grid.SetVerticalAlignment(offset == 2 ? EVerticalAlignment.VAlign_Center : EVerticalAlignment.VAlign_Fill);
                Button.SetRenderTransformPivot(new FVector2D(0.5f, (offset - 1) * 0.5f));
                return;
            }
            Button.SetRenderTransformPivot(new FVector2D(0.5f, 0));
            steps = 1 + (offset - 1) * (2f / 3f);
        }
        if (Button.Slot is UCanvasPanelSlot slot && placement.Slot is UCanvasPanelSlot source)
        {
            var pos = source.GetPosition();
            slot.SetPosition(new FVector2D(pos.X, pos.Y + (Math.Max(64, source.GetSize().Y) + 8) * steps));
        }
        else Button.SetRenderTranslation(new FVector2D(0, 80 * steps));
    }

    void BindButton(BUI_Button button)
    {
        button.OnGSButtonActived += Activate;
        button.InitCustomWidgetNavigationDelegate();
        button.SetCustomWidgetNavigation(EUINavigation.Up);
        button.SetCustomWidgetNavigation(EUINavigation.Down);
    }

    void Activate(int _) { if (Visible) Open(); }
    protected abstract void Open();
    internal void Caption(string text) => OwnedGameText.SetCaption(_text, text);
    string _current = "";
    internal void ShowRow(string row)
    {
        if (!HasButton || _text.IsDestroyed || _text.Address == IntPtr.Zero || row == _current || BindingInput.Loading) return;
        try
        {
            Caption(row.Length == 0 ? Label : Label + "：" + row);
            _current = row;
        }
        catch (Exception ex) { A11yLog.Warning($"[改键表] 更新显示失败：{ex.Message}"); }
    }

    internal bool Owns(UUserWidget widget) => widget.Address == Button.Address || widget.Address == Inner?.Address;

    void ForgetView()
    {
        try { (AccessTools.Field(_parent.GetType(), "ChildViewList")?.GetValue(_parent) as System.Collections.IList)?.Remove(this); }
        catch { }
    }

    internal void Detach()
    {
        bool remove = HasButton && !BindingInput.Loading;
        Attached = false;
        if (remove)
        {
            try { Button.OnGSButtonActived -= Activate; } catch { }
            try { if (Inner is { IsDestroyed: false } && Inner.Address != IntPtr.Zero) Inner.OnGSButtonActived -= Activate; } catch { }
            try { Button.RemoveFromParent(); } catch { }
        }
        ForgetView();
    }
}
