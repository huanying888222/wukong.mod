namespace WkAccess.A11yMod;

/// <summary>
/// 绑定核心的最小存储口。正式实现读写 WkConfig；专项可用内存替身只替换文件位置/IO，
/// 核心的状态机、冲突判定、编码解码仍全部走正式生产代码。
/// </summary>
internal interface IBindingStore
{
    bool Has(string key);
    bool TryGetString(string key, out string value);
    bool TryGetBool(string key, out bool value);
    bool Commit(IReadOnlyDictionary<string, object?> changes);
}

/// <summary>One transaction for all modifiers, primary keys and affected profiles.</summary>
internal sealed class WkConfigBindingStore : IBindingStore
{
    public bool Has(string key) => WkConfig.Has(key);
    public bool TryGetString(string key, out string value) => WkConfig.TryGetString(key, out value);
    public bool TryGetBool(string key, out bool value) => WkConfig.TryGetBool(key, out value);
    public bool Commit(IReadOnlyDictionary<string, object?> changes) => WkConfig.Commit(changes);
}
