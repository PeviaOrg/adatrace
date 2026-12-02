# AdaTrace trace graph, schema version 1

The lifecycle layer of AdaTrace: requirements, the formal specification and design, system tests and problem
reports, and the trace links between them and the code. Written by `adatrace extract-spec` from the documents in
`data/<project>/docs` and ada-graph's code graph ([graph-v1](graph-v1.md)); `adatrace build` loads both graphs
into one Relate store. The machine-checkable form is [`trace-v1.schema.json`](trace-v1.schema.json).

Same rules as graph-v1: deterministic output (nodes sorted by id, edges by `from`, `type`, `to`; UTF-8, LF, no
timestamps), property values Cypher can store, and any change to labels, types, properties or ids bumps
`schemaVersion`.

## Shape

```json
{
  "schemaVersion": 1,
  "tool": { "name": "adatrace-spec", "version": "0.1.0" },
  "input": { "codeGraph": "<sha256 of the graph-v1 file>", "documents": [ { "path": "41_1.pdf", "sha256": "…" } ] },
  "nodes": [ { "id": "design:FD.UserEntry.UserTokenTorn", "label": "DesignUnit", "props": { … } } ],
  "edges": [ { "type": "TRACES_TO", "from": "sub:UserEntry.Progress()", "to": "design:FD.UserEntry.UserTokenTorn", "props": { … } } ],
  "diagnostics": { "brokenTraces": [ … ], "unparsed": [ … ] }
}
```

## Nodes

| Label | Id | Properties (**required**) |
| --- | --- | --- |
| `Requirement` | `req:<requirement id>` | **`reqId`** as written (`ScGainInitial.Suc.Audit`, `FAU_GEN.1.2`), **`kind`** (`scenario`, `condition`, `sfr`), **`source`** (document file), `text`, `title` (a scenario's heading), `category` (a condition's group: `Assumptions`, `Success End-conditions`, …) |
| `SpecUnit` | `spec:<FS.* id>` | **`unitId`**, **`file`**, **`line`**, `section`, `description` (the prose after the unit, LaTeX stripped) |
| `DesignUnit` | `design:<FD.* id>` | as `SpecUnit` |
| `SystemTest` | `test:<ST.* id>` | **`testId`**, **`name`** (`Enrolment 1`), `section`, `purpose` |
| `ProblemReport` | `fault:<number>` | **`number`**, **`title`**, `raised`, `investigated` (dates as written), `classification`, `status` |

## Relationships

| Type | From → To | Properties | Source |
| --- | --- | --- | --- |
| `TRACES_TO` | Subprogram → DesignUnit | **`site`** (the subprogram's `file:line`) | `-- Traceto :` comments in the code (graph-v1 `traceTo`, which ada-graph stores per subprogram) |
| `TRACES_TO` | DesignUnit → SpecUnit, Requirement or DesignUnit; SpecUnit → Requirement or SpecUnit | **`site`** (`file:line` of `\traceto`) | `\traceto{…}` in the formal design and specification |
| `PART_OF` | Requirement (`condition`) → Requirement (`scenario`) | | the condition's id prefix |
| `VERIFIES` | SystemTest → DesignUnit | | the FD units a test lists |
| `MENTIONS` | ProblemReport → Subprogram, Package, DesignUnit or SpecUnit | | a name in the report's title that is exactly one unit's name: a dotted name compared case-insensitively with qualified names (`AdminToken.GetRole`), a single word case-sensitively with simple names (`TokenAuthCertOk`); one edge per kind of unit, none when a name is ambiguous within a kind |

A trace target is matched **case-insensitively** to a unit or requirement defined in the documents, after LaTeX
escapes are removed (`FDP\_RIP.2.1` is `FDP_RIP.2.1`). Ids keep the spelling of the defining document.

## Diagnostics

| Field | Lists |
| --- | --- |
| `brokenTraces` | `{ from, target, site, reason }`: a trace link whose target is defined nowhere, such as the code's `FD.CongfigData.State`. These are real defects in the project's trace and are kept, never corrected |
| `unparsed` | `{ document, text, reason }`: document text that looked like a requirement, test or report but couldn't be read |

Sorted by `from`, then `target` (ordinal).
