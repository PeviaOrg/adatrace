using AdaTrace.Generate;
using AdaTrace.Search;
using AdaTrace.Store;
using Relate.Net;
using AdaTrace.Spec.Trace;
using AdaTrace.Summaries;

// adatrace extract-spec --project <dir>
//   reads  <dir>/docs (the project's documents) and <dir>/generated/code.graph.json (ada-graph's output)
//   writes <dir>/generated/trace.json and <dir>/generated/trace-report.md
// adatrace summarize --project <dir> [--model <name>] [--limit <n>] [--dry-run]
//   reads  <dir>/generated/code.graph.json and <dir>/code, and the cached <dir>/generated/summaries.json
//   sends only new or changed units to the model (key in OPENAI_API_KEY), writes <dir>/generated/summaries.json
// adatrace generate --project <dir> [--seed <n>]
//   reads  <dir>/generated/{code.graph,trace}.json
//   writes <dir>/generated/process.json (synthetic process layer) and <dir>/generated/ground-truth.md
// adatrace embed --project <dir>
//   reads  <dir>/generated/{code.graph,trace,summaries,process}.json; embeds them with the committed local model
//   writes <dir>/generated/embeddings.json
// adatrace build --project <dir> [--out <store>]
//   reads  <dir>/generated/{code.graph,trace,process,summaries,embeddings}.json
//   writes a new Relate store at <store> (default <dir>/store; it must not exist yet), see docs/store.md
// adatrace search --project <dir> [--label <label>] [--top <n>] <query...>
//   ranks nodes by meaning against <dir>/generated/embeddings.json (candidates only, never evidence)
// Exit codes: 0 done; 1 some summaries failed; 2 usage error or missing input.
const string Usage = """
    usage: adatrace extract-spec --project <dir>
           adatrace summarize --project <dir> [--model <name>] [--limit <n>] [--dry-run]
           adatrace generate --project <dir> [--seed <n>]
           adatrace embed --project <dir>
           adatrace build --project <dir> [--out <store>]
           adatrace search --project <dir> [--label <label>] [--top <n>] <query...>
    """;
const string DefaultModel = "gpt-5.5";

return args switch
{
    ["extract-spec", "--project", var project] => ExtractSpec(project),
    ["summarize", "--project", var project, .. var options] => await Summarize(project, options),
    ["generate", "--project", var project] => Generate(project, ProcessGenerator.DefaultSeed),
    ["generate", "--project", var project, "--seed", var seed] when int.TryParse(seed, out var s) => Generate(project, s),
    ["embed", "--project", var project] => Embed(project),
    ["build", "--project", var project] => Build(project, Path.Combine(project, "store")),
    ["build", "--project", var project, "--out", var store] => Build(project, store),
    ["search", "--project", var project, .. var options] when options.Length > 0 => Search(project, options),
    _ => UsageError(),
};

int Generate(string project, int seed)
{
    var generated = Path.Combine(project, "generated");
    var codeGraph = Path.Combine(generated, "code.graph.json");
    var traceGraph = Path.Combine(generated, "trace.json");
    if (Missing(codeGraph, traceGraph)) return 2;

    var process = ProcessGenerator.Generate(InputGraph.Load(codeGraph, traceGraph), seed);
    File.WriteAllBytes(Path.Combine(generated, "process.json"), ProcessJsonWriter.Write(process));
    File.WriteAllBytes(Path.Combine(generated, "ground-truth.md"), GroundTruthReport.Write(process));
    Console.Error.WriteLine($"adatrace: {process.Nodes.Count} synthetic nodes, {process.Edges.Count} edges, {process.Planted.Count} planted defects (seed {seed}) -> {generated}");
    return 0;
}

int Build(string project, string store)
{
    var generated = Path.Combine(project, "generated");
    string[] inputs = ["code.graph.json", "trace.json", "process.json", "summaries.json", "embeddings.json"];
    if (Missing(inputs.Select(f => Path.Combine(generated, f)).ToArray())) return 2;
    if (Directory.Exists(store) || File.Exists(store))
    {
        Console.Error.WriteLine($"adatrace: {store} exists; remove it first (a build always starts from an empty store)");
        return 2;
    }

    var graph = GraphSet.Load(generated);
    using var db = RelateDatabase.Open(store);
    var result = StoreBuilder.Build(graph, db);
    Console.Error.WriteLine($"adatrace: {result.Nodes:N0} nodes, {result.Edges:N0} relationships in {result.Elapsed.TotalSeconds:F1}s -> {store}");
    foreach (var (label, count) in result.NodesByLabel.OrderBy(x => x.Key, StringComparer.Ordinal)) Console.Error.WriteLine($"  {label,-14} {count,6:N0}");
    return 0;
}

