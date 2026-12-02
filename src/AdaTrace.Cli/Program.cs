using AdaTrace.Spec.Trace;

// adatrace extract-spec --project <dir>
//   reads  <dir>/docs (the project's documents) and <dir>/generated/code.graph.json (ada-graph's output)
//   writes <dir>/generated/trace.json and <dir>/generated/trace-report.md
// Exit codes: 0 written; 2 usage error or missing input.
const string Usage = "usage: adatrace extract-spec --project <dir>   (reads <dir>/docs and <dir>/generated/code.graph.json)";

if (args is not ["extract-spec", "--project", var project])
{
    Console.Error.WriteLine(Usage);
    return 2;
}

var docs = Path.Combine(project, "docs");
var generated = Path.Combine(project, "generated");
var codeGraph = Path.Combine(generated, "code.graph.json");
foreach (var required in new[] { docs, codeGraph })
{
    if (Directory.Exists(required) || File.Exists(required)) continue;
    Console.Error.WriteLine($"adatrace: {required} not found");
    return 2;
}

var trace = TraceBuilder.Build(docs, codeGraph);
File.WriteAllBytes(Path.Combine(generated, "trace.json"), TraceJsonWriter.Write(trace));
File.WriteAllBytes(Path.Combine(generated, "trace-report.md"), TraceReport.Write(trace, project.Replace('\\', '/')));
Console.Error.WriteLine($"adatrace: {trace.Nodes.Count} nodes, {trace.Edges.Count} edges, {trace.BrokenTraces.Count} broken traces -> {generated}");
return 0;
