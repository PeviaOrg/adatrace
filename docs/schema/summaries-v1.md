# summaries-v1

`<project>/generated/summaries.json`, written by `adatrace summarize`: an AI-written description of every
`Subprogram` and `Package` in the code graph (graph-v1). Committed, so judges, CI and the agent never need an
API key.

**Not evidence.** Summaries help people read the graph and let the agent *find candidates* by meaning
("code that might implement FDP_RIP.2.1"). No trace verdict ever rests on them: links, coverage and gaps come
only from the code, its `Traceto` comments and the documents. In the graph store a summary is the `ai_summary`
property, kept apart from `doc` (the comment in the source).

## Layout

```json
{
  "schemaVersion": 1,
  "tool": { "name": "adatrace-summaries", "version": "0.1.0" },
  "note": "AI-generated descriptions for search. Not evidence: never used to decide a trace verdict.",
  "summaries": [
    { "id": "pkg:Admin", "summary": "...", "model": "gpt-5.5", "generatedAt": "2026-12-02", "inputHash": "<sha256>" }
  ]
}
```

One summary per line, sorted by `id` (the code graph's node id), UTF-8 without BOM, LF; values are escaped as
in graph-v1.

| Field | Meaning |
|---|---|
| `id` | Node id in `code.graph.json` (`sub:...` or `pkg:...`) |
| `summary` | 2–3 sentences in the system's domain terms |
| `model` | The model that wrote it |
| `generatedAt` | UTC date of the request |
| `inputHash` | SHA-256 of the system prompt and the unit's prompt; a mismatch means the summary is stale |

## Input per unit

Built only from the graph and the source (`src/AdaTrace.Summaries/SummaryInputs.cs`):

- **Subprogram:** kind, qualified name, file; the comment above it; `Global`, `Depends`, their `Refined_`
  forms, `Pre`, `Post`; up to 15 callees, callers, and package state read and written; its source, at most
  300 lines (longer units say how much was cut).
- **Package:** name, spec and body files; the comment above it; its subprograms with the first paragraph of
  each one's `Description:` comment; its state and constants with their types; nested packages; the spec source from the package line on,
  at most 300 lines.

The system prompt (`SummaryPrompt.cs`) describes the system, carries a glossary of Tokeneer's own terms (for
example AuthCert = Authorisation certificate), and asks for 2–3 sentences that state only what the input
shows. Because the prompt is in the hash, editing it marks every summary stale.

## Cache

A unit is sent to the model only when it has no summary, its `inputHash` changed, or `--model` differs from
the stored `model`. Units no longer in the graph are dropped. The test `Committed_summaries_are_current` fails
when the committed file is stale.

```
OPENAI_API_KEY=... dotnet run --project src/AdaTrace.Cli -- summarize --project data/tokeneer [--model gpt-5.5] [--limit n] [--dry-run]
```

Requests use OpenAI Chat Completions with strict structured output (`{"summary": string}`) and low reasoning
effort, eight in parallel, with retries on rate limits and server errors.
