using System.Security.Cryptography;

namespace AdaTrace.Search;

/// <summary>The committed embedding model (models/bge-small-en-v1.5/README.md), checked by hash before use.</summary>
public static class EmbeddingModels
{
    public const string BgeSmallName = "bge-small-en-v1.5-int8";
    private const string OnnxSha256 = "bf64d05457cb391fa88d045faf5927a15ea36d96228ddf23ea970087afdc1197";
    private const string VocabSha256 = "07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3";

    /// <summary>bge-small-en-v1.5 from the build output; throws if a file is missing or not the pinned bytes.</summary>
    public static EmbeddingModel BgeSmall()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "models", "bge-small-en-v1.5");
        var onnx = Verified(Path.Combine(dir, "model_int8.onnx"), OnnxSha256);
        var vocab = Verified(Path.Combine(dir, "vocab.txt"), VocabSha256);
        return new EmbeddingModel(BgeSmallName, onnx, vocab, Pooling.Cls, "Represent this sentence for searching relevant passages: ");
    }

    private static string Verified(string path, string sha256)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"embedding model file not found: {path}", path);
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        if (actual != sha256) throw new InvalidDataException($"{path}: sha256 {actual}, expected {sha256}");
        return path;
    }
}
