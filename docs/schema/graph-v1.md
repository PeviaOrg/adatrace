# ada-graph property graph, schema version 1

This is the contract between `ada-graph` (C#, this repo) and its consumers (`adatrace build`, which
loads it into Relate). The machine-checkable form is [`graph-v1.schema.json`](graph-v1.schema.json)
(JSON Schema 2020-12). ada-graph's input is ada-astgen's output ([ast-v1](ast-v1.md)); it never
parses Ada itself.

**Changing the contract** (renaming, removing or re-typing a label, relationship, property or id
format, or changing what one means) bumps `schemaVersion`, adds `graph-v2.md` and a new schema, and
updates ada-graph, its golden files and the consumers in the same commit. Adding a new *optional*
property is not a change of contract, as long as the schema already allows it.

## Shape

```json
{
  "schemaVersion": 1,
  "tool": { "name": "ada-graph", "version": "0.1.0" },
  "input": { "astgenVersion": "0.1.0", "grammarCommit": "b1d2035a…", "files": 120 },
  "nodes": [ { "id": "sub:Door.Poll()", "label": "Subprogram", "props": { "qname": "Door.Poll", … } } ],
  "edges": [ { "type": "CALLS", "from": "sub:Door.Poll()", "to": "sub:Latch.Poll()", "props": { "sites": ["door.adb:212:7"] } } ],
  "diagnostics": { "unresolvedCalls": [], "ambiguousCalls": [], "unresolvedNames": [], "parseErrors": [] }
}
```

**Deterministic:** the same input gives byte-identical output on every OS and run. Nodes are sorted
by `id`, edges by (`from`, `type`, `to`), arrays inside properties and diagnostics in source order
or ordinally as stated below; all comparisons are ordinal. No timestamps, no absolute paths. UTF-8
without BOM, LF line endings.

**Property values** are what Cypher can store on a node or relationship: a string, an integer, a
boolean, or an array of strings or of integers. No nested objects, no nulls (a missing value is an
absent property).

## Names and ids

Text taken from the source (subtypes, aspect expressions, `signature`) is the tokens as written with
every run of whitespace collapsed to one space, exactly ada2cpg's `normalizeSpace`. ada-graph rebuilds it
from the AST's tokens and positions, so it doesn't need the source files.

Ada identifiers are case-insensitive (RM 2.3). A qualified name (`qname`) keeps the spelling of the
entity's **declaration** (the spec when there is one), and two names that differ only in case are
the same entity, with one node. Ids are built from qualified names, never from file positions, so
re-running on edited code gives stable, diffable ids.

| Label | Id | Example |
| --- | --- | --- |
| `File` | `file:<path>` | `file:door.adb` |
| `Package` | `pkg:<qname>` | `pkg:Tokeneer.Door` |
| `Subprogram` | `sub:<full name>` | `sub:Stacks.Push(Stack;Element)` |
| `Parameter` | `param:<full name of its subprogram>#<name>` | `param:Stacks.Push(Stack;Element)#Item` |
| `Variable` | `var:<qname>` | `var:Door.State` |
| `TypeDecl` | `type:<qname>` | `type:Door.T` |

