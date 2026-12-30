using System.Text;
using System.Text.RegularExpressions;
using WkAccess.A11y;
using Invariant = System.Globalization.CultureInfo;

namespace WkAccess.A11yMod;

/// <summary>Settings and bindings share one transaction and one flat WkConfig.json.</summary>
public static class WkConfig
{
    public static string FilePath => Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory ?? ".", Common.ModDir, ModName, "WkConfig.json");

    // Intern the gate across hot reloads; a late old callback cannot replace a newer snapshot.
    static readonly object Gate = string.Intern("WkAccess.WkConfig.json");
    static readonly UTF8Encoding Utf8 = new(false, true);
    static Dictionary<string, object> _values = new();
    static Dictionary<string, object> _backup = new();
    static string? _loaded;
    static bool _damaged, _unreadable;

    public static void Load()
    {
        lock (Gate)
        {
            _values = new();
            _backup = new();
            _loaded = null;
            _damaged = _unreadable = false;
            string path = FilePath;
            if (!File.Exists(path)) return; // Deleting the file intentionally resets preferences.
            try
            {
                if (File.Exists(path + ".bak"))
                {
                    var backup = Decode(File.ReadAllText(path + ".bak", Utf8), out bool clean, out _);
                    if (clean) _backup = backup;
                }
            }
            catch (Exception ex) { A11yLog.Warning($"[WkConfig] 备份不可读: {ex.Message}"); }
            try
            {
                _loaded = File.ReadAllText(path, Utf8);
                _values = Decode(_loaded, out bool clean, out bool truncated);
                _damaged = !clean;
                foreach (var pair in _backup)
                {
                    // A normal missing field is new or explicitly removed. Only recover
                    // missing fields if the document itself ended prematurely.
                    if (truncated && !_values.ContainsKey(pair.Key) ||
                        _values.TryGetValue(pair.Key, out var value) && value is DBNull)
                        _values[pair.Key] = pair.Value;
                }
                foreach (var key in _values.Where(x => x.Value is DBNull).Select(x => x.Key).ToArray())
                    _values.Remove(key);
                if (_damaged) A11yLog.Warning("[WkConfig] 配置部分损坏，保留有效项并按项恢复");
            }
            catch (Exception ex)
            {
                _unreadable = true;
                _values = new(_backup);
                A11yLog.Warning($"[WkConfig] 配置不可读，保留原文件: {ex.Message}");
            }
        }
    }

    public static bool Has(string key) { lock (Gate) return _values.ContainsKey(key); }

    static object? Read(string key, Func<object, bool> valid)
    {
        lock (Gate)
        {
            if (!_values.TryGetValue(key, out var value)) return null;
            if (valid(value)) return value;
            _damaged = true;
            if (!_backup.TryGetValue(key, out value) || !valid(value)) return null;
            return _values[key] = value;
        }
    }

    public static bool TryGetBool(string key, out bool value)
    {
        var item = Read(key, v => v is bool);
        value = item is true;
        return item != null;
    }

    public static int TryGetInt(string key, int def, int min = int.MinValue, int max = int.MaxValue)
    {
        var item = Read(key, v => v is int n && n >= min && n <= max ||
            v is double d && d >= min && d <= max && d == Math.Truncate(d));
        return item is int i ? i : item is double number ? (int)number : def;
    }

    public static bool TryGetString(string key, out string value)
    {
        var item = Read(key, v => v is string);
        value = item as string ?? "";
        return item != null;
    }

    public static void SetBool(string key, bool value) => Set(key, value);
    public static void SetInt(string key, int value) => Set(key, value);
    public static void SetString(string key, string value) => Set(key, value);
    static bool Set(string key, object? value) => Commit(new Dictionary<string, object?> { [key] = value });
    public static bool Remove(string key) { lock (Gate) return Has(key) && Set(key, null); }
    public static void Save() => Commit(new Dictionary<string, object?>());

    internal static bool Commit(IReadOnlyDictionary<string, object?> changes)
    {
        lock (Gate)
        {
            if (_unreadable) return false;
            string? temp = null;
            try
            {
                var next = new Dictionary<string, object>(_values);
                foreach (var pair in changes)
                    if (pair.Value == null) next.Remove(pair.Key);
                    else next[pair.Key] = pair.Value;
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string encoded = "{\n" + string.Join(",\n", next.Select(kv =>
                    "  " + Quote(kv.Key) + ": " + Encode(kv.Value))) + "\n}\n";
                temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                byte[] bytes = Utf8.GetBytes(encoded);
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                string readback = File.ReadAllText(temp, Utf8);
                var checkedValues = Decode(readback, out bool clean, out _);
                if (readback != encoded || !clean || checkedValues.Count != next.Count ||
                    next.Any(kv => !checkedValues.TryGetValue(kv.Key, out var v) || Encode(v) != Encode(kv.Value)))
                    throw new InvalidDataException("配置读回校验失败");
                string? old = File.Exists(path) ? File.ReadAllText(path, Utf8) : null;
                if (old != _loaded) throw new IOException("配置已被其他实例修改");
                if (old == null)
                {
                    File.Move(temp, path);
                    // Seed a verified backup on the first save as well.
                    try { File.Copy(path, path + ".bak", true); }
                    catch (Exception ex) { A11yLog.Warning($"[WkConfig] 首次备份失败: {ex.Message}"); }
                }
                else File.Replace(temp, path, path + (_damaged ? ".damaged" : ".bak"));
                temp = null;
                if (old != null && !_damaged) _backup = _values;
                _values = checkedValues;
                _loaded = encoded;
                _damaged = false;
                return true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[WkConfig] 配置未提交，保留原值: {ex.Message}");
                return false;
            }
            finally
            {
                if (temp != null) try { File.Delete(temp); } catch { }
            }
        }
    }

    static string Quote(string value) => "\"" + Regex.Replace(value, @"[\x00-\x1f""\\]",
        m => "\\u" + ((int)m.Value[0]).ToString("x4", Invariant.InvariantCulture)) + "\"";
    static string Encode(object value) => value switch
    {
        bool b => b ? "true" : "false",
        int n => n.ToString(Invariant.InvariantCulture),
        double d => d.ToString("R", Invariant.InvariantCulture),
        string s => Quote(s),
        _ => throw new InvalidDataException("不支持的设置值")
    };

    static readonly Regex Number = new(@"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[Ee][+-]?[0-9]+)?\z");
    static readonly Regex Quoted = new(@"\A""(?:[^\x00-\x1f""\\]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""\z");
    static object Scalar(string token)
    {
        if (token == "true") return true;
        if (token == "false") return false;
        if (Quoted.IsMatch(token)) return Regex.Unescape(token.Substring(1, token.Length - 2).Replace("\\/", "/"));
        if (Number.IsMatch(token))
        {
            if (int.TryParse(token, System.Globalization.NumberStyles.Integer, Invariant.InvariantCulture, out int i)) return i;
            if (double.TryParse(token, System.Globalization.NumberStyles.Float, Invariant.InvariantCulture, out double d)
                && !double.IsInfinity(d)) return d;
        }
        return DBNull.Value;
    }

    // Scan top-level delimiters only. A damaged value cannot turn nested keys,
    // commas or quotes in a custom binding into a second game setting.
    static Dictionary<string, object> Decode(string json, out bool clean, out bool truncated)
    {
        var result = new Dictionary<string, object>();
        json = json.Trim();
        clean = false;
        truncated = true;
        if (json.Length == 0 || json[0] != '{') return result;
        bool damaged = false, quoted = false;
        int from = 1, colon = -1, depth = 0;
        for (int i = 1; i < json.Length; ++i)
        {
            char c = json[i];
            if (quoted)
            {
                if (c == '\\') i++;
                else if (c == '"') quoted = false;
                continue;
            }
            if (c == '"') { quoted = true; continue; }
            if (c is '[' or '{') { depth++; continue; }
            if (depth > 0)
            {
                if (c is ']' or '}') depth--;
                continue;
            }
            if (c == ':' && colon < 0) { colon = i; continue; }
            if (c != ',' && c != '}') continue;
            if (colon > from && Scalar(json.Substring(from, colon - from).Trim()) is string key && key.Length > 0)
            {
                var value = Scalar(json.Substring(colon + 1, i - colon - 1).Trim());
                if (result.ContainsKey(key)) value = DBNull.Value;
                if (value is DBNull) damaged = true;
                result[key] = value;
            }
            else if (from != 1 || c != '}' || json.Substring(from, i - from).Trim().Length > 0) damaged = true;
            if (c == '}')
            {
                truncated = false;
                clean = !damaged && i == json.Length - 1;
                break;
            }
            from = i + 1;
            colon = -1;
        }
        return result;
    }
}
