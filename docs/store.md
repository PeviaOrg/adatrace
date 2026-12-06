# The AdaTrace store

`data/tokeneer/store.cl` is the [Relate](https://github.com/relatedb/relate) store the agent and its tools query:
one file in Relate's single-file mode, committed in the repo so a clone can query it at once. It holds everything
in `data/tokeneer/generated/`, and the sidecar `data/tokeneer/store.cl.sha256` records the hash of those files. The
tools open it read-only (several readers at once are fine), and rebuild it (about two seconds, only the .NET SDK
needed) when the generated files change, when it is missing, or when it can't be opened on the machine; after a
rebuild from changed data, commit both files again. `CommittedStoreTests` check on every OS in CI that the
committed store matches the committed data and opens, and that a built store is exactly those two files.
`adatrace build --project data/tokeneer --out <file.cl>` builds a fresh store anywhere else.

## What goes in

| Layer | From | Labels | Real or synthetic |
|---|---|---|---|
| Code | `code.graph.json` (graph-v1) | `File`, `Package`, `Subprogram`, `Parameter`, `Variable` | Real (Tokeneer source) |
| Trace | `trace.json` (trace-v1) | `Requirement`, `SpecUnit`, `DesignUnit`, `SystemTest`, `ProblemReport` | Real (Tokeneer documents) |
| Process | `process.json` (process-v1) | `Person`, `Commit`, `Review`, `Tool`, `TestRun`, `ProblemReport` (S1, S2) | Synthetic (`synthetic: true`) |

Every node has `id` (the id used in the JSON) and `layer` (`code`, `trace` or `process`), plus the properties
its schema documents. Relationship types and properties are as in each schema. The layers join by id:
`TRACES_TO` from a `Subprogram` to a `DesignUnit`, `MODIFIES` from a `Commit` to a `Subprogram`, and so on.

Added on load:

- **`aiSummary`, `aiModel`** on `Subprogram` and `Package` (summaries-v1). The source comment stays in `doc`.
  AI text helps find things; it is never evidence for a verdict.
- **`:Searchable`** as a second label on every node with an embedding (embeddings-v1), with `embedding`
  (384 floats), `searchLabel` (the node's own label) and `searchText` (the text that was embedded).

## Indexes

| Index | Definition | Use |
|---|---|---|
| `<Label>_id` | uniqueness constraint on `id`, one per label | look-ups and joins by id |
| `searchable_embedding` | vector index on `Searchable.embedding`, cosine, filterable by `searchLabel` | search by meaning |
| `searchable_text` | full-text index on `Searchable.searchText` | search by words |

## Queries this enables

Search by meaning, then follow the graph, in one statement: from a new problem report to the real fault that
hit the same code (the planted near-duplicates, ground-truth.md).

```cypher
MATCH (n:Searchable)
SEARCH n IN (VECTOR INDEX searchable_embedding FOR $queryVector WHERE n.searchLabel = 'ProblemReport' LIMIT 3)
MATCH (n)-[:MENTIONS]->(code:Subprogram)<-[:MENTIONS]-(other:ProblemReport)
WHERE other <> n
RETURN DISTINCT other.id
```

A process check as a single pattern: reviews closed before a later change to the code they covered.

```cypher
MATCH (r:Review)-[:REVIEWED]->(:Package)-[:CONTAINS]->(:Subprogram)<-[:MODIFIES]-(c:Commit)
WHERE c.date > r.closedAt
RETURN DISTINCT r.id, c.id
```

`$queryVector` comes from the committed embedding model (`adatrace search` shows how). `StoreTests` builds the
store from scratch and runs these queries, with counts per label and per relationship type checked against
the JSON.

## Relate.Net

The store is written through Relate.Net 1.5.0, from the committed local feed in `packages/` (see its README:
nuget.org has only a Windows-only preview). Its native library covers win-x64, linux-x64, linux-arm64,
osx-x64 and osx-arm64.