A subprogram's **full name** is the format ada2cpg uses for METHOD.FULL_NAME: `<qname>(<parameter
subtypes, as written, separated by ;>)`, e.g. `Stacks.Push(Stack;Element)`, and `<qname>()` with
no parameters. Overloads therefore get different ids. A procedure and a function that differ only
in result type share one full name; ada-graph reports the second as a duplicate and keeps the first.

A subprogram's declarations and body are **one node** when their qualified names match and their
parameter subtypes match with expanded-name prefixes ignored (`Crypto.ReturnValueT` in the spec,
`ReturnValueT` in the body), compared case-insensitively: a body must conform to its declaration
(RM 6.3.1). The id uses the first declaration's spelling.

## Nodes

Required properties are in **bold**; the rest are optional and present when known.

| Label | Properties |
| --- | --- |
| `File` | **`path`**, **`sha256`** (of the raw source bytes, from the manifest), **`lineCount`**, `errorCount` (ERROR plus MISSING nodes) |
| `Package` | **`qname`**, **`file`**, **`line`** (where it's declared: the spec, else the body), `bodyFile`, `bodyLine`, `isGeneric`, `sparkMode` (`On`/`Off` as written, when the aspect is present), `doc` |
| `Subprogram` | **`qname`**, **`name`** (simple name), **`kind`** (`procedure`/`function`), **`file`**, **`line`** (the body, else the spec), `endLine`, `specFile`, `specLine`, `signature` (result subtype of a function), `sparkMode`, `pre`, `post`, `global`, `depends`, `refinedGlobal`, `refinedDepends` (each aspect's expression as written, whitespace normalized; spec and body aspects combined), `doc` (the comment block directly above the declaration: the spec's, else the body's), `traceUnit`, `traceTo` (from `-- Traceunit :` / `-- Traceto :` lines in the spec's and body's comment blocks), `sourceHash` (sha256 of the body's tokens and comments with whitespace normalized, else the spec's, so reformatting doesn't change it), `isExternal` (declared, but no body in the input) |
| `Parameter` | **`name`**, **`mode`** (`in`, `out`, `in out`; `in` when omitted, and for access parameters, as in ada2cpg), **`type`** (subtype as written, e.g. `access T`), **`index`** (1-based) |
| `Variable` | **`qname`**, **`kind`** (`object`, `constant`, `abstract_state`), **`file`**, **`line`**, `type` |
| `TypeDecl` | **`qname`**, **`file`**, **`line`**, `kind` |

## Relationships

| Type | From → To | Properties |
| --- | --- | --- |
| `CONTAINS` | File → Package or library-level Subprogram (from every file that holds part of it); Package → Package (child and nested), Subprogram, Variable, TypeDecl; Subprogram → Subprogram, Parameter | |
| `CALLS` | Subprogram → Subprogram | **`sites`**: every call site, in source order |
| `READS`, `WRITES` | Subprogram → Variable | **`source`**: `global` (from a `Global` or `Refined_Global` aspect) or `body` (found in the body) |
| `FLOWS_TO` | Variable or Parameter → Variable or Parameter | **`via`**: the subprograms whose `Depends`/`Refined_Depends` say so, sorted by id |
| `CONSTITUENT_OF` | Variable → Variable (`abstract_state`) | (from `Refined_State`) |

A call is an edge **only when its name resolves to exactly one subprogram**. Otherwise it's listed in
`diagnostics` and there's no edge: ada-graph never guesses.

What counts as a call: procedure call statements, `F (...)` in expressions, and names in expressions that
denote a parameterless function. A statement calls a procedure and an expression a function; the actuals
must fit the parameters (count, names, defaults), and among fitting subprograms the nearest scope wins.
Not calls: attribute references, indexing and conversions (the name denotes an object or type), and
assignment targets. **Not recorded**: calls inside aspects (Pre, Post and other contracts) and pragmas,
which are proof-time, and calls during package elaboration, which have no calling subprogram. The caller
is the innermost subprogram around the call, so a nested subprogram's calls are its own.

Where READS, WRITES, FLOWS_TO and CONSTITUENT_OF come from (SPARK RM 6.1.4, 6.1.5, 7.2.2 - 7.2.5):

| Contract | Gives |
| --- | --- |
| `Global`, `Refined_Global` | `Input` → READS, `Output` → WRITES, `In_Out` → both, all `source: global`. A name or list without a mode is `Input`. `Proof_In` (ghost) and `null` give nothing |
| `Depends`, `Refined_Depends` | FLOWS_TO from every input to every output; `=>+` adds the output to its own inputs. Ends are variables or parameters; `F'Result` has no node and is skipped. One edge per pair, `via` listing every subprogram whose contract implies it |
| `Refined_State` | CONSTITUENT_OF from each constituent (a body variable or a child unit's state) to the abstract state |
| no `Global` and no `Refined_Global` | READS and WRITES from the body, `source: body`: assignment targets and package variables passed for `out`/`in out` formals are written, package variables in expressions are read; constants aren't state. Direct effects only: callees' effects are reached through CALLS |

A nested subprogram's contract may name its enclosing subprogram's locals and parameters; those are not
package state, so they give no READS or WRITES (FLOWS_TO still uses parameters).

## Diagnostics

| Field | Lists |
| --- | --- |
| `unresolvedCalls` | Call-like names that resolve to no subprogram in the input, with a `reason` (e.g. a runtime library unit, an array index, a type conversion) |
| `ambiguousCalls` | Calls with several matching subprograms, with their ids as `candidates` (sorted) |
| `unresolvedNames` | Names in `Global`, `Depends` and `Refined_State` that resolve to nothing |
| `parseErrors` | ERROR and MISSING nodes from the input |

Each is sorted by `site` (by path ordinally, then line and column numerically). A `site` is
`<path>:<line>:<col>` with the AST's 1-based line and UTF-16 column.

## Loading into a Cypher database

`ada-graph ... --format cypher` writes a script for an **empty** Relate or Neo4j database; the library's
`GraphCypherWriter.Statements` gives the same statements with `$rows` parameters, for a driver such as
Relate.Net. In order:

1. `CREATE INDEX ada_node_id FOR (n:AdaNode) ON (n.id)`.
2. Nodes, per label and batch of 500: `UNWIND $rows AS row CREATE (n:AdaNode:<Label>) SET n = row.props, n.id = row.id`.
   Every node carries the extra label `AdaNode`, which exists only in the database, so edges find their ends by id.
3. Relationships, per type and batch: `UNWIND $rows AS row MATCH (a:AdaNode {id: row.from}), (b:AdaNode {id: row.to}) CREATE (a)-[r:<TYPE>]->(b) SET r = row.props`.

Diagnostics stay in the JSON. String literals use only `\ \' \" \n \t \uXXXX`: Relate's lexer rejects `''`
and keeps `\r` as two characters. Checked by loading the fixtures and Tokeneer (1,946 nodes, 7,187
relationships) into a Relate 1.0.1 database through Relate.Net, with matching counts. (AdaTrace itself uses a
single-file store, committed at `data/tokeneer/store.cl`: see the README, "How Relate is used".)
