using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AdaTrace.Search;

/// <summary>A node's vector and the hash of the text it was made from.</summary>
public sealed record Embedding(string Id, string Label, string TextHash, float[] Vector);

/// <summary>A set of vectors made by one model.</summary>
public sealed record EmbeddingSet(string Model, int Dimensions, IReadOnlyList<Embedding> Items);

/// <summary>
/// Reads and writes embeddings.json (docs/schema/embeddings-v1.md): one node per line, sorted by id, each vector as
/// base64 of little-endian float32. UTF-8 without BOM, LF.
/// </summary>
public static class EmbeddingStore
{
    public const int SchemaVersion = 1;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string TextHash(string model, string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(model + "\n" + text)));

    public static EmbeddingSet Read(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = json.RootElement;
        var version = root.GetProperty("schemaVersion").GetInt32();
        if (version != SchemaVersion) throw new InvalidDataException($"{path}: schemaVersion {version}, expected {SchemaVersion}");
        var dims = root.GetProperty("dimensions").GetInt32();
        var items = root.GetProperty("items").EnumerateArray().Select(e =>
        {
            var vector = Decode(e.GetProperty("vector").GetString()!);
            if (vector.Length != dims) throw new InvalidDataException($"{path}: {e.GetProperty("id")} has {vector.Length} dimensions, expected {dims}");
            return new Embedding(e.GetProperty("id").GetString()!, e.GetProperty("label").GetString()!, e.GetProperty("textHash").GetString()!, vector);
        }).ToList();
        return new EmbeddingSet(root.GetProperty("model").GetString()!, dims, items);
    }

    public static byte[] Write(EmbeddingSet set)
    {
        var o = new StringBuilder();
        o.Append("{\n  \"schemaVersion\": 1,\n");
        o.Append("  \"model\": ").Append(JsonSerializer.Serialize(set.Model)).Append(",\n");
        o.Append("  \"dimensions\": ").Append(set.Dimensions).Append(",\n");
        o.Append("  \"items\": [");
        var items = set.Items.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        for (var i = 0; i < items.Count; i++)
        {
            var e = items[i];
            o.Append(i == 0 ? "\n" : ",\n").Append("    { \"id\": ").Append(JsonSerializer.Serialize(e.Id))
                .Append(", \"label\": ").Append(JsonSerializer.Serialize(e.Label))
                .Append(", \"textHash\": \"").Append(e.TextHash)
                .Append("\", \"vector\": \"").Append(Encode(e.Vector)).Append("\" }");
        }
        o.Append(items.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
        return Utf8.GetBytes(o.ToString());
    }

    private static string Encode(float[] vector)
    {
        var bytes = new byte[vector.Length * 4];
        for (var i = 0; i < vector.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), vector[i]);
        return Convert.ToBase64String(bytes);
    }

    private static float[] Decode(string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        var vector = new float[bytes.Length / 4];
        for (var i = 0; i < vector.Length; i++) vector[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * 4));
        return vector;
    }
}
