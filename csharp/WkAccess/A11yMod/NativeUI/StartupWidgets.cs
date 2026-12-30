using System.Reflection;
namespace WkAccess.A11yMod.NativeUI;

internal static class StartupWidgets
{
    private static readonly Dictionary<(Type, string), FieldInfo?> Fields = new();

    internal static object? Field(object? owner, string name)
    {
        if (owner == null) return null;
        var key = (owner.GetType(), name);
        if (!Fields.TryGetValue(key, out var info))
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic |
                BindingFlags.Public | BindingFlags.DeclaredOnly;
            // Some concrete pages inherit private fields from a generic native view.
            for (var type = key.Item1; type != null && info == null; type = type.BaseType)
                info = type.GetField(name, flags);
            Fields[key] = info;
        }
        return info?.GetValue(owner);
    }

    internal static bool Visible(object? o) => o is UWidget w && !w.IsDestroyed && w.IsVisible() &&
        w.GetRenderOpacity() > 0 && UGSE_UMGFuncLib.IsWidgetVisiableWithParent(w);

    internal static string Text(object? owner, string name) => Text(Field(owner, name));

    internal static string Text(object? widget)
    {
        if (!Visible(widget)) return "";
        return widget switch
        {
            UTextBlock t => FocusReader.Plain(t.GetText()),
            URichTextBlock t => FocusReader.Plain(t.GetText()),
            _ => ""
        };
    }

    internal static GSUIPage? Page(EnPageID id)
    {
        if (GSG.Context == null || GSG.Context.IsDestroyed) return null;
        var page = GSG.UIMgr?.FindUIPage(GSG.Context, (int)id);
        return page != null && page.IsShowing.Value && page.IsActiveShowing() &&
            Visible(page.GetRootBUIWidget()) ? page : null;
    }
    private static readonly Dictionary<(Type, string), PropertyInfo?> Properties = new();

    internal static object? Value(object? instance, string field)
    {
        if (instance == null) return null;
        var key = (instance.GetType(), field);
        if (!Properties.TryGetValue(key, out var property))
            Properties[key] = property = key.Item1.GetProperty(field);
        return property?.GetValue(instance);
    }

    internal static string Word(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string value = FocusReader.Plain(OwnedGameText.Localize(raw!));
        if (value.Length == 0 && raw!.Any(c => c >= '\u3400' && c <= '\u9fff')) value = FocusReader.Plain(raw);
        return value.Contains("测试") || value.Contains("占位") || value.Contains("空交互物") ? "" : value;
    }

}
