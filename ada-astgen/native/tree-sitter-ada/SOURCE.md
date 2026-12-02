# Vendored tree-sitter-ada

Generated parser sources copied verbatim from upstream. Do not edit by hand; to upgrade, replace
the files from a new pinned commit, update this file and `docs/TOOLCHAIN.md`, and re-run
`tools/parse-stats` over the fixtures.

| Item | Value |
| --- | --- |
| Upstream | https://github.com/briot/tree-sitter-ada |
| Commit | `b1d2035a83c43c0c66bf249ef8188ddfd12b9ca0` (package version 0.9.2, 2026-10-28) |
| License | MIT (`LICENSE.txt`) |
| Language ABI | 14 (`LANGUAGE_VERSION` in `parser.c`) |
| External scanner | none (`src/scanner.c` does not exist upstream) |
| Entry point | `const TSLanguage *tree_sitter_ada(void)` |

Compiled libraries for every supported OS are committed in `../prebuilt/` (see docs/TOOLCHAIN.md).

SHA-256 of the vendored files (checked by `../build_native.py` before compiling):

```
711e60841eaa578c1df0f45d1c4c9cfaa28c78233138dfd8e6ddfb5f2fd08285  parser.c
b29c1c9fb7cc82f58c84b376df1297d6e2737a1d655fd356db0859e3c29c2fea  tree_sitter/alloc.h
5bdf6ed1a78e3409fd443e085ca967a64c188a5d082aaf7f819bccd53a471c94  tree_sitter/array.h
180b893c8734778fd32f372dfbc27bd6ad1cd2221f26150b31256ff6716320d2  tree_sitter/parser.h
fe14078c9a1279acd694236a198b4ca72fa9acefb4248822fef1bc09336a6a30  node-types.json
```
