# process-v1

`<project>/generated/process.json`, written by `adatrace generate`: the process layer that Tokeneer's public
release doesn't include (who wrote and reviewed what, when, and with which tools), generated from a seed.
Every node is **synthetic** (`synthetic: true`) and joins the real code graph (graph-v1) and trace graph
(trace-v1) through their node ids. `ground-truth.md` beside it lists the planted defects.

What is real and what isn't:

| Real (Tokeneer) | Synthetic (this file) |
|---|---|
| Code, call graph, SPARK data flow | People, commits and what they modify |
| Requirements (SRS scenarios, Protection Profile SFRs) | Reviews, who performed them, when they closed |
| Formal spec and design, trace links | Test tools and whether they're qualified |
| 33 system tests, fault log (faults 1-54) | One test run per system test; problem reports S1, S2 |

## Nodes

| Label | Id | Properties |
|---|---|---|
| `Person` | `person:<first.last>` | `name`, `role` (developer, reviewer, tester) |
| `Commit` | `commit:<sha>` | `sha`, `date`, `message` |
| `Review` | `review:R-<n>` | `closedAt`, `outcome` |
| `Tool` | `tool:<name>-<version>` | `name`, `version`, `qualified` |
| `TestRun` | `run:<test id>` | `date`, `verdict` |
| `ProblemReport` | `fault:S<n>` | `number`, `title`, `text`, `status`, `raised` |

All carry `synthetic: true`. Dates are `yyyy-MM-dd`, in 2003-2004 like the project itself. The people are
invented.

## Edges

| Type | From → To |
|---|---|
| `AUTHORED` | Person → Commit |
| `MODIFIES` | Commit → Subprogram (code graph) |
| `PERFORMED` | Person → Review, Person → TestRun |
| `REVIEWED` | Review → Package (code graph) |
| `RUN_OF` | TestRun → SystemTest (trace graph) |
| `PRODUCED_BY` | TestRun → Tool |
| `MENTIONS` | ProblemReport → Subprogram |

## Generation

`src/AdaTrace.Generate`, seed 42 by default, deterministic (`System.Random` with a seed). Each package with
subprograms gets an owner, one to three commits touching some of its subprograms, and one review closing a few
days after its last commit. Normal data is free of the planted kinds by construction: reviewers never commit,
reviews close after the package's last change, and test runs use the qualified harness. Then each defect is
planted once:

| Kind | Planted | Question it answers |
|---|---|---|
| `commit-impact` | A commit to three subprograms of one package whose trace chains reach 2 requirements and 5 system tests | What does this change affect, and which tests must be rerun? |
| `stale-review` | A commit after a package's review closed | Does every review still cover the code it approved? |
| `self-review` | An SFR-enforcing package reviewed by its own author | Were reviews of security-enforcing code independent? |
| `unqualified-tool` | One passing test result produced by an unqualified harness version | Is every piece of evidence produced by a qualified tool? |
| `near-duplicate-reports` | S1 and S2 restate real fault 15; only S2 is linked to code | Has this problem been seen before, and where? |

"SFR-enforcing" is Common Criteria's term (ADV_TDS) for code that enforces a security functional requirement;
here a package is SFR-enforcing when one of its subprograms traces to an SFR. In DO-178C terms these questions
are change impact analysis, review currency, independence for higher levels, and tool qualification.

The `planted` array holds each defect's expected answer as id sets; ground-truth.md is the same in prose.
`ProcessTests` finds every defect by brute force over the JSON, independently of the generator, for four
seeds, and must find exactly the planted ones.

```
dotnet run --project src/AdaTrace.Cli -- generate --project data/tokeneer [--seed n]
```
