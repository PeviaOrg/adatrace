using System.Security.Cryptography;
using System.Text;

namespace AdaAstgen;

/// <summary>
/// A decoded Ada source file that can map parser positions (1-based line, 1-based UTF-16 column) back to
/// offsets in the raw file bytes. Decoding rules (docs/schema/ast-v1.md): UTF-8, skipping a BOM if present;
/// if the bytes are not valid UTF-8, ISO-8859-1 (Ada 95's character set), one character per byte.
/// </summary>
public sealed class SourceText
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    private readonly int[] _lineStarts;   // char index of the first character of each line
    private readonly int[] _byteOfChar;   // raw-file byte offset of each char index, plus one entry for the end

    private SourceText(string text, string encodingName, int[] byteOfChar, string sha256)
    {
        Text = text;
        EncodingName = encodingName;
        _byteOfChar = byteOfChar;
        Sha256 = sha256;
        _lineStarts = FindLineStarts(text);
    }

    public string Text { get; }

    /// <summary>"utf-8", "utf-8-bom" or "latin-1", as written to the AST file.</summary>
    public string EncodingName { get; }

    /// <summary>Lower-case hex SHA-256 of the raw file bytes.</summary>
    public string Sha256 { get; }

    /// <summary>LF characters, plus one if the text doesn't end in LF; 0 for an empty file.</summary>
    public int LineCount => Text.Length == 0 ? 0 : _lineStarts.Length - (Text[^1] == '\n' ? 1 : 0);

    public static SourceText Decode(byte[] raw)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(raw));
        var bomLength = raw.AsSpan().StartsWith(Utf8Bom) ? Utf8Bom.Length : 0;

        string text;
        try
        {
            text = StrictUtf8.GetString(raw, bomLength, raw.Length - bomLength);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(raw);
            return new SourceText(text, "latin-1", OneBytePerChar(text.Length), sha256);
        }

        return new SourceText(text, bomLength > 0 ? "utf-8-bom" : "utf-8", Utf8ByteOffsets(text, bomLength), sha256);
    }

    /// <summary>Char index in <see cref="Text"/> of a 1-based line and 1-based UTF-16 column.</summary>
    public int CharIndex(int line, int column)
    {
        var index = _lineStarts[line - 1] + column - 1;
        if (index < 0 || index > Text.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(column), $"{line}:{column} is outside the source text.");
        }
        return index;
    }

    /// <summary>Offset in the raw file bytes of a char index (0 .. Text.Length inclusive).</summary>
    public int ByteOffset(int charIndex) => _byteOfChar[charIndex];

    private static int[] FindLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') starts.Add(i + 1);
        }
        return [.. starts];
    }

    private static int[] OneBytePerChar(int length)
    {
        var offsets = new int[length + 1];
        for (var i = 0; i <= length; i++) offsets[i] = i;
        return offsets;
    }

    /// <summary>
    /// Byte offset of each UTF-16 char when the text is encoded as UTF-8 after a preamble of
    /// <paramref name="start"/> bytes. A surrogate pair is one 4-byte UTF-8 sequence. The parser never puts a
    /// node boundary between its two halves, so the low half simply maps to the end of the sequence.
    /// </summary>
    private static int[] Utf8ByteOffsets(string text, int start)
    {
        var offsets = new int[text.Length + 1];
        var offset = start;
        for (var i = 0; i < text.Length; i++)
        {
            offsets[i] = offset;
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                offset += 4;
                offsets[++i] = offset;
                continue;
            }
            offset += c switch
            {
                < (char)0x80 => 1,
                < (char)0x800 => 2,
                _ => 3, // the rest of the BMP; a lone surrogate can't come out of a strict UTF-8 decode
            };
        }
        offsets[text.Length] = offset;
        return offsets;
    }
}
