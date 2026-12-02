using System.Globalization;
using System.Text;

namespace AdaAstgen;

/// <summary>
/// Minimal UTF-8 JSON text writer used for all ada-astgen output. It's hand-rolled so the bytes are
/// fully under our control: the layout is fixed (LF, no BOM) and the escaping doesn't depend on the .NET
/// version's encoder. Only '"', '\', control characters and lone surrogates are escaped; every other
/// character, including non-ASCII, is written as raw UTF-8. Callers produce the structure.
/// </summary>
internal sealed class JsonOutput(Stream stream)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly StringBuilder _pending = new();

    /// <summary>Appends JSON punctuation, whitespace or a property name prefix verbatim.</summary>
    public JsonOutput Raw(string json)
    {
        _pending.Append(json);
        return this;
    }

    public JsonOutput Indent(int spaces)
    {
        _pending.Append(' ', spaces);
        return this;
    }

    public JsonOutput Number(long value)
    {
        _pending.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOutput String(string? value)
    {
        if (value is null)
        {
            _pending.Append("null");
            return this;
        }

        _pending.Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '"': _pending.Append("\\\""); break;
                case '\\': _pending.Append("\\\\"); break;
                case '\n': _pending.Append("\\n"); break;
                case '\r': _pending.Append("\\r"); break;
                case '\t': _pending.Append("\\t"); break;
                case '\b': _pending.Append("\\b"); break;
                case '\f': _pending.Append("\\f"); break;
                case < ' ':
                    AppendUnicodeEscape(c);
                    break;
                case var high when char.IsHighSurrogate(high) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]):
                    _pending.Append(high).Append(value[++i]);
                    break;
                case var lone when char.IsSurrogate(lone):
                    AppendUnicodeEscape(lone); // keeps the JSON text valid UTF-8
                    break;
                default:
                    _pending.Append(c);
                    break;
            }
        }
        _pending.Append('"');
        return this;
    }

    /// <summary>Encodes buffered text to the stream. Called per node so the buffer stays small.</summary>
    public void Flush()
    {
        if (_pending.Length == 0) return;
        // Encode the whole buffer at once: StringBuilder chunks may split a surrogate pair.
        stream.Write(Utf8.GetBytes(_pending.ToString()));
        _pending.Clear();
    }

    private void AppendUnicodeEscape(char c) =>
        _pending.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
}
