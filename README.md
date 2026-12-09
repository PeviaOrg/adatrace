# AdaTrace

**Certification evidence as one graph, shown on Ada software.** AdaTrace loads a real high-assurance system's code,
requirements, formal specification, design, tests, fault log and development history into one
[Relate](https://github.com/relatedb/relate) graph, and answers the questions certification turns on, such as
*"what does this change affect?"*, *"is this evidence still valid?"* and *"have we seen this problem before?"*,
by following relationships. Every answer can be checked: it is a path through the graph, not an opinion.

Built for the [Relate by Neo4j Hackathon](https://relate.devpost.com/). Licence: Apache-2.0.
**[Watch the 2-minute demo](https://youtu.be/zDWLuHhTiOg).**

## The problem

The Ada language, and its formally provable subset SPARK, is used where software failure costs lives: in military
and avionics systems, medical devices, rail and space. There, quality has to be *shown*, not claimed or assumed.
Standards such as Common Criteria (security), DO-178C (avionics) and IEC 62304 (medical device software) require
**traceability**: every requirement linked to the design and code that implement it and the tests that verify it,
and every change, review and test result accounted for.

That evidence lives in separate places: requirement documents, design specs, source comments, test reports, a fault
log, the version history, review records. Engineers and evaluators must connect it by hand, in spreadsheets, after
every change. It is slow and error-prone, and the errors that matter most are the quiet ones: a review that no
longer covers the code it approved, a test result produced by an unqualified tool, a "new" problem report that is
an old fault in other words.

**Who it's for:** the certification lead or evaluator who has to answer for the evidence, and the engineers who
change the code and need to know what their change touches.

**Ada is the example, not a requirement.** AdaTrace shows how formal specifications, design, requirements, tests
and process records connect to code, and what that makes checkable. None of that depends on the language. Only
the front end that reads the code (`ada-astgen` and `ada-graph`) is Ada-specific. Every other layer is the same
for any language whose code maps to modules, functions, variables and calls: the trace chain, the evidence
questions, the tools, the search by meaning and the evidence rule. [Other languages](#other-languages) says what
another language would need.

## Why a graph

Every certification question is a question about **connections**, so it is a path through a graph:

| Question | The path that answers it |
|---|---|
| What can this commit affect, and which tests must be rerun? | `Commit → MODIFIES → Subprogram → TRACES_TO* → Requirement`, and `SystemTest → VERIFIES →` any unit on that chain |
| Does every review still cover the code it approved? | `Review → REVIEWED → Package → CONTAINS → Subprogram ← MODIFIES ← Commit`, with the commit later than the review |
| Was the review independent? | the same pattern, where the reviewer `AUTHORED` one of those commits |
| Is the verification evidence sound? | `TestRun → PRODUCED_BY → Tool {qualified: false}`, then on to the requirements the test supports |
| Have we seen this problem before? | search reports by meaning, then `ProblemReport → MENTIONS → Subprogram ← MENTIONS ← ProblemReport` |
| Which modules enforce security, which support it? | `Package → CONTAINS → Subprogram → TRACES_TO* → Requirement {kind: 'sfr'}`, then `CALLS*` from that code |
| Can this input influence that state? | `shortestPath` over `FLOWS_TO`, from SPARK's own data-flow contracts |

In documents, each of these is a manual cross-referencing job. In the graph, each is one query.

The problem-report question shows the difference best. A new report says *"Station misbehaves when a user pulls
the card out after being refused entry."* Search by meaning finds a similar recent report, but not real
**fault 15**, the original occurrence, because fault 15's title is just a subprogram name
(`Error in UserEntry.FailedAccessTokenRemoved`): by meaning alone it ranks only about 6th of 55. The graph gets
there in one hop, because both reports mention the same code. **Search proposes, relationships prove.**

## Try it

**No keys, accounts, database server or network needed**, either way.

### Download and run (nothing to install)

From the [latest release](https://github.com/PeviaOrg/adatrace/releases/latest), take the archive for your
machine: `adatrace-win-x64.zip` (Windows x64), `adatrace-linux-x64.tar.gz` (Linux x64) or
`adatrace-osx-arm64.tar.gz` (macOS, Apple Silicon). Each is self-contained: the `adatrace` tool, the `adatrace-mcp`
server, the search model and the committed Relate store. Unpack it and run from the `adatrace` folder:

```sh
cd adatrace
./adatrace demo            # on Windows: .\adatrace demo
./adatrace help
```

The tools aren't code-signed. On Windows choose **More info → Run anyway** if asked; on macOS, run
`xattr -dr com.apple.quarantine .` in the folder first. Every `dotnet run --project src/AdaTrace.Cli -- <command>`
below is `./adatrace <command>` in the download. To use the MCP server from the download, point your MCP client at
`adatrace-mcp` in that folder, with the arguments `--project <that folder>/data/tokeneer`.

### Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.403 or a later 10.0.4xx;
`global.json` pins it) and git. Nothing else: no database server, no API key, no AI client, no Ada compiler.
It runs as command-line tools on Windows (x64), Linux and macOS; CI checks all three on every commit.

```sh
git clone https://github.com/PeviaOrg/adatrace.git
cd adatrace
dotnet run --project src/AdaTrace.Cli -- demo
```

The first run compiles the project (takes about a minute), then opens the committed Relate store,
`data/tokeneer/store.cl`. The demo then asks the question behind each of five defects planted in the data, prints
the graph path and the answer, checks the answer against the ground truth, and shows what the same queries find in
the real data. It ends with `Result: 5 of 5 planted defects found exactly` (and exits with 0).

Then ask your own questions. Each one is a command (`help` lists them):

```sh
dotnet run --project src/AdaTrace.Cli -- trace-requirement req:FDP_RIP.2.1
dotnet run --project src/AdaTrace.Cli -- impact-of-commit 3961021
dotnet run --project src/AdaTrace.Cli -- review-integrity
dotnet run --project src/AdaTrace.Cli -- similar-reports "card removed after access was denied"
dotnet run --project src/AdaTrace.Cli -- trace-gaps
dotnet run --project src/AdaTrace.Cli -- help
```

Add `--json` to any command for machine-readable output. To check everything yourself: `dotnet test` (317 tests,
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

AdaTrace is also provided as an MCP server, `adatrace-mcp`, so an AI agent can answer questions in plain words
using the same tools. Open the repo in [Claude Code](https://claude.com/claude-code) and approve the `adatrace`
server (`.mcp.json` sets it up), then ask, for example: *"Is the evidence for FDP_RIP.2.1 sound?"* or *"A user
reports the station misbehaves when someone pulls their card out after being refused entry. Have we seen this
before?"* Any other MCP client works too; see [docs/tools.md](docs/tools.md). The agent is a convenience: its
answers come from the same graph queries as the commands above.

## What's in the graph

The subject is **Tokeneer ID Station**, a biometric access-control system that the US National Security Agency
commissioned as a demonstration of high-assurance development. It was written in SPARK Ada to Common Criteria
EAL5 and published with its full documentation, which makes it one of very few high-assurance systems whose
complete evidence is public.

To learn about Tokeneer:

- [Tokeneer Overview and Reader's Guide](data/tokeneer/docs/Tokeneer_Overview.pdf) (in this repo): what the
  system does, how it was developed, and a guide to its documents. Start here.
- [Engineering the Tokeneer Enclave Protection Software](https://web.archive.org/web/20220901032250/https://www.adacore.com/uploads/technical-papers/issse2006tokeneer_altran.pdf)
  (Barnes et al., ISSSE 2006): the developers' account of the project and its results.
- [Tokeneer Fully Verified with SPARK 2014](https://www.adacore.com/blog/tokeneer-fully-verified-with-spark-2014)
  (AdaCore blog): the translation to SPARK 2014 that AdaTrace parses.
- [The code](https://github.com/AdaCore/spark2014/tree/16b7cf02eee276da1502c5d3da690c68794f367d/testsuite/gnatprove/tests/tokeneer)
  in AdaCore's spark2014 repository, and [data/tokeneer](data/tokeneer/README.md) for exactly which files
  AdaTrace uses, where they come from, and their licences.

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
- **120 requirements that no code reaches** through the trace chain (of the 205 conditions and SFRs; the 12
  scenarios are not counted), mostly security requirements met by the environment rather than by the station's
  own code, such as cryptographic key management.
- **78 subprograms in security-enforcing packages with no trace link at all.**
- A first-cut Common Criteria module classification: **21 SFR-enforcing, 33 SFR-supporting and 9 non-interfering
  packages**, computed by traversal, for an evaluator to review.

## How Relate is used

**A graph of evidence is true at one point in time.** Scanning the code and documents builds the graph for one
set of changes. The next commit can make any link in it stale: a requirement is edited, a reviewed package
changes, a test is rerun with another tool. Evidence that isn't tied to the version it describes can't be trusted.

**So the database is checked in with the code it describes.** With Relate, the whole graph is one database file,
not a server. AdaTrace commits it to the repository next to the sources, so each commit carries the evidence graph
for exactly that commit:

- **Check out a version, query its evidence.** "Was the evidence complete at release 1.2?" becomes: check out
  release 1.2 and ask. Nothing has to be snapshotted, exported or restored.
- **Changes travel together.** A commit or pull request that changes the code also changes the graph, so they are
  reviewed and merged together, and every branch has its own graph.
- **The link is checked.** Every `File` node holds the SHA-256 of the source it was parsed from, and the store
  file has a sidecar, `store.cl.sha256`, with the hash of the data it was built from. A test fails the build if the committed store doesn't match
  the committed data, so no commit can carry evidence from another point in time.

The queries themselves would run on any Cypher database. A shared server, though, holds one current state for
everyone, and keeping copies of it in step with each version of the code is a separate job. Here the evidence for
a commit is part of that commit, which is what certification's configuration control asks for.

**Relate mode: single file.** The store is **`data/tokeneer/store.cl`** (34 MB). It is opened in-process through
Relate.Net, read-only, so no query can change the evidence. If its data changes, or the store can't be opened on
some machine, it is rebuilt from the committed data in about two seconds.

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
| Relate.Net, the .NET binding | all of the above from C#, in-process, on Windows (x64), Linux and macOS |

## How it's built

```
Ada sources ──ada-astgen──> JSON AST ──ada-graph──> code graph ──┐
PDF and LaTeX documents ──adatrace extract-spec──> trace graph ──┤
adatrace generate ──> synthetic process layer ───────────────────┼──adatrace build──> Relate store ──> tools ──> CLI, demo, MCP server
GPT-5.5 ──adatrace summarize──> code summaries ──────────────────┤
summaries + docs ──adatrace embed (bge-small)──> embeddings ─────┘
```

Everything in `data/tokeneer/generated/` and the store built from it are committed, so a judge's machine runs
none of these steps: it opens the store and runs the tools. The pipeline steps regenerate both
(`dotnet run --project src/AdaTrace.Cli -- help` lists them); only `summarize` needs an API key (OpenAI, in the
`OPENAI_API_KEY` environment variable).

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

## How AI is used

Requirements are written in domain prose about doors, alarms and tokens, and code has names like
`Door.UpdateDoorAlarm`. Many requirements have no trace tag to the code that implements them. AI bridges that
gap so you can *find* candidate code by meaning. It never decides whether evidence is sound.

| Part | When it runs | Needs | What it does |
|---|---|---|---|
| **GPT-5.5 summaries** (`adatrace summarize`) | once, at build time; the result is committed | an OpenAI API key in `OPENAI_API_KEY` | a short summary, in domain terms, of each of the 680 packages and subprograms |
| **bge-small-en-v1.5 embeddings** (`adatrace embed`, and at query time) | at build time for the graph; at query time for your question | nothing: a local ONNX model (int8, 384 dimensions), committed in `models/` and hash-checked when it loads | turns text into vectors for Relate's vector index |
| **An MCP agent** (e.g. Claude Code) | when you ask in plain words | your own AI client | calls the same tools as the command line; optional |

**The graph feeds the AI.** Each summary prompt is built from the code graph: the unit's source lines, comments,
SPARK contracts, callers, callees and the package state it reads and writes. A fixed system prompt adds a
glossary of Tokeneer's own terms. Each summary records its model, date and a hash of everything sent, so only
changed code is summarized again. In the store, `aiSummary` is kept apart from `doc` (the source comments).

**The AI feeds the graph.** 1,268 nodes carry an embedding in one vector index, filtered by label: code through
its summary; requirements, spec and design units, system tests and problem reports through their own text. A
single Cypher query can search by meaning and then traverse from the hits. `similar_reports`, for example, finds
problem reports like yours, follows `MENTIONS` to the code and design they name, and then follows those back to
other reports.

```sh
dotnet run --project src/AdaTrace.Cli -- search "the door alarm sounds when the door is left open too long" --label Subprogram --top 3
#   0.867  Subprogram    sub:Door.UpdateDoorAlarm()  This checks whether the door is open while the latch is l...
#   0.865  Subprogram    sub:Door.Failure()  On a critical door or latch fault, this forces the door-r...
#   0.853  Subprogram    sub:Door.Poll(Boolean)  Polls the physical door interface to update TIS's stored ...
```

**Why summaries rather than comments, and why this model: measured.** For the 85 Tokeneer requirements whose
implementing code is known from trace links, the right subprogram was in the top 10 for 35% of requirements
with bge-small over the summaries, 28% with all-MiniLM-L6-v2 over the summaries, and 22% with bge-small over the
source comments alone ([models/bge-small-en-v1.5](models/bge-small-en-v1.5/README.md)).

**Evidence rule.** A 35% top-10 hit rate is good enough for finding candidates and not good enough for deciding
anything. Verdicts come only from graph links: trace comments, tests, reviews, commits and tools. Only `search`
and `similar_reports` use the vector index, and both return candidates to confirm in the graph. The verdict tools
(`trace_requirement`, `trace_gaps`, `impact_of_commit`, `review_integrity`, `unqualified_evidence`,
`classify_packages`, `data_flow`) are graph traversal only and read no AI text.

## Products, tools and AI used

- **Relate** (embedded graph database), through **Relate.Net 1.5.0**: the capabilities in the table above.
  Relate.Net is not yet published for all platforms on nuget.org
  ([relatedb/relate#1176](https://github.com/relatedb/relate/issues/1176)), so the repo carries the official
  v1.5.0 package in a local feed (`packages/`, checksum in its README).
- **Third-party tools and libraries**: .NET 10; tree-sitter-ada (Ada grammar) through TreeSitter.DotNet; PdfPig
  (PDF text); ONNX Runtime and Microsoft.ML.Tokenizers (running the embedding model); the MCP C# SDK
  (ModelContextProtocol) and Microsoft.Extensions.Hosting (the MCP server); JsonSchema.Net; xUnit. Versions are
  pinned in [docs/TOOLCHAIN.md](docs/TOOLCHAIN.md).
- **AI models in the product** (details in [How AI is used](#how-ai-is-used)): **bge-small-en-v1.5** (BAAI, MIT
  licence), run locally for embeddings; **OpenAI GPT-5.5** for the code summaries, made once and committed
  (`summaries.json`), so running AdaTrace needs no API key; and optionally any MCP client (e.g. Claude Code) as
  the agent.
- **AI tools used to build it**: **Claude Code** (Anthropic's Claude Opus models) wrote most of the code, tests and
  documentation, working to the author's design, decisions and review. The demo video's narration is the author's
  own voice, cloned with ElevenLabs.

Third-party material and its licences: [NOTICE](NOTICE).

## Other languages

Only the code front end is Ada-specific. A C, C++, Rust or Java project would need its own parser that writes the
same [graph-v1](docs/schema/graph-v1.md) format and reads its own trace-tag convention.
[graph-extractors](https://github.com/peter-villadsen/graph-extractors), by the same author, does this extraction
for C# (with Roslyn) and Python (with its `ast` module): functions, classes, parameters and calls, plus field reads
and writes for C#. It writes its own Neo4j schema, so it would need a mapping to graph-v1.

The one question that leans on SPARK is data flow: `FLOWS_TO` comes from SPARK's proved `Depends` contracts.
Without such contracts, data flow would have to come from analysing the code itself.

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
- Calls are resolved from syntax alone, without type information: 1,528 call sites get a `CALLS` edge, and 253
  get none, mostly calls into the Ada runtime library, which isn't in the input
  ([code-coverage.md](data/tokeneer/generated/code-coverage.md)). A call is never guessed.
- Module classification and trace gaps are computed first cuts for an evaluator to review, not certification
  verdicts.
- Text extracted from PDFs is checked against the documents by tests, but documents in other formats need their
  own readers.
