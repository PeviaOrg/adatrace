# bge-small-en-v1.5 (int8 ONNX)

The sentence-embedding model AdaTrace uses for semantic search (docs/schema/embeddings-v1.md). It runs on the
CPU with ONNX Runtime, so search needs no API key and no network.

| File | Source | sha256 |
|---|---|---|
| `model_int8.onnx` | [Xenova/bge-small-en-v1.5](https://huggingface.co/Xenova/bge-small-en-v1.5) at `ea104dacec62c0de699686887e3f920caeb4f3e3`, `onnx/model_int8.onnx` (an ONNX export of the model below, quantized to int8) | `bf64d05457cb391fa88d045faf5927a15ea36d96228ddf23ea970087afdc1197` |
| `vocab.txt` | same revision, `vocab.txt` | `07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3` |

Model: [BAAI/bge-small-en-v1.5](https://huggingface.co/BAAI/bge-small-en-v1.5) at
`5c38ec7c405ec4b44b94cc5a9bb96e735b38267a`, by BAAI (FlagEmbedding), MIT licence (`LICENSE`). 384 dimensions,
[CLS] pooling, queries prefixed with "Represent this sentence for searching relevant passages: ".

`AdaTrace.Search` checks both hashes when it loads the model.

Chosen over all-MiniLM-L6-v2 (int8) by measurement on Tokeneer: for the 85 requirements with known code,
the right subprogram was in the top 10 for 35% of requirements with bge-small and 28% with MiniLM, both over
the GPT-5.5 summaries; over the source comments alone, bge-small reached 22%.
