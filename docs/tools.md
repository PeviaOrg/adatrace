# AdaTrace tools and the agent

The agent is any MCP client, such as Claude Code or Claude Desktop, connected to `adatrace-mcp`, the AdaTrace MCP
server (`src/AdaTrace.Mcp`). The server answers certification traceability questions about Tokeneer from one
Relate graph (docs/store.md). Each tool is a few Cypher queries in `src/AdaTrace.Tools/TraceTools.cs`.

## Running it

Claude Code picks the server up from `.mcp.json` in the repo root. Open the repo in Claude Code, approve the
`adatrace` server, and ask. Any other MCP client can start it the same way:

```
dotnet run --project src/AdaTrace.Mcp --configuration Release -- --project data/tokeneer
```

On start the server checks `data/tokeneer/store`. If the store is missing or was built from other inputs (it
records a hash of the five generated files), the server rebuilds it, which takes about 2 seconds. It then opens
the store **read-only**, so no tool, raw Cypher included, can change the graph. Only the .NET SDK is needed: no
API key, no network, and no database server.

## Tools

| Tool | Question | How the graph answers it |
|---|---|---|
| `overview` | What's in here? | Node counts per label, plus what's real and what's synthetic |
| `search` | Where is X? (by meaning) | Vector index over summaries and document text. Gives candidates only |
| `trace_requirement` | Is requirement R implemented, tested, and is the evidence sound? | `TRACES_TO*` from code and design to R and its parts; `VERIFIES` from tests; `RUN_OF`/`PRODUCED_BY` to tools |
| `impact_of_commit` | What does this change affect? | `MODIFIES` → `TRACES_TO*` → requirements; `VERIFIES` → tests to rerun; `CALLS*1..2` callers; reviews closed before it |
| `review_integrity` | Do reviews still cover the code, and were they independent? | Review → package → code ← later commit; reviewer = commit author |
| `unqualified_evidence` | Is every result produced by a qualified tool? | `PRODUCED_BY` a tool with `qualified: false`, then on to the requirements the test supports |
| `similar_reports` | Have we seen this problem before? | Vector search over problem reports, then `MENTIONS` to code and back to other reports |
| `trace_gaps` | What is untraced or broken? | Anti-joins on the trace chain, plus the 81 real `BrokenTrace` links |
| `classify_packages` | Which modules are SFR-enforcing, supporting or non-interfering? | Trace to an SFR; `CALLS*` from enforcing code. A computed first cut for an evaluator to review |
| `data_flow` | Can variable A influence B? | `shortestPath` over `FLOWS_TO` (from SPARK `Global`/`Depends`), with the subprograms each step passes through |
| `cypher` | Anything else | Read-only Cypher, at most 200 rows |

**Evidence rule.** Verdicts come only from graph links: trace comments, tests, reviews, commits and tools.
`aiSummary` and search scores help the agent *find* things; no tool decides anything from them.

## Ground truth

`ToolTests` run every tool on a freshly built store and check each planted defect (ground-truth.md) is found by
its tool, exactly:

| Defect | Tool | Found |
|---|---|---|
| Commit impact | `impact_of_commit` | the 3 subprograms, 2 requirements (FAU_ARP.1.1, FPT_FLS.1.1), 5 system tests |
| Stale review | `review_integrity` | the review of `Bio` and the later commit |
| Self-review | `review_integrity` | the review of `KeyStore` (SFR-enforcing) by its author |
| Unqualified tool | `unqualified_evidence`, `trace_requirement` | the run of ST.UserEntry.3, and the requirements it supports (FDP_RIP.2.1 among them) |
| Near-duplicate reports | `similar_reports` | S2 from S1 by meaning, then real fault 15 through the code both mention |

`McpServerTests` start the real server over stdio with the MCP SDK's client, on a project with no store, and
check that it builds the store, lists the tools, answers, and refuses writes.

## Real findings on Tokeneer

What the tools report on the real data, not the planted defects:

- **81 broken trace links** (51 distinct targets): code and design that point at design or spec units that
  don't exist. Many come from AdaCore's rename of `Interface` to `Interfac` (a reserved word in Ada 2005) that
  never reached the `Traceto` comments, and a few are typos such as `CongfigData`.
- **120 requirements no code reaches** through the trace chain, mostly SFRs met by the environment rather than by
  TIS code, e.g. the cryptographic key management SFRs (FCS_CKM).
- **78 subprograms in SFR-enforcing packages with no trace link.**