int Embed(string project)
{
    var generated = Path.Combine(project, "generated");
    string[] inputs = ["code.graph.json", "trace.json", "summaries.json", "process.json"];
    if (Missing(inputs.Select(f => Path.Combine(generated, f)).ToArray())) return 2;

    var texts = EmbeddingTexts.Build(Path.Combine(generated, inputs[0]), Path.Combine(generated, inputs[1]), Path.Combine(generated, inputs[2]),
        Path.Combine(generated, inputs[3]));
    using var embedder = new Embedder(EmbeddingModels.BgeSmall());
    var set = EmbeddingWriter.Embed(texts, embedder);
    var output = Path.Combine(generated, "embeddings.json");
    File.WriteAllBytes(output, EmbeddingStore.Write(set));
    Console.Error.WriteLine($"adatrace: {set.Items.Count} vectors of {set.Dimensions} from {embedder.Name} -> {output}");
    return 0;
}

int Search(string project, string[] options)
{
    var labels = new List<string>();
    var top = 10;
    var words = new List<string>();
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--label" when i + 1 < options.Length: labels.Add(options[++i]); break;
            case "--top" when i + 1 < options.Length && int.TryParse(options[i + 1], out var n) && n > 0: top = n; i++; break;
            default: words.Add(options[i]); break;
        }
    }
    var store = Path.Combine(project, "generated", "embeddings.json");
    if (words.Count == 0) return UsageError();
    if (Missing(store)) return 2;

    var set = EmbeddingStore.Read(store);
    using var embedder = new Embedder(EmbeddingModels.BgeSmall());
    if (set.Model != embedder.Name)
    {
        Console.Error.WriteLine($"adatrace: {store} was made with {set.Model}, not {embedder.Name}; run adatrace embed");
        return 2;
    }
    foreach (var hit in new VectorIndex(set).Search(embedder.EmbedQuery(string.Join(' ', words)), top, [.. labels]))
        Console.WriteLine($"{hit.Score:F3}  {hit.Label,-13} {hit.Id}");
    return 0;
}

int UsageError()
{
    Console.Error.WriteLine(Usage);
    return 2;
}

bool Missing(params string[] paths)
{
    foreach (var required in paths)
    {
        if (Directory.Exists(required) || File.Exists(required)) continue;
        Console.Error.WriteLine($"adatrace: {required} not found");
        return true;
    }
    return false;
}

int ExtractSpec(string project)
{
    var docs = Path.Combine(project, "docs");
    var generated = Path.Combine(project, "generated");
    var codeGraph = Path.Combine(generated, "code.graph.json");
    if (Missing(docs, codeGraph)) return 2;

    var trace = TraceBuilder.Build(docs, codeGraph);
    File.WriteAllBytes(Path.Combine(generated, "trace.json"), TraceJsonWriter.Write(trace));
    File.WriteAllBytes(Path.Combine(generated, "trace-report.md"), TraceReport.Write(trace, project.Replace('\\', '/')));
    Console.Error.WriteLine($"adatrace: {trace.Nodes.Count} nodes, {trace.Edges.Count} edges, {trace.BrokenTraces.Count} broken traces -> {generated}");
    return 0;
}

async Task<int> Summarize(string project, string[] options)
{
    string model = DefaultModel;
    int? limit = null;
    var dryRun = false;
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--model" when i + 1 < options.Length: model = options[++i]; break;
            case "--limit" when i + 1 < options.Length && int.TryParse(options[i + 1], out var n) && n > 0: limit = n; i++; break;
            case "--dry-run": dryRun = true; break;
            default: return UsageError();
        }
    }

    var generated = Path.Combine(project, "generated");
    var codeGraph = Path.Combine(generated, "code.graph.json");
    var code = Path.Combine(project, "code");
    if (Missing(codeGraph, code)) return 2;
    var store = Path.Combine(generated, "summaries.json");

    var inputs = SummaryInputs.Build(codeGraph, code);
    var pending = Summarizer.Pending(inputs, SummaryStore.Read(store), model);
    Console.Error.WriteLine($"adatrace: {inputs.Count} units, {pending.Count} new or changed for {model}");
    if (dryRun || pending.Count == 0) return 0;

    var key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    if (string.IsNullOrWhiteSpace(key))
    {
        Console.Error.WriteLine("adatrace: OPENAI_API_KEY is not set");
        return 2;
    }

    using var client = new OpenAiSummaryModel(model, key);
    var run = await Summarizer.RunAsync(inputs, store, client, DateOnly.FromDateTime(DateTime.UtcNow),
        limit: limit, log: m => Console.Error.WriteLine($"adatrace: {m}"));
    Console.Error.WriteLine($"adatrace: {run.Generated} generated, {run.Reused} reused, {run.Removed} removed, {run.Failed.Count} failed; " +
                            $"{run.InputTokens:N0} input / {run.OutputTokens:N0} output tokens -> {store}");
    return run.Failed.Count > 0 ? 1 : 0;
}
