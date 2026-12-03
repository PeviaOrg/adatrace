# Toolchain

Every tool and dependency is pinned to an exact version. No ranges, no `latest`. To bump one, change
it here and in the file named in the "Pinned in" column in the same commit, then run the full build.

As of 2026-11-17.

## ada-astgen and tools (C#)

| Component | Version | Pinned in | Notes |
| --- | --- | --- | --- |
| .NET SDK | 10.0.403 minimum | `global.json` | `rollForward: latestFeature`, so any newer 10.0.x SDK builds it, on evaluators' machines and in CI (setup-dotnet then resolves the newest 10.0 SDK on the runner, e.g. 10.0.404). Everything the SDK would otherwise choose by its own version is pinned instead: ILLink and the release runtime (below). Target `net10.0`, C# 14 |
| Test runner | Microsoft.Testing.Platform | `global.json` (`test.runner`) | Required by xunit v3 under the .NET 10 `dotnet test` |
| TreeSitter.DotNet | 1.3.0 | `Directory.Packages.props` | MIT. Ships the tree-sitter core and 30 grammars, **but no Ada** |
| tree-sitter (core) | 0.26.3 | indirectly, via TreeSitter.DotNet 1.3.0 | Bundled native `tree-sitter` library at commit `cd4b6e2`; accepts language ABI 13–15 |
| xunit.v3 | 4.0.3 | `Directory.Packages.props` | |
| JsonSchema.Net | 9.6.0 | `Directory.Packages.props` | MIT. Validates ada-astgen output against `docs/schema` (tests, Debug builds). Pulls JsonPointer.Net 7.0.4 (lock file) |
| PdfPig | 0.1.16 | `Directory.Packages.props` | Apache-2.0, pure .NET, no dependencies on net8.0+. Reads the Tokeneer PDFs (requirements, tests, fault log) in `src/AdaTrace.Spec` |
| Relate.Net | 1.5.0 | `Directory.Packages.props`; local feed `packages/` (`nuget.config`) | Apache-2.0. The embedded graph database (`src/AdaTrace.Store`). From the relatedb/relate v1.5.0 release, sha256 in `packages/README.md`: nuget.org has only a Windows-only preview ([relatedb/relate#1176](https://github.com/relatedb/relate/issues/1176)). Native libraries for win-x64, linux-x64/arm64, osx-x64/arm64 |
| ModelContextProtocol | 2.4.0 | `Directory.Packages.props` | Apache-2.0. The official MCP C# SDK: the stdio server `src/AdaTrace.Mcp` and the client in its end-to-end test |
| Microsoft.Extensions.Hosting | 10.0.14 | `Directory.Packages.props` | MIT. Host for the MCP server; the version ModelContextProtocol 2.4.0 builds against |
| Microsoft.ML.OnnxRuntime | 1.32.0 | `Directory.Packages.props` | MIT. Runs the embedding model on the CPU (`src/AdaTrace.Search`). Native libraries for win-x64/arm64, linux-x64/arm64 and osx-arm64; none for Intel macOS, where search is unavailable |
| Microsoft.ML.Tokenizers | 3.0.0 | `Directory.Packages.props` | MIT. WordPiece tokenizer for the embedding model |
| Embedding model | bge-small-en-v1.5 int8 | `models/bge-small-en-v1.5` (committed, sha256 checked on load) | MIT. Revisions and hashes in its README; output format `docs/schema/embeddings-v1.md` |
| Summary model | `gpt-5.5` | `src/AdaTrace.Cli/Program.cs` (`DefaultModel`) | OpenAI Chat Completions over plain HTTP, no SDK package. Used only by `adatrace summarize`, never by builds or tests: its output is committed (`docs/schema/summaries-v1.md`) and each summary records the model that wrote it |
| Microsoft.NET.ILLink.Tasks | 10.0.14 | `ada-astgen/src/AdaAstgen/AdaAstgen.csproj` (`KnownILLinkPack` update) | Added by the SDK because ada-astgen sets `PublishTrimmed`. Without the pin it follows the SDK patch level (10.0.403 → 10.0.14, 10.0.404 → 10.0.15) and breaks the locked restore |
| .NET runtime in the release | 10.0.14 | `ada-astgen/src/AdaAstgen/AdaAstgen.csproj` (`RuntimeFrameworkVersion`) | Bundled into the self-contained executables, so the release doesn't depend on which SDK built it |
| NuGet transitive deps | locked | `**/packages.lock.json` | CI restores with `--locked-mode`. ada-astgen and AdaAstgen.Parsing declare all six release RIDs (`AdaReleaseRuntimeIdentifiers` in `Directory.Build.props`), so one lock file serves every `dotnet publish -r <rid>` |

## Native tree-sitter-ada grammar

| Component | Version | Pinned in | Notes |
| --- | --- | --- | --- |
| tree-sitter-ada | commit `b1d2035a83c43c0c66bf249ef8188ddfd12b9ca0` (0.9.2) | vendored in `ada-astgen/native/tree-sitter-ada/`, SHA-256 in `SOURCE.md` and `build_native.py` | MIT; generated `parser.c`, ABI 14, no external scanner |
| zig (C compiler) | 0.15.2 | `ada-astgen/native/requirements.txt` (`ziglang` on PyPI) | Cross-compiles all targets from any host; invoked as `python -m ziglang cc` |
| Python (build script only) | 3.13.17 in CI | `.github/workflows/ci.yml` | `build_native.py` uses the standard library only |

**The compiled libraries are committed** under `ada-astgen/native/prebuilt/runtimes/<rid>/native/`
for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` (glibc ≥ 2.28), `osx-x64` and `osx-arm64`.
A fresh clone therefore builds and runs with **only the .NET SDK**: no Python, no C compiler.
They are reproducible: `build_native.py` compiles from relative paths, sets a fixed Mach-O install
name and zeroes the PE link timestamps that zig cannot suppress. The CI job
`prebuilt grammar is reproducible` rebuilds every RID on a clean Linux host and fails unless the
bytes match the committed files. Python and zig are needed only to change the grammar.

## ada-astgen release

`dotnet publish ada-astgen/src/AdaAstgen -c Release -r <rid>` produces one self-contained, trimmed,
compressed executable (about 18 MB) that needs no .NET installation. The tree-sitter core and
grammar libraries are bundled and extracted on first run. RIDs: `win-x64`, `win-arm64`, `linux-x64`,
`linux-arm64`, `osx-x64`, `osx-arm64`. CI publishes each RID on its own OS and smoke-tests
`linux-x64` (bare `ubuntu:24.04` container), `osx-arm64` and `win-x64` with `tools/release-smoke.sh`.
A `v*` tag attaches all six to a GitHub Release.


## CI (GitHub Actions)

| Item | Version |
| --- | --- |
| Runners | `ubuntu-24.04`, `macos-15` (arm64), `windows-2025` |
| actions/checkout | v7.0.1 `3d3c42e5aac5ba805825da76410c181273ba90b1` |
| actions/setup-python | v7.1.0 `6d4fd22b20465ccc0f7354476588e8df7c9ca0e0` |
| actions/setup-dotnet | v6.1.0 `0f4a354dd5547a28c70b7853dbd95d5b67886e73` |
| actions/upload-artifact | v7.0.2 `cf430e030ddbb5b0abf93d22962f4752f3646cd9` |
| actions/download-artifact | v8.0.2 `9000827ccba6bdab643e8b6fd33ac0654aef8333` |
The test matrix deliberately installs no Python or C compiler, so it exercises the same path as an
evaluator's machine.

## Local setup

```sh
dotnet test --solution adatrace.slnx          # needs only a .NET 10 SDK (10.0.403 or newer)
dotnet test --project ada-astgen/tests/AdaAstgen.Tests -- --update-goldens   # rewrite golden files; review the diff
dotnet publish ada-astgen/src/AdaAstgen -c Release -r linux-x64              # single-file release for one RID

# Only when changing the grammar:
python -m pip install -r ada-astgen/native/requirements.txt   # zig 0.15.2
python ada-astgen/native/build_native.py --all                # rebuild all committed libraries
python ada-astgen/native/build_native.py --all --check        # what CI runs
```

## Not allowed

No Ada toolchain of any kind (GNAT, gprbuild, libadalang, Alire, GNATprove). Ada files are parser
input only.
