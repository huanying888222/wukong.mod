using System;
using System.Collections.Generic;

namespace WkAccess.BM.Navigation;

public static partial class AreasData
{
    /// <summary>递归下降 JSON 解析器（对象→Dictionary, 数组→List, 字符串/数字/布尔）。StoryData 复用。</summary>
    internal class JsonParser
    {
        readonly string _s;
        int _i;

        public JsonParser(string s) { _s = s; }

        // Flat, string-only resource. Reject duplicate identifiers and trailing bytes.
        public Dictionary<string, string> ParseLabels()
        {
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            SkipWs();
            Expect('{');
            while (true)
            {
                SkipWs();
                var key = ParseString();
                SkipWs();
                Expect(':');
                SkipWs();
                labels.Add(key, ParseString());
                SkipWs();
                if (Peek() == '}') { _i++; break; }
                Expect(',');
            }
            SkipWs();
            if (_i != _s.Length) throw new FormatException("中文资源末尾存在多余内容");
            return labels;
        }

        public List<object> ParseArray()
        {
            SkipWs();
            Expect('[');
            var list = new List<object>();
            SkipWs();
            if (Peek() == ']') { _i++; return list; }
            while (true)
            {
                list.Add(ParseValue());
                SkipWs();
                char c = Next();
                if (c == ']') break;
                if (c != ',') throw new Exception($"JSON 数组预期逗号, 位置 {_i}");
            }
            return list;
        }

        object ParseValue()
        {
            SkipWs();
            char c = Peek();
            if (c == '{') return ParseObject();
            if (c == '[') return ParseArray();
            if (c == '"') return ParseString();
            if (c == 't' || c == 'f') return ParseBool();
            return ParseNumber();
        }

        bool ParseBool()
        {
            if (_s.IndexOf("true", _i, StringComparison.Ordinal) == _i) { _i += 4; return true; }
            if (_s.IndexOf("false", _i, StringComparison.Ordinal) == _i) { _i += 5; return false; }
            throw new Exception($"JSON 预期布尔值, 位置 {_i}");
        }

        Dictionary<string, object> ParseObject()
        {
            Expect('{');
            var obj = new Dictionary<string, object>();
            SkipWs();
            if (Peek() == '}') { _i++; return obj; }
            while (true)
            {
                SkipWs();
                var key = ParseString();
                SkipWs();
                Expect(':');
                obj[key] = ParseValue();
                SkipWs();
                char c = Next();
                if (c == '}') break;
                if (c != ',') throw new Exception($"JSON 对象预期逗号, 位置 {_i}");
            }
            return obj;
        }

        string ParseString()
        {
            Expect('"');
            var sb = new System.Text.StringBuilder();
            while (true)
            {
                char c = Next();
                if (c == '"') break;
                if (c == '\\')
                {
                    char e = Next();
                    sb.Append(e switch
                    {
                        'b' => '\b',
                        'f' => '\f',
                        'n' => '\n',
                        't' => '\t',
                        'r' => '\r',
                        'u' => ParseUnicode(),
                        _ => e,
                    });
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        char ParseUnicode()
        {
            int code = Convert.ToInt32(_s.Substring(_i, 4), 16);
            _i += 4;
            return (char)code;
        }

        object ParseNumber()
        {
            int start = _i;
            while (_i < _s.Length && "-+.0123456789eE".IndexOf(_s[_i]) >= 0) _i++;
            var t = _s.Substring(start, _i - start);
            if (t.Contains(".") || t.Contains("e") || t.Contains("E")) return double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
            return long.Parse(t);
        }

        void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        char Peek() { if (_i >= _s.Length) throw new Exception("JSON 意外结束"); return _s[_i]; }
        char Next() { char c = Peek(); _i++; return c; }
        void Expect(char c) { if (Next() != c) throw new Exception($"JSON 预期 '{c}', 位置 {_i}"); }
    }
}
