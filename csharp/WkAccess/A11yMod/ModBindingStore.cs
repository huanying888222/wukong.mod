using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using WkAccess.A11y;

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

/// <summary>
/// 仍写同一个 WkConfig.json、同一批 key.kb.* / pad.kb.* 键。读取走 WkConfig；写入是
/// 一次文件事务：先在 WkConfig 当前全量值的内存快照上应用所有键，再写同目录临时文件并
/// 原子替换，成功后才重新 WkConfig.Load。任何一步失败都不更新核心内存、不报成功。
/// 保留不认识的其它设置项，不写 key.* 以外别的设备前缀。
/// </summary>
internal sealed class WkConfigBindingStore : IBindingStore
{
    static readonly object Gate = new();
    static readonly FieldInfo ValuesField = typeof(WkConfig).GetField("_values",
        BindingFlags.Static | BindingFlags.NonPublic) ?? throw new InvalidOperationException("WkConfig._values 不存在");

    public bool Has(string key) => WkConfig.Has(key);
    public bool TryGetString(string key, out string value) => WkConfig.TryGetString(key, out value);
    public bool TryGetBool(string key, out bool value) => WkConfig.TryGetBool(key, out value);

    public bool Commit(IReadOnlyDictionary<string, object?> changes)
    {
        lock (Gate)
        {
            string? temp = null;
            try
            {
                if (!(ValuesField.GetValue(null) is IDictionary current))
                    throw new InvalidOperationException("WkConfig 值表不可读");
                var snapshot = new List<KeyValuePair<string, object>>();
                foreach (DictionaryEntry pair in current)
                    snapshot.Add(new KeyValuePair<string, object>((string)pair.Key, pair.Value));
                foreach (var change in changes)
                {
                    int at = snapshot.FindIndex(x => string.Equals(x.Key, change.Key, StringComparison.Ordinal));
                    if (change.Value == null)
                    {
                        if (at >= 0) snapshot.RemoveAt(at);
                    }
                    else if (at >= 0) snapshot[at] = new KeyValuePair<string, object>(change.Key, change.Value);
                    else snapshot.Add(new KeyValuePair<string, object>(change.Key, change.Value));
                }

                string path = WkConfig.FilePath;
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                temp = path + ".binding-" + Guid.NewGuid().ToString("N") + ".tmp";
                var text = new StringBuilder();
                text.Append("{\n");
                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (i > 0) text.Append(",\n");
                    text.Append("  \"").Append(Escape(snapshot[i].Key)).Append("\": ").Append(Encode(snapshot[i].Value));
                }
                text.Append("\n}\n");
                File.WriteAllText(temp, text.ToString(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                temp = null;
                // 让 WkConfig 自己的缓存与已提交文件同步；它自己的 Save 仍用于别的设置。
                WkConfig.Load();
                return true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[绑定核心] 配置提交失败，保留原绑定: {ex.GetType().Name}");
                return false;
            }
            finally
            {
                if (temp != null)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
        }
    }

    static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    static string Encode(object value)
    {
        if (value is bool b) return b ? "true" : "false";
        if (value is double d) return d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        if (value is int i) return i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (value is float f) return ((double)f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return "\"" + Escape(value.ToString() ?? "") + "\"";
    }
}
