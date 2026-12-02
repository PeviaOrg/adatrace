using System.Reflection;
using AdaGraph.Input;
using AdaGraph.Model;
using AdaGraph.Resolve;

namespace AdaGraph.Build;

/// <summary>Everything ada-graph learns from one ada-astgen run: the graph being built, and the scopes to resolve names in.</summary>
public sealed class Analysis(AstRun run, Declarations declarations, GraphWriterState graph, ScopeTable scopes)
{
    public AstRun Run { get; } = run;
    public Declarations Declarations { get; } = declarations;
    public GraphWriterState Graph { get; } = graph;
    public ScopeTable Scopes { get; } = scopes;

    public GraphDocument ToDocument() =>
        Graph.ToDocument(GraphBuilder.ToolVersion, new GraphInput(Run.Manifest.ToolVersion, Run.Manifest.GrammarCommit, Run.Files.Count));
}

/// <summary>ada-astgen output -> graph-v1. Collects declarations from every file, merges and links them, then resolves names.</summary>
public static class GraphBuilder
{
    public static GraphDocument Build(AstRun run) => Analyze(run).ToDocument();

    public static Analysis Analyze(AstRun run)
    {
        var declarations = new Declarations();
        foreach (var file in run.Files) DeclarationCollector.Collect(file, declarations);

        var state = new GraphWriterState();
        var structure = new StructureBuilder(state);
        structure.Build(run, declarations);
        var scopes = new ScopeTable(declarations, structure);
        var calls = new CallBuilder(scopes, state);
        calls.Build(run);
        new DataFlowBuilder(declarations, structure, scopes, calls.ResolvedCalls, state).Build();
        return new Analysis(run, declarations, state, scopes);
    }

    public static string ToolVersion { get; } =
        typeof(GraphBuilder).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
}
