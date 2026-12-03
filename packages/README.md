# Local package feed

`nuget.config` maps `Relate.Net` to this folder and nothing else to it.

| Package | Source | sha256 |
|---|---|---|
| `Relate.Net.1.5.0.nupkg` | [relatedb/relate release v1.5.0](https://github.com/relatedb/relate/releases/tag/v1.5.0), asset `Relate.Net.1.5.0.nupkg` | `cb055f1a3b2a42485eb15cb93f3bc21c5e28002218853506d0ce6b450c51bd47` |

Why it is committed: nuget.org has only `Relate.Net 1.0.0-preview.1`, which ships the Windows library alone.
The 1.5.0 release package has native libraries for win-x64, linux-x64, linux-arm64, osx-x64 and osx-arm64.
Publishing it to nuget.org is requested in [relatedb/relate#1176](https://github.com/relatedb/relate/issues/1176);
once it is there, this folder and the mapping in `nuget.config` go away.

The lock files (`packages.lock.json`) record the package's content hash, and CI restores in locked mode, so a
different file under the same name fails the build.
