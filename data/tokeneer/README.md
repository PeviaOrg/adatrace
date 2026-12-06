# Tokeneer: the code and documents AdaTrace is built on

[Tokeneer ID Station](https://www.adacore.com/blog/tokeneer-fully-verified-with-spark-2014) is a biometric access-control system developed
by Praxis High Integrity Systems for the US National Security Agency in 2003, to the rigour of Common Criteria
EAL5, and released publicly in 2008. It is one of the few systems whose whole development record is public:
requirements, a formal specification and design in Z, SPARK code, system tests and the fault log. The trace
links between them are written into the documents and the code by the original developers.

**NSA does not endorse AdaTrace.** Nothing here implies endorsement by the National Security Agency, Praxis,
Altran or AdaCore.

## What is here

| Path | What | Source |
| --- | --- | --- |
| `code/` | 120 SPARK 2014 files (about 10,000 lines of core code plus support code), with `Traceunit`/`Traceto` comments linking code to the formal design | AdaCore/spark2014, `testsuite/gnatprove/tests/tokeneer` at commit `16b7cf02eee276da1502c5d3da690c68794f367d`: AdaCore's translation of the original SPARK 2005 code to SPARK 2014 |
| `docs/41_1.pdf` | System Requirements Specification: scenario requirements such as `ScGainInitial.Suc.Audit` | 2008 release |
| `docs/31_2.pdf` | Protection Profile: the security functional requirements (`FAU_GEN.1.2`, …) | 2008 release |
| `docs/41_2_Formal_Functional_Specification/*.tex` | Formal specification (Z, LaTeX): `FS.*` units, each with `\traceto{<requirement>}` | 2008 release |
| `docs/50_1_Formal_Design/*.tex` | Formal design (Z, LaTeX): `FD.*` units, each with `\traceto{FS.*}` | 2008 release |
| `docs/63_1.pdf` | System Test Specification: 33 system tests, each listing the `FD.*` units it demonstrates | 2008 release |
| `docs/6_0_FaultLog.pdf` | Fault log: 54 problem reports raised during development | 2008 release |
| `docs/nsa_tta.pdf` | NSA Technology Transfer Agreement, the licence of the material above | 2008 release |
| `docs/Tokeneer_Overview.pdf` | Overview and Reader's Guide, section 2.2 explains the licences | 2008 release |
| `generated/` | ada-graph's code graph of `code/` and its coverage report | `ada-astgen data/tokeneer/code -o ast && ada-graph ast -o data/tokeneer/generated/code.graph.json --report data/tokeneer/generated/code-coverage.md --name "Tokeneer (data/tokeneer/code)"` |

The 2008 release is `tokeneer.zip`, once at adacore.com/uploads/downloads/tokeneer.zip. AdaCore's page is
gone; the Wayback Machine copy
`https://web.archive.org/web/20231208100831id_/https://www.adacore.com/uploads/downloads/tokeneer.zip` is
24,990,973 bytes with SHA-256 `76b333e9fd144ac83b1645ac26a8b616a88882c1be1c4ac60562ae594ca98aba`. The documents
here are byte-for-byte copies of files in it (SHA-256):

```
10b48f413807caba94dee17b199443dec9db5a4b45e1a0e0beb95179d856e1ef  docs/31_2.pdf
fa128d9410881f0d3fad623994d4c912e29019b2715dc5b70e631a71cec0b657  docs/41_1.pdf
2f7bd7d158ae0cc5d03f3089b643a3d0f4c59ed6e3f95c0b5e31f9f4f2b9ebf2  docs/63_1.pdf
20323328f0a1602259fc23c370b1be1b2977e398d9230b31728ec1e4cb9a243c  docs/6_0_FaultLog.pdf
ba3b7940331b5762f6e17a176338bf4e84d58a57bb7183a9f2e34888b1da6269  docs/Tokeneer_Overview.pdf
c30036c28a832fcc7473ecea9ba92df60e48b07de80cdec4ac1aede77ec2d2a5  docs/nsa_tta.pdf
```

Files keep their original bytes (CRLF line endings included); `.gitattributes` marks this directory `-text`.

## Licences

This directory is third-party material inside the Apache-2.0 AdaTrace repository and keeps its own licences:

- **Material developed by Praxis under contract to the NSA** (the documents above except the Protection Profile,
  and the code it was translated from): distributed under the NSA Technology Transfer Agreement,
  [`docs/nsa_tta.pdf`](docs/nsa_tta.pdf), which must accompany it. Copyright notice, as the agreement requires:
  "© (2003) United States Government, as represented by the Director, National Security Agency. All rights
  reserved. This material was originally developed by Praxis High Integrity Systems Ltd. under contract to the
  National Security Agency."
- **The Protection Profile** (`docs/31_2.pdf`), developed by SPRE Inc. for the NSA, is not subject to copyright
  protection (17 U.S.C. § 105), as the Overview, section 2.2.2, states.
- **The SPARK 2014 code** in `code/` is AdaCore's translation of the NSA material, taken from the spark2014
  repository, which is licensed under the GNU General Public License v3 ([`code/COPYING`](code/COPYING)); each
  file keeps the NSA copyright notice. AdaTrace reads these files as data; it doesn't link or include them in
  its own code.

The agreement notes that US and UK export-control laws may apply to the material; it has been publicly available
since 2008.
