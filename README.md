# AdaTrace

**Certification evidence for Ada software as one graph.** AdaTrace loads a real certified system's code,
requirements, formal specification, design, tests, fault log and development history into one
[Relate](https://github.com/relatedb/relate) graph, and answers the questions certification turns on, such as
*"what does this change affect?"*, *"is this evidence still valid?"* and *"have we seen this problem before?"*,
by following relationships. Every answer can be checked: it is a path through the graph, not an opinion.

Built for the [Relate by Neo4j Hackathon](https://relate.devpost.com/). Licence: Apache-2.0.
**[Watch the 2-minute demo](https://youtu.be/zDWLuHhTiOg).**

## The problem

Ada, and its formally provable subset SPARK, is used where software failure costs lives: military and avionics
systems, medical devices, rail and space. There, quality has to be *shown*, not claimed. Standards such as
Common Criteria (security), DO-178C (avionics) and IEC 62304 (medical device software) require **traceability**:
every requirement linked to the design and code that implement it and the tests that verify it, and every change,
review and test result accounted for.

That evidence lives in separate places: requirement documents, design specs, source comments, test reports, a fault
log, the version history, review records. Engineers and evaluators connect it by hand, in spreadsheets, again
after every change. It is slow and error-prone, and the errors that matter most are the quiet ones: a review that
no longer covers the code it approved, a test result produced by an unqualified tool, a "new" problem report that
is an old fault in other words.

**Who it's for:** the certification lead or evaluator who has to answer for the evidence, and the engineers who
change the code and need to know what their change touches.

## Why a graph

Every certification question is a question about **connections**, so it is a path through a graph:

| Question | The path that answers it |
|---|---|
| What can this commit affect, and which tests must be rerun? | `Commit → MODIFIES → Subprogram → TRACES_TO* → Requirement`, and `SystemTest → VERIFIES →` any unit on that chain |
| Does every review still cover the code it approved? | `Review → REVIEWED → Package → CONTAINS → Subprogram ← MODIFIES ← Commit`, with the commit later than the review |
| Was the review independent? | the same pattern, where the reviewer `AUTHORED` one of those commits |
| Is the verification evidence sound? | `TestRun → PRODUCED_BY → Tool {qualified: false}`, then on to the requirements the test supports |
| Have we seen this problem before? | search reports by meaning, then `ProblemReport → MENTIONS → Subprogram ← MENTIONS ← ProblemReport` |
| Which modules enforce security, which support it? | `Package → Subprogram → TRACES_TO* → Requirement {kind: 'sfr'}`, then `CALLS*` from that code |
| Can this input influence that state? | `shortestPath` over `FLOWS_TO`, from SPARK's own data-flow contracts |

In documents, each of these is a manual cross-referencing job. In the graph, each is one query.

The problem-report question shows the difference best. A new report says *"Station misbehaves when a user pulls
the card out after being refused entry."* Search by meaning finds a similar recent report, but not real
**fault 15**, the original occurrence, because fault 15's title is just a subprogram name
(`Error in UserEntry.FailedAccessTokenRemoved`): by meaning alone it ranks only about 6th of 55. The graph gets
there in one hop, because both reports mention the same code. **Search proposes, relationships prove.**

## Try it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.403 or a later 10.0.4xx;
`global.json` pins it) and git. Nothing else: no database server, no API key, no AI client, no Ada compiler.
It runs on Windows (x64), Linux and macOS; CI checks all three on every commit.

```sh
git clone https://github.com/PeviaOrg/adatrace.git
cd adatrace
dotnet run --project src/AdaTrace.Cli -- demo
```

The first run compiles the project (about a minute), then opens the committed Relate store,
`data/tokeneer/store/`. The demo then asks the question behind each of five defects planted in the data, prints the graph
path and the answer, checks the answer against the ground truth, and shows what the same queries find in the real
data. It ends with `Result: 5 of 5 planted defects found exactly` (and exits with 0).

Then ask your own questions. Each one is a command (`help` lists them):

```sh
dotnet run --project src/AdaTrace.Cli -- trace-requirement req:FDP_RIP.2.1
dotnet run --project src/AdaTrace.Cli -- impact-of-commit 3961021
dotnet run --project src/AdaTrace.Cli -- review-integrity
dotnet run --project src/AdaTrace.Cli -- similar-reports "card removed after access was denied"
dotnet run --project src/AdaTrace.Cli -- trace-gaps
dotnet run --project src/AdaTrace.Cli -- help
```

Add `--json` to any command for machine-readable output. To check everything yourself: `dotnet test` (313 tests,
about a minute).

### Explore the graph with Cypher

`adatrace cypher` runs any read-only Cypher query on the store. Some to start from:

```sh
# Requirements that mention fingerprints (full-text index), and how much code traces to each
dotnet run --project src/AdaTrace.Cli -- cypher "MATCH (n:Searchable) SEARCH n IN (FULLTEXT INDEX searchable_text FOR 'fingerprint' LIMIT 50) WITH n WHERE n:Requirement OPTIONAL MATCH (code:Subprogram)-[:TRACES_TO*1..8]->(n) RETURN n.id, count(DISTINCT code) AS code ORDER BY code DESC, n.id"

# The whole trace chain from one subprogram to the security requirement it implements
dotnet run --project src/AdaTrace.Cli -- cypher "MATCH p = (:Subprogram {id: 'sub:UserEntry.ValidateFinger(Stats.T)'})-[:TRACES_TO*1..8]->(:Requirement {kind: 'sfr'}) RETURN [n IN nodes(p) | n.id]"

# The system tests that exercise the KeyStore package
dotnet run --project src/AdaTrace.Cli -- cypher "MATCH (:Package {id: 'pkg:KeyStore'})-[:CONTAINS]->(:Subprogram)-[:TRACES_TO*1..8]->(u)<-[:VERIFIES]-(t:SystemTest) RETURN DISTINCT t.id ORDER BY t.id"

# Who changes security-enforcing code most (an EXISTS subquery over the trace chain)
dotnet run --project src/AdaTrace.Cli -- cypher "MATCH (p:Person)-[:AUTHORED]->(:Commit)-[:MODIFIES]->(s:Subprogram) WHERE EXISTS { MATCH (s)-[:TRACES_TO*1..8]->(:Requirement {kind: 'sfr'}) } RETURN p.name, count(DISTINCT s) AS sfrCode ORDER BY sfrCode DESC"

# The most-called subprograms: where a change ripples furthest
dotnet run --project src/AdaTrace.Cli -- cypher "MATCH (s:Subprogram)<-[:CALLS]-(c:Subprogram) RETURN s.id, count(DISTINCT c) AS callers ORDER BY callers DESC LIMIT 10"
```

`dotnet run --project src/AdaTrace.Cli -- overview` lists every label; [docs/store.md](docs/store.md) and the
schemas in [docs/schema](docs/schema) describe every property and relationship.

### Ask in plain words

AdaTrace is also an MCP server, `adatrace-mcp`, so an AI agent can answer questions in plain words using the
same tools. Open the repo in [Claude Code](https://claude.com/claude-code) and approve the `adatrace` server
(`.mcp.json` sets it up), then ask, for example: *"Is the evidence for FDP_RIP.2.1 sound?"* or *"A user reports
the station misbehaves when someone pulls their card out after being refused entry. Have we seen this before?"*
Any other MCP client works too; see [docs/tools.md](docs/tools.md). The agent is a convenience: its answers come
from the same graph queries as the commands above.

## What's in the graph

The subject is **Tokeneer ID Station**, a biometric access-control system that the US National Security Agency
commissioned as a demonstration of high-assurance development. It was written in SPARK Ada to Common Criteria
EAL5 and published with its full documentation, which makes it one of very few certified-grade systems whose
complete evidence is public.

| Layer | Source | In the graph | Real or synthetic |
|---|---|---|---|
| Code | 120 Ada files (36,000 lines), parsed with tree-sitter-ada | 63 packages, 617 subprograms, 247 variables, 899 parameters; `CALLS`, `CONTAINS`, `READS`, `WRITES`, `FLOWS_TO` (from SPARK contracts) | Real |
| Requirements | Software requirements (41_1.pdf), Protection Profile (31_2.pdf) | 217 requirements: 12 scenarios, 127 conditions, 78 security functional requirements (SFRs) | Real |
| Specification and design | Z formal specification and formal design (LaTeX) | 115 spec units, 167 design units | Real |
| Trace links | `Traceto` comments in code, design and spec | 602 `TRACES_TO`, plus 81 broken links kept as `BrokenTrace` nodes | Real |
| Verification | System test specification (63_1.pdf) | 33 system tests, 246 `VERIFIES` | Real |
| Faults | Tokeneer's fault log | 54 problem reports, `MENTIONS` code and design | Real |
| Process | Generated (seed 42) | 7 people, 99 commits, 59 reviews, 2 tools, 33 test runs, 2 problem reports | Synthetic |

In all: **2,815 nodes and 8,817 relationships of 17 types.** Tokeneer's public release has no version history,
reviews or test-run records, so that layer is generated, marked `synthetic: true`, and contains five deliberately
planted defects ([ground-truth.md](data/tokeneer/generated/ground-truth.md)). That gives a benchmark with known
answers: the tests and the demo check that each defect is found exactly, and that nothing else is.

### What it finds in the real data

Not planted, found in Tokeneer as published:

- **81 broken trace links**: code and design pointing at design or spec units that don't exist. 19 of them come
  from one cause: the code's `Interface` packages were renamed `Interfac` (Ada 2005 made `interface` a reserved
  word), and the trace comments were renamed with them, away from the design that still says `Interface`.
- **120 requirements that no code reaches** through the trace chain, mostly security requirements met by the
  environment rather than by the station's own code, such as cryptographic key management.
- **78 subprograms in security-enforcing packages with no trace link at all.**
- A first-cut Common Criteria module classification: **21 SFR-enforcing, 33 SFR-supporting and 9 non-interfering
  packages**, computed by traversal, for an evaluator to review.

## How Relate is used

**Relate mode: directory.** The whole graph is one embedded Relate database kept as a directory and committed in
the repo: **`data/tokeneer/store/`** (9 MB). It is opened in-process through Relate.Net, read-only, so no query
can change the evidence. It records a hash of the data it was built from (`data/tokeneer/generated/`): if that
data changes, or the store can't be opened on some machine, it is rebuilt from it in about two seconds.

**Why directory mode:** certification evidence has to persist and be the same for everyone who checks it. A
store committed in the repo lets a clone query exactly the graph described here, at once; in-memory data would
vanish when the program stops.

| Relate capability | Used for |
|---|---|
| Labelled property graph, 16 labels and 17 relationship types | code, requirements, spec, design, tests, faults and process in one model, joined by id |
| Variable-length paths (`TRACES_TO*1..8`, `CALLS*1..12`) | following trace chains from code through design and spec to requirements; transitive call reach |
| `shortestPath` | data flow between variables, over SPARK's `FLOWS_TO` |
| `EXISTS { }` subqueries | conditions such as "this code traces to a security requirement" inside other patterns |
| Vector index with a filter (`SEARCH ... IN (VECTOR INDEX ... WHERE ...)`) | search by meaning over summaries and document text (384-dimension embeddings, cosine), then traversal in the same query |
| Full-text index (`SEARCH ... IN (FULLTEXT INDEX ...)`) | search by words over the same text |
| Uniqueness constraints, one per label | fast lookups by id, and a guarantee that the load joined every layer correctly |
| Read-only opening | the agent and the command line can query the evidence but never alter it |
| Relate.Net, the .NET binding | all of the above from C#, in-process, on Windows, Linux and macOS |

## How it's built

```
Ada sources ──ada-astgen──> JSON AST ──ada-graph──> code graph ──┐
PDF and LaTeX documents ──adatrace extract-spec──> trace graph ──┤
adatrace generate ──> synthetic process layer ───────────────────┼──adatrace build──> Relate store ──> tools ──> CLI, demo, MCP server
GPT-5.5 ──adatrace summarize──> code summaries ──────────────────┤
bge-small (local) ──adatrace embed──> embeddings ────────────────┘
```

Everything in `data/tokeneer/generated/` is committed, so a judge's machine only runs the last step. The
pipeline steps regenerate it (`dotnet run --project src/AdaTrace.Cli -- help` lists them); only `summarize`
needs an API key.

| Part | What it does |
|---|---|
| `ada-astgen/` | parses Ada and SPARK with tree-sitter-ada into a versioned JSON AST ([ast-v1](docs/schema/ast-v1.md)); no Ada toolchain |
| `ada-graph/` | turns the AST into a typed property graph: calls, state, SPARK data flow ([graph-v1](docs/schema/graph-v1.md)) |
| `src/AdaTrace.Spec` | reads the requirement, test and fault PDFs and the LaTeX spec and design into the trace graph ([trace-v1](docs/schema/trace-v1.md)) |
| `src/AdaTrace.Generate` | the synthetic process layer and its planted defects ([process-v1](docs/schema/process-v1.md)) |
| `src/AdaTrace.Summaries`, `src/AdaTrace.Search` | AI summaries of code ([summaries-v1](docs/schema/summaries-v1.md)); local embeddings ([embeddings-v1](docs/schema/embeddings-v1.md)) |
| `src/AdaTrace.Store` | builds and opens the Relate store ([docs/store.md](docs/store.md)) |
| `src/AdaTrace.Tools` | the questions, as Cypher; their text and JSON forms; the demo ([docs/tools.md](docs/tools.md)) |
| `src/AdaTrace.Cli`, `src/AdaTrace.Mcp` | the `adatrace` command line and the `adatrace-mcp` server |

**Evidence rule.** Verdicts come only from graph links: trace comments, tests, reviews, commits and tools. AI
summaries and search scores help find things, and no tool decides anything from them.

## Products, tools and AI used

- **Relate** (embedded graph database), through **Relate.Net 1.5.0**: the capabilities in the table above.
  Relate.Net is not yet published for all platforms on nuget.org
  ([relatedb/relate#1176](https://github.com/relatedb/relate/issues/1176)), so the repo carries the official
  v1.5.0 package in a local feed (`packages/`, checksum in its README).
- **Third-party tools and libraries**: .NET 10; tree-sitter-ada (Ada grammar) through TreeSitter.DotNet; PdfPig
  (PDF text); ONNX Runtime and Microsoft.ML.Tokenizers (running the embedding model); the MCP C# SDK
  (ModelContextProtocol) and Microsoft.Extensions.Hosting (the MCP server); JsonSchema.Net; xUnit. Versions are
  pinned in [docs/TOOLCHAIN.md](docs/TOOLCHAIN.md).
- **AI models in the product**:
  - **bge-small-en-v1.5** (BAAI, MIT licence), run locally with ONNX Runtime and committed in `models/`: the
    embeddings for search by meaning. Needs no network.
  - **OpenAI GPT-5.5**: one-paragraph summaries of the 680 packages and subprograms, made once and committed
    (`summaries.json`), so running AdaTrace needs no API key. They help search, never verdicts.
  - **Any MCP client** (e.g. Claude Code) can act as the agent over `adatrace-mcp`; it's optional.
- **AI tools used to build it**: **Claude Code** (Anthropic's Claude Opus models) wrote most of the code, tests and
  documentation, working to the author's design, decisions and review. The demo video's narration is the author's
  own voice, cloned with ElevenLabs.

Third-party material and its licences: [NOTICE](NOTICE).

## Next: drift over time

Code and documents drift apart, and today AdaTrace sees whether a link exists, not whether it is still current.
The model is ready for the missing dimension, time. This is future work, not built:

- **Real version history.** Load the git log, with documents versioned beside the code, so every link has dates
  on both ends. Then the graph can flag *suspect links*: a requirement or design unit changed after the code that
  traces to it was last touched, or code changed after the tests that verify it last ran.
- **Merges as evidence.** `Merge → INCLUDES → Commit` and `Merge → APPROVED_BY → Person` make approvals and CI
  results part of the graph, so the review checks run on real approvals.
- **Root causes.** A broken trace link can be pinned to the commit that broke it, such as the rename behind 19 of
  Tokeneer's broken links.
- **Evidence as of a version.** "Was the evidence complete at release 1.2?" is the question an audit asks.

## Limits

- The process layer (commits, reviews, tools, test runs, two problem reports) is synthetic; the rest is
  Tokeneer's real code and documents. Real projects would load their own version control, review and test
  records into the same model.
- Module classification and trace gaps are computed first cuts for an evaluator to review, not certification
  verdicts.
- Text extracted from PDFs is checked against the documents by tests, but documents in other formats need their
  own readers.
