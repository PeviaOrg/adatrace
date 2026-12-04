# Demo video (1:58)

The submitted demo video: nine narrated frames, 1920×1080. Every frame shows real output, nothing mocked up:

- The terminal frames show `adatrace demo` output as printed. Where lines were left out to fit, the frame says so.
- The agent frame is a real Claude Code session with the `adatrace-mcp` server (the prompt is shown as typed).

The narration is synthesised with ElevenLabs; subtitles come from its word timings. Below is the narration as
spoken. Abbreviations are spelled out for the voice, so "N S A" is shown as NSA and "dot net" as .NET in the
subtitles.

| Time | Frame | Shows | Narration |
|---|---|---|---|
| 0:00 | The problem | AdaTrace title; Ada's domains (military systems, avionics, medical devices, rail and space); the six kinds of evidence, linked by hand | Ada runs where software failure costs lives: military systems, avionics, medical devices. Certifying it means showing that every requirement is implemented and tested, and that every change, review and test result is accounted for. Today, that evidence is linked by hand. And it drifts. |
| 0:20 | Why a graph | The graph model: 12 node types and the relationships between them, real and synthetic layers, 2,815 nodes and 8,817 relationships | AdaTrace puts all of that evidence into one Relate graph, so every certification question becomes a path through it. |
| 0:28 | The data you query | Real: Tokeneer's code, requirements, spec and design, tests, faults and trace links, with counts. Synthetic: the development history, and where the five defects are planted (commit 3961021, reviews R-010 and R-038, the test run of ST.UserEntry.10 by an unqualified harness, reports S1 and S2). Where it all is in the repo, and the ground truth | The data is Tokeneer, a high-assurance system built for the NSA. Its code, requirements, design, tests and fault log are all real. Its development history was never published, so we generated one, and planted five defects in it: in a commit, two reviews, a test run, and two problem reports. The answers are in the repo. |
| 0:50 | Change impact | Demo step 1: commit 3961021 → 3 subprograms → 2 requirements → 5 system tests to rerun | Which requirements does this commit touch, and which tests must be rerun? The graph follows the commit to the code, up the trace chain to two requirements, and back down to five system tests. |
| 1:02 | Unsound evidence | Demo step 4: the run produced by TIS test harness 1.3, the requirements it supports, and the finding as it appears in a requirement's trace | Is the evidence sound? One test result was produced by a tool that is not qualified, and the graph shows every requirement that result was meant to support. |
| 1:12 | A problem seen before | Demo step 5: S2 found by meaning, fault 15 through the code both mention; by meaning alone fault 15 ranks 6th | Have we seen this problem before? Search by meaning finds a similar report, but ranks the original fault only sixth: its title is just a function name. The graph reaches it in one hop, because both reports mention the same code. |
| 1:26 | Result | "5 of 5 planted defects found exactly"; 81 broken trace links and 120 requirements without code in the real data | Five defects were planted in the data, and the graph finds every one, exactly. In the real documents, it finds eighty-one broken trace links. |
| 1:35 | Ask in plain words | Claude Code with the adatrace MCP server: the field report as asked, the `similar_reports` call, and the answer naming real fault 15 | AdaTrace is also an MCP server, so an AI agent can ask in plain words. The agent picks the query. The answer comes from the graph. |
| 1:45 | Try it | `git clone`, `cd`, `dotnet run --project src/AdaTrace.Cli -- demo`; only the .NET SDK, no database server, no API key | All it needs is the .NET SDK: no database server, no API key. Clone it, run one command, and check every answer yourself. |

To see the same output yourself, run `dotnet run --project src/AdaTrace.Cli -- demo` (README, "Try it").
