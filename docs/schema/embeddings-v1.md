# embeddings-v1

`<project>/generated/embeddings.json`, written by `adatrace embed`: one vector per searchable node, so people and
the agent can find nodes by meaning ("code that clears a token when it's removed"). Committed; searching needs
no API key and no network, because queries are embedded on the user's machine by the same committed model.

**Candidates, not evidence.** A search hit is a lead to check in the graph. Trace verdicts (covered, broken,
untested) come only from the graph's links.

## Model

`models/bge-small-en-v1.5`: BAAI's bge-small-en-v1.5, int8 ONNX, 384 dimensions, [CLS] pooling, L2-normalised,
run on the CPU with ONNX Runtime (`src/AdaTrace.Search`). Queries get the model's search prefix; documents
don't. Both files are pinned by sha256 and checked on load. Why this model: `models/bge-small-en-v1.5/README.md`.

ONNX Runtime 1.32 ships native libraries for Windows (x64, arm64), Linux (x64, arm64) and macOS on Apple
silicon. Intel Macs can use everything except search.

## What is embedded

| Label | Text |
|---|---|
| `Subprogram`, `Package` | The AI summary (summaries-v1) |
| `Requirement` | Title and text |
| `SpecUnit`, `DesignUnit` | Section title and description |
| `SystemTest` | Name and purpose |
| `ProblemReport` | Title and text (the synthetic reports in process-v1 have text) |

Nodes without text are left out. Tokeneer: 1,268 vectors (including the two synthetic problem reports), 2.8 MB.

## Layout

```json
{
  "schemaVersion": 1,
  "model": "bge-small-en-v1.5-int8",
  "dimensions": 384,
  "items": [
    { "id": "req:FAU_GEN.1.1", "label": "Requirement", "textHash": "<sha256>", "vector": "<base64>" }
  ]
}
```

One item per line, sorted by `id`; UTF-8 without BOM, LF. `vector` is base64 of little-endian float32.
`textHash` is SHA-256 of the model name, a newline and the embedded text. The test `Committed_embeddings_are_current`
fails when any text changed; `This_machine_reproduces_the_committed_vectors` re-embeds a sample on each CI OS.

## Retrieval quality on Tokeneer

For the 85 requirements whose code is known from `Traceto` chains, the requirement text ranks a correct
subprogram in the top 10 for 35% of them (`Requirement_text_finds_the_code_that_implements_it` keeps a 30% floor).
Over source comments alone it was 22%. Re-ranking by call-graph neighbours added almost nothing (36%), so it isn't
used. Requirements are abstract ("The TSF shall...") and code is fine-grained: search narrows the field, and the
graph decides.

```
dotnet run --project src/AdaTrace.Cli -- embed --project data/tokeneer
dotnet run --project src/AdaTrace.Cli -- search --project data/tokeneer --label Subprogram --top 5 residual information is cleared when a token is removed
```
