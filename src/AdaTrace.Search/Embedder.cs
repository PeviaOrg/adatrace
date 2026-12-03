using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace AdaTrace.Search;

/// <summary>How a model turns token vectors into one sentence vector.</summary>
public enum Pooling
{
    /// <summary>The [CLS] token's vector (BGE models).</summary>
    Cls,

    /// <summary>The mean over real tokens (sentence-transformers MiniLM models).</summary>
    Mean,
}

/// <summary>A local sentence-embedding model: files on disk and how to use them.</summary>
/// <param name="QueryPrefix">Text put before a search query (not before documents), as the model was trained.</param>
public sealed record EmbeddingModel(string Name, string OnnxFile, string VocabFile, Pooling Pooling, string QueryPrefix, int MaxTokens = 512);

/// <summary>
/// Embeds text with a BERT-style ONNX model on the CPU: WordPiece tokens (lower-cased), one forward pass, pooling,
/// then L2 normalisation, so cosine similarity is a dot product. Thread-safe; one instance per model.
/// </summary>
public sealed class Embedder : IDisposable
{
    private readonly EmbeddingModel model;
    private readonly BertTokenizer tokenizer;
    private readonly InferenceSession session;
    private readonly bool takesTokenTypes;

    public Embedder(EmbeddingModel model)
    {
        this.model = model;
        OrtEnv.Instance().DisableTelemetryEvents(); // Windows ETW events; nothing leaves the machine either way.
        tokenizer = BertTokenizer.Create(model.VocabFile, new BertOptions { LowerCaseBeforeTokenization = true });
        // One intra-op thread per call keeps results identical from run to run; callers parallelise across texts.
        session = new InferenceSession(model.OnnxFile, new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 });
        takesTokenTypes = session.InputMetadata.ContainsKey("token_type_ids");
    }

    public string Name => model.Name;

    public float[] EmbedDocument(string text) => Embed(text);

    public float[] EmbedQuery(string text) => Embed(model.QueryPrefix + text);

    private float[] Embed(string text)
    {
        // [CLS] tokens [SEP], cut to the model's limit.
        var ids = tokenizer.EncodeToIds(text, model.MaxTokens, out _, out _);
        var n = ids.Count;
        var inputIds = new DenseTensor<long>([1, n]);
        var mask = new DenseTensor<long>([1, n]);
        var types = new DenseTensor<long>([1, n]);
        for (var i = 0; i < n; i++)
        {
            inputIds[0, i] = ids[i];
            mask[0, i] = 1;
        }

        List<NamedOnnxValue> inputs =
        [
            NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask),
        ];
        if (takesTokenTypes) inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", types));

        using var results = session.Run(inputs);
        var hidden = results.First(r => r.Name == "last_hidden_state").AsTensor<float>();
        var width = hidden.Dimensions[2];
        var vector = new float[width];
        if (model.Pooling == Pooling.Cls)
        {
            for (var d = 0; d < width; d++) vector[d] = hidden[0, 0, d];
        }
        else
        {
            for (var t = 0; t < n; t++)
                for (var d = 0; d < width; d++) vector[d] += hidden[0, t, d];
            for (var d = 0; d < width; d++) vector[d] /= n;
        }
        Normalize(vector);
        return vector;
    }

    private static void Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v) sum += x * x;
        var norm = (float)Math.Sqrt(sum);
        if (norm == 0) return;
        for (var i = 0; i < v.Length; i++) v[i] /= norm;
    }

    /// <summary>Cosine similarity of two normalised vectors.</summary>
    public static float Similarity(float[] a, float[] b)
    {
        float dot = 0;
        for (var i = 0; i < a.Length; i++) dot += a[i] * b[i];
        return dot;
    }

    public void Dispose() => session.Dispose();
}
