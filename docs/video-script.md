# Demo video script (at most 2:00)

About 250 words of narration at a calm pace. Everything on screen is real output; nothing is mocked up.

## Before recording

- Run `dotnet run --project src/AdaTrace.Cli -- demo` once, so compiling and the store build aren't on camera.
- Terminal: dark theme, font size 18 or more, about 110 columns wide, so nothing wraps.
- Claude Code: open the repo, approve the `adatrace` server, and try the question in shot 5 once, so the server is
  built and you know roughly what the answer looks like. Then start a fresh session for the recording.
- Record each shot separately and cut them together; trim waiting time.

## Shots

### 1. The problem (0:00 to 0:15)

**Screen:** the README title and "The problem" section, scrolling slowly.

**Say:** "Ada runs where software failure costs lives: military systems, avionics, medical devices. To certify
it, you must show that every requirement is implemented and tested, and that every change, review and test result
is accounted for. Today that's done by hand, across documents and spreadsheets."

### 2. Why a graph (0:15 to 0:30)

**Screen:** the "Why a graph" table in the README.

**Say:** "AdaTrace puts all of that evidence into one Relate graph: the real code, requirements, formal spec,
design, tests and fault log of Tokeneer, an NSA high-assurance system. Every certification question becomes a path
through that graph."

### 3. The demo: change impact and weak evidence (0:30 to 0:55)

**Screen:** run `dotnet run --project src/AdaTrace.Cli -- demo`. Stop at **[1/5] Commit impact**, then scroll
to **[4/5] Unqualified tool** and its `!` finding.

**Say:** "Which requirements does this commit touch, and which tests must be rerun? The graph follows the commit
to the code, up the trace chain to two requirements, and back down to five system tests. And here: one test result
was produced by an unqualified tool. Ask about any requirement that test supports, and the weakness shows up."

### 4. The demo: search proposes, the graph proves (0:55 to 1:20)

**Screen:** scroll to **[5/5] Near-duplicate problem reports**: the S2 result, the "ranks about 6th" line, then
the final **Result: 5 of 5 planted defects found exactly**.

**Say:** "A new problem report comes in. Search by meaning finds a similar report, but not the original fault:
its title is just a function name, so it ranks sixth. The graph finds it in one hop, because both reports mention
the same code. The data has five planted defects, and the graph finds every one, exactly."

### 5. Ask in plain words (1:20 to 1:45)

**Screen:** Claude Code in the repo. Type: *"A user reports the station misbehaves when someone pulls their card out
after being refused entry. Have we seen this before?"* Show the `similar_reports` tool call and the answer naming
fault 15.

**Say:** "AdaTrace is also an MCP server, so an AI agent can ask the same questions in plain words. The agent
only chooses the query. The answer comes from the graph."

### 6. Try it (1:45 to 2:00)

**Screen:** the README "Try it" section: `git clone` and the one `demo` command.

**Say:** "All it needs is the .NET SDK: no database server, no API key. Clone it, run one command, and check every
answer yourself."

## If time runs over

Cut shot 2 down to its first sentence, then shorten shot 5 to the answer alone. Keep shots 3, 4 and 6: they carry
the points the judging weighs most (Relate's relationships doing the work, the project working end to end, and how
easy it is to run).
