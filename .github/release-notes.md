**AdaTrace: certification evidence as one graph, shown on Ada software.** Self-contained command-line tools: no
.NET SDK, database server, API key or Ada compiler needed. Each archive holds `adatrace` (the command-line tool),
`adatrace-mcp` (the MCP server) and the committed Relate store for Tokeneer.

| Run on | Download |
|---|---|
| Windows x64 | `adatrace-win-x64.zip` |
| Linux x64 | `adatrace-linux-x64.tar.gz` |
| macOS (Apple Silicon) | `adatrace-osx-arm64.tar.gz` |

Unpack it, then run from the `adatrace` folder (the tools find `data/tokeneer` there):

```sh
cd adatrace
./adatrace demo            # Windows: .\adatrace demo
./adatrace help            # every question you can ask
./adatrace cypher "MATCH (s:Subprogram)<-[:CALLS]-(c) RETURN s.id, count(DISTINCT c) AS callers ORDER BY callers DESC LIMIT 10"
```

The demo ends with `Result: 5 of 5 planted defects found exactly`. The tools aren't code-signed: on Windows choose
**More info → Run anyway** if asked; on macOS run `xattr -dr com.apple.quarantine .` in the folder first.
