using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DashClone.Core
{
    /// <summary>
    /// Bộ đọc/ghi JSON nhỏ, không phụ thuộc Unity. Đọc ra Dictionary&lt;string, object&gt;,
    /// List&lt;object&gt;, double, bool, string hoặc null. Cho phép chú thích "//" trong file viết tay.
    /// </summary>
    public static class MiniJson
    {
        /// <summary>Độ sâu lồng tối đa (chống file độc làm tràn stack, FDD 8).</summary>
        public const int MaxDepth = 64;
        /// <summary>Độ dài tối đa một chuỗi (ký tự).</summary>
        public const int MaxStringLength = 64 * 1024;

        public static object Parse(string json)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));
            var p = new Parser(json);
            p.SkipWhitespace();
            object value = p.ParseValue();
            p.SkipWhitespace();
            if (!p.AtEnd)
                throw p.Error("Thừa ký tự sau giá trị JSON");
            return value;
        }

        sealed class Parser
        {
            readonly string _s;
            int _i;
            int _line = 1;

            public Parser(string s) { _s = s; }

            public bool AtEnd => _i >= _s.Length;

            public FormatException Error(string msg) => new FormatException($"JSON dòng {_line}: {msg}");

            public void SkipWhitespace()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == '\n') { _line++; _i++; }
                    else if (c == ' ' || c == '\t' || c == '\r' || c == '﻿') _i++;
                    else if (c == '/' && _i + 1 < _s.Length && _s[_i + 1] == '/')
                    {
                        while (_i < _s.Length && _s[_i] != '\n') _i++;
                    }
                    else break;
                }
            }

            int _depth;

            public object ParseValue()
            {
                if (AtEnd) throw Error("Hết dữ liệu");
                char c = _s[_i];
                switch (c)
                {
                    case '{':
                    case '[':
                        if (++_depth > MaxDepth) throw Error($"Lồng quá sâu (tối đa {MaxDepth})");
                        object nested = c == '{' ? (object)ParseObject() : ParseArray();
                        _depth--;
                        return nested;
                    case '"': return ParseString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                        throw Error($"Ký tự không hợp lệ '{c}'");
                }
            }

            void Expect(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0)
                    throw Error($"Cần '{word}'");
                _i += word.Length;
            }

            Dictionary<string, object> ParseObject()
            {
                var d = new Dictionary<string, object>();
                _i++;
                SkipWhitespace();
                if (!AtEnd && _s[_i] == '}') { _i++; return d; }
                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != '"') throw Error("Cần tên khóa");
                    string key = ParseString();
                    SkipWhitespace();
                    if (AtEnd || _s[_i] != ':') throw Error("Cần ':'");
                    _i++;
                    SkipWhitespace();
                    d[key] = ParseValue();
                    SkipWhitespace();
                    if (AtEnd) throw Error("Thiếu '}'");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == '}') { _i++; return d; }
                    throw Error("Cần ',' hoặc '}'");
                }
            }

            List<object> ParseArray()
            {
                var list = new List<object>();
                _i++;
                SkipWhitespace();
                if (!AtEnd && _s[_i] == ']') { _i++; return list; }
                while (true)
                {
                    SkipWhitespace();
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (AtEnd) throw Error("Thiếu ']'");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == ']') { _i++; return list; }
                    throw Error("Cần ',' hoặc ']'");
                }
            }

            string ParseString()
            {
                var sb = new StringBuilder();
                _i++;
                while (true)
                {
                    if (AtEnd) throw Error("Chuỗi chưa đóng");
                    if (sb.Length > MaxStringLength) throw Error($"Chuỗi dài quá {MaxStringLength} ký tự");
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (AtEnd) throw Error("Escape lỗi");
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_i + 4 > _s.Length) throw Error("Escape \\u lỗi");
                            sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _i += 4;
                            break;
                        default: throw Error($"Escape không hỗ trợ '\\{e}'");
                    }
                }
            }

            double ParseNumber()
            {
                int start = _i;
                while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
                string num = _s.Substring(start, _i - start);
                if (num.Length > 64 || !double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    throw Error($"Số không hợp lệ '{(num.Length > 64 ? num.Substring(0, 64) + "…" : num)}'");
                if (double.IsNaN(v) || double.IsInfinity(v))
                    throw Error($"Số vượt giới hạn '{num}'");
                return v;
            }
        }

        // ---------- Ghi ----------

        public static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static void WriteNumber(StringBuilder sb, double v)
            => sb.Append(v.ToString("0.####", CultureInfo.InvariantCulture));

        public static void WriteValue(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s: WriteString(sb, s); break;
                case double d: WriteNumber(sb, d); break;
                case float f: WriteNumber(sb, f); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case IDictionary<string, object> dict:
                {
                    sb.Append('{');
                    bool first = true;
                    var keys = new List<string>(dict.Keys);
                    keys.Sort(StringComparer.Ordinal);
                    foreach (var k in keys)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        WriteString(sb, k);
                        sb.Append(": ");
                        WriteValue(sb, dict[k]);
                    }
                    sb.Append('}');
                    break;
                }
                case System.Collections.IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (var item in list)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        WriteValue(sb, item);
                    }
                    sb.Append(']');
                    break;
                }
                default:
                    throw new ArgumentException($"Không ghi được kiểu {v.GetType()}");
            }
        }
    }
}
