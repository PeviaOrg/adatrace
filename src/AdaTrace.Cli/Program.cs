using AdaTrace.Spec.Trace;
using AdaTrace.Summaries;

// adatrace extract-spec --project <dir>
//   reads  <dir>/docs (the project's documents) and <dir>/generated/code.graph.json (ada-graph's output)
//   writes <dir>/generated/trace.json and <dir>/generated/trace-report.md
// adatrace summarize --project <dir> [--model <name>] [--limit <n>] [--dry-run]
//   reads  <dir>/generated/code.graph.json and <dir>/code, and the cached <dir>/generated/summaries.json
//   sends only new or changed units to the model (key in OPENAI_API_KEY), writes <dir>/generated/summaries.json
// Exit codes: 0 done; 1 some summaries failed; 2 usage error or missing input.
const string Usage = """
    usage: adatrace extract-spec --project <dir>
           adatrace summarize --project <dir> [--model <name>] [--limit <n>] [--dry-run]
    """;
const string DefaultModel = "gpt-5.5";

return args switch
{
    ["extract-spec", "--project", var project] => ExtractSpec(project),
    ["summarize", "--project", var project, .. var options] => await Summarize(project, options),
    _ => UsageError(),
};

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
