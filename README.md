# AdaTrace

Certification traceability for Ada and SPARK code, as a graph. Work in progress for the
[Relate by Neo4j Hackathon](https://relate.devpost.com/); the full README comes with the submission.

## Try it

You need only the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0): no database server, no API key,
no AI client.

```sh
dotnet run --project src/AdaTrace.Cli -- demo     # the planted defects and real findings, checked against ground truth
dotnet run --project src/AdaTrace.Cli -- help     # one command per question (docs/tools.md)
```

To ask in plain words instead, open the repo in Claude Code (it picks up `.mcp.json`) or connect any MCP client to
`adatrace-mcp`; see [docs/tools.md](docs/tools.md).

## What's here so far

- `ada-astgen`: parses Ada and SPARK sources with tree-sitter-ada into a versioned JSON AST
  ([contract](docs/schema/ast-v1.md)). No Ada toolchain needed.
- `ada-graph`: turns that AST into a property graph of packages, subprograms, calls, package state and data flow
  from SPARK contracts ([contract](docs/schema/graph-v1.md)), as JSON or Cypher for Relate.

```sh
dotnet test --solution adatrace.slnx     # needs only a .NET 10 SDK
dotnet run --project ada-astgen/src/AdaAstgen -- <ada sources> -o ast
dotnet run --project ada-graph/src/AdaGraph.Cli -- ast -o graph.json --report coverage.md
```

Licence: Apache-2.0, see [LICENSE](LICENSE) and [NOTICE](NOTICE) for third-party material and disclosure.
