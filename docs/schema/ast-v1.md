# ada-astgen JSON AST, schema version 1

This is the contract between `ada-astgen` (C#) and `ada2cpg` (Scala). Machine-checkable forms are
[`ast-v1.schema.json`](ast-v1.schema.json) and [`manifest-v1.schema.json`](manifest-v1.schema.json)
(JSON Schema 2020-12). The CLI validates its own output against them in Debug builds, and the
test suite validates every fixture.

**Changing the contract** (renaming, removing or re-typing a field, changing the meaning of a
position or an id) bumps `schemaVersion`, adds `ast-v2.md` and new schema files, and updates
ada-astgen, ada2cpg and both sides' golden files in the same commit. ada2cpg rejects any
`schemaVersion` it doesn't know.

## Output layout

```
ada-astgen <input dir|file> -o <out dir> [--jobs N]

<out dir>/manifest.json            one per run
<out dir>/<path>.json              one per source file, e.g. sub/door.adb -> sub/door.adb.json
```

- With an input **directory**, every `.ads` and `.adb` file below it (recursively, extension
  case-insensitive) is parsed. `<path>` is relative to that directory.
- With an input **file**, `<path>` is its file name.
- `<path>` always uses `/` as the separator, on every OS.
- ada-astgen never deletes anything in `<out dir>`. Stale `.json` files from earlier runs can
  remain, so **consumers read the file list from `manifest.json`**, never by listing the directory.

Output is **deterministic**: the same input gives byte-identical files regardless of OS, `--jobs`
or run. There are no timestamps or absolute paths. Files are UTF-8 without BOM, with LF line endings.
Non-ASCII text is written as raw UTF-8 rather than `\u` escapes.

## Exit codes

| Code | Meaning |
| ---: | --- |
| 0 | All files parsed without ERROR or MISSING nodes |
| 1 | At least one ERROR or MISSING node. **All output is still written**, and each one is printed to stderr as `path:line:col: ...` |
| 2 | Usage error (bad arguments), or an I/O error (input missing or unreadable, output not writable) |

## Manifest (`manifest.json`)

```json
{
  "schemaVersion": 1,
  "tool": { "name": "ada-astgen", "version": "0.1.0" },
  "parser": {
    "treeSitter": "0.26.3",
    "treeSitterDotNet": "1.3.0",
    "grammar": "tree-sitter-ada",
    "grammarCommit": "b1d2035a83c43c0c66bf249ef8188ddfd12b9ca0",
    "grammarAbi": 14
  },
  "files": [
    { "path": "hello.adb", "ast": "hello.adb.json", "sha256": "…", "lineCount": 26,
      "nodeCount": 312, "errorCount": 0, "missingCount": 0 }
  ],
  "totals": { "files": 1, "filesWithErrors": 0, "errorCount": 0, "missingCount": 0 }
}
```

`files` is sorted by `path` using ordinal comparison. `errorCount` counts ERROR nodes and
`missingCount` counts MISSING nodes. `filesWithErrors` counts files with either kind.

## AST file (`<path>.json`)

```json
{
  "schemaVersion": 1,
  "path": "hello.adb",
  "encoding": "utf-8",
  "sha256": "…",
  "lineCount": 26,
  "nodeCount": 312,
  "errorCount": 0,
  "missingCount": 0,
  "root": { "id": "hello.adb:0-812:compilation", "kind": "compilation", … }
}
```

| Field | Meaning |
| --- | --- |
| `path` | As in the manifest |
| `encoding` | How the file was decoded: `utf-8`; `utf-8-bom` (a UTF-8 BOM was present and skipped); `latin-1` (the bytes weren't valid UTF-8, so each byte was read as one ISO-8859-1 character, Ada 95's character set) |
| `sha256` | Lower-case hex SHA-256 of the **raw file bytes** |
| `lineCount` | Number of LF characters, plus 1 if the last line doesn't end in LF (an empty file has 0) |
| `nodeCount` | Number of nodes in `root`, including `root` |

### Node

```json
{ "id": "hello.adb:83-88:identifier", "kind": "identifier", "named": true, "field": "name",
  "start": { "line": 5, "col": 11, "byte": 83 }, "end": { "line": 5, "col": 16, "byte": 88 },
  "text": "Hello", "children": [] }
```

| Field | Presence | Meaning |
| --- | --- | --- |
| `id` | always | `<path>:<start.byte>-<end.byte>:<kind>`. It is stable: it depends only on the file path and its contents, not on run, OS or `--jobs`. In the rare case of two nodes with the same range and kind (for example a parent with a single child of the same kind, or two MISSING tokens at one point), later ones in pre-order get `#2`, `#3`, … appended |
| `kind` | always | The tree-sitter node kind, e.g. `subprogram_body`, `identifier`, or the token itself for anonymous nodes (`procedure`, `:=`, `;`). `ERROR` for error nodes. The full list of kinds is in `ada-astgen/native/tree-sitter-ada/node-types.json` |
| `named` | always | `true` for named nodes, `false` for anonymous tokens (keywords, punctuation, operators). Anonymous tokens are kept, so the tree is lossless: parameter modes, operators and the like are all visible |
| `field` | always | The tree-sitter field name under the parent (e.g. `name`, `subtype_mark`), or `null` |
| `start`, `end` | always | `end` is **exclusive**: the position just after the last character |
| `text` | leaves only | Exactly the source slice `[start, end)`. Leaf means `children` is empty. Inner nodes have no `text`; a consumer reconstructs it from the source and the byte range. In CRLF files a `comment` ends with the `\r`, because the grammar's comment token is `--.*` |
| `isError` | only when true | On ERROR nodes and on MISSING nodes |
| `isMissing` | only when true | On MISSING nodes: zero-width tokens the parser inserted, e.g. a missing `;`. Their `kind` is the missing token's kind |
| `children` | always | In source order. Comments (`kind: comment`) appear as children wherever tree-sitter attaches them |

### Positions

| Part | Meaning |
| --- | --- |
| `line` | 1-based. Lines are separated by LF only. With CRLF endings the CR is the last character of its line, so a token's columns are unaffected. A lone CR doesn't end a line |
| `col` | 1-based, in **UTF-16 code units**, matching .NET and JVM string indexing. A character outside the BMP (an emoji, say) counts as 2 |
| `byte` | 0-based offset into the **raw file bytes**, including a BOM if there is one. Use it to slice the original file; for `latin-1` files one character is one byte |

A JVM consumer can therefore slice the decoded source either by bytes (raw file) or by
`line` and `col` (decoded string, using LF line starts).

### Formatting

To keep golden-file diffs reviewable, the header fields are written one per line, then each node
goes on its own line, indented by depth (capped at 32 levels). This is cosmetic: any JSON parser
reads it. Deeply nested input (e.g. a 20,000-operand expression) gives deeply nested JSON, so
consumers need a JSON reader that tolerates deep nesting or doesn't recurse.
