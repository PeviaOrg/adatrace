using AdaTrace.Generate;
using AdaTrace.Search;
using AdaTrace.Store;
using Relate.Net;
using AdaTrace.Spec.Trace;
using AdaTrace.Summaries;
using AdaTrace.Tools;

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
// adatrace build --project <dir> [--out <store.cl>]
//   reads  <dir>/generated/{code.graph,trace,process,summaries,embeddings}.json
//   writes a new single-file Relate store at <store.cl> (default <dir>/store.cl; it must not exist yet), see docs/store.md
// adatrace demo [--project <dir>]
//   walks through the planted defects and the real findings, checking each answer against the ground truth
// adatrace <tool> [--project <dir>] [--json] <arguments>
//   runs one tool (docs/tools.md) on <dir>/store, building it first if it's missing or stale; the text form is for
//   reading, --json prints exactly what the MCP server returns. <dir> defaults to data/tokeneer.
// Exit codes: 0 done; 1 some summaries failed, or the demo missed a planted defect; 2 usage error, missing input or
// a bad tool argument (such as an unknown id).
const string Usage = """
    usage: adatrace demo [--project <dir>]
           adatrace overview
           adatrace search [--label <label>] [--top <n>] <text...>
           adatrace trace-requirement <requirement id>             e.g. req:FDP_RIP.2.1
           adatrace impact-of-commit <sha or commit id>
           adatrace review-integrity
           adatrace unqualified-evidence
           adatrace similar-reports [--top <n>] <text...>
           adatrace trace-gaps
           adatrace classify-packages
           adatrace data-flow <from variable> <to variable>        ids (var:..., param:...) or qualified names
           adatrace cypher <read-only query...>
             every tool takes [--project <dir>] (default data/tokeneer) and [--json]

    pipeline (regenerates the committed data/<project>/generated files):
           adatrace extract-spec --project <dir>
           adatrace summarize --project <dir> [--model <name>] [--limit <n>] [--dry-run]
           adatrace generate --project <dir> [--seed <n>]
           adatrace embed --project <dir>
           adatrace build --project <dir> [--out <store.cl>]
    """;
const string DefaultProject = "data/tokeneer";
string[] toolCommands = ["demo", "overview", "search", "trace-requirement", "impact-of-commit", "review-integrity", "unqualified-evidence",
    "similar-reports", "trace-gaps", "classify-packages", "data-flow", "cypher"];
const string DefaultModel = "gpt-5.5";

return args switch
{
    ["extract-spec", "--project", var project] => ExtractSpec(project),
    ["summarize", "--project", var project, .. var options] => await Summarize(project, options),
    ["generate", "--project", var project] => Generate(project, ProcessGenerator.DefaultSeed),
    ["generate", "--project", var project, "--seed", var seed] when int.TryParse(seed, out var s) => Generate(project, s),
    ["embed", "--project", var project] => Embed(project),
    ["build", "--project", var project] => Build(project, StoreManager.StorePath(project)),
    ["build", "--project", var project, "--out", var store] => Build(project, store),
    ["help" or "--help" or "-h"] => Help(),
    [var command, .. var options] when toolCommands.Contains(command) => RunTool(command, options),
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

int RunTool(string command, string[] options)
{
    var project = DefaultProject;
    var json = false;
    string? label = null;
    int? top = null;
    var words = new List<string>();
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--project" when i + 1 < options.Length: project = options[++i]; break;
            case "--json": json = true; break;
            case "--label" when i + 1 < options.Length: label = options[++i]; break;
            case "--top" when i + 1 < options.Length && int.TryParse(options[i + 1], out var n) && n > 0: top = n; i++; break;
            default: words.Add(options[i]); break;
        }
    }
    var text = string.Join(' ', words);
    var arity = command switch
    {
        "trace-requirement" or "impact-of-commit" => words.Count == 1,
        "data-flow" => words.Count == 2,
        "search" or "similar-reports" or "cypher" => words.Count > 0,
        _ => words.Count == 0,
    };
    if (!arity || (label is not null && command != "search") || (top is not null && command is not ("search" or "similar-reports"))
        || (json && command == "demo")) return UsageError();
    if (Missing(Path.Combine(project, "generated"))) return 2;

    var (db, _) = StoreManager.OpenCurrent(Path.GetFullPath(project), m => Console.Error.WriteLine($"adatrace: {m}"));
    using (db)
    {
        using var conn = db.Connect();
        using var embedder = new Embedder(EmbeddingModels.BgeSmall());
        var tools = new TraceTools(conn, embedder);
        var output = Console.Out;
        try
        {
            switch (command)
            {
                case "demo":
                    return new Demo(tools, PlantedDefects.Read(Path.Combine(project, "generated", "process.json")), output).Run() == 0 ? 0 : 1;
                case "overview": Show(tools.Overview(), ToolText.Write); break;
                case "search": Show(tools.Search(text, label, top ?? 10), ToolText.Write); break;
                case "trace-requirement": Show(tools.TraceRequirement(words[0]), (w, r) => ToolText.Write(w, r)); break;
                case "impact-of-commit": Show(tools.ImpactOfCommit(words[0]), (w, r) => ToolText.Write(w, r)); break;
                case "review-integrity": Show(tools.ReviewIntegrity(), ToolText.Write); break;
                case "unqualified-evidence": Show(tools.UnqualifiedEvidence(), (w, r) => ToolText.Write(w, r)); break;
                case "similar-reports": Show(tools.SimilarReports(text, top ?? 5), (w, r) => ToolText.Write(w, r)); break;
                case "trace-gaps": Show(tools.TraceGaps(), (w, r) => ToolText.Write(w, r)); break;
                case "classify-packages": Show(tools.ClassifyPackages(), (w, r) => ToolText.Write(w, r)); break;
                case "data-flow": Show(tools.DataFlow(words[0], words[1]), ToolText.Write); break;
                case "cypher": Show(tools.Cypher(text), ToolText.Write); break;
            }
            return 0;
        }
        catch (Exception e) when (e is ArgumentException or RelateException)
        {
            if (json) output.WriteLine(ToolJson.Error(e.Message));
            Console.Error.WriteLine($"adatrace: {e.Message}");
            return 2;
        }
    }

    void Show<T>(T result, Action<TextWriter, T> asText)
    {
        if (json) Console.Out.WriteLine(ToolJson.Serialize(result));
        else asText(Console.Out, result);
    }
}

int Help()
{
    Console.WriteLine(Usage);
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
