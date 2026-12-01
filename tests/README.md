# IPA importer compatibility

The behavioral reference is the iOS 7.1.0 IL2CPP `UnityFramework` importer.
The C# executable is a standalone reconstruction, not a reference oracle by
itself. The tests combine checks derived from disassembly, cross-implementation
comparisons, and comparisons against a separately built pre-change checkout.
Unity rendering, input/judgment code, and other stubs are outside the SUS-to-JSON
conversion test scope. These tests do not execute the original iOS binary.

## Reference points

| Behavior | iOS 7.1.0 address |
| --- | --- |
| Flick / trace flick mirror direction | `0x2C33A6C`, `0x2C34CA4` |
| Short note / guide end default line type | `0x2C338DC`, `0x2C34414`, `0x2C34570`, `0x2C35170` |
| Guide codes 3 and 5 both map to category 11 | `0x2C375FC`, table `0x6172D04` |
| Per-type and combined event ordering | `0x2C2FC58`, comparator `0x2C3AC40` |
| Exact-position overwrite and single-precision time arithmetic | `0x2C31740`, `0x2C31D9C` |
| List.Sort introsort / tie ordering | `0x4852280`, `0x485236C` |
| Original speed/volume regex and normalization | `0x2C3A574`, `0x2C362B8`, `0x2C3665C` |
| Fixed-width tokens, case-sensitive BPM references, hexadecimal channel Parse | `0x2C3243C`, `0x2C36DFC`, `0x3B0F8E4` |
| Channel close and orphan connection behavior | `0x2C354D8`, `0x2C35760`, `0x2C35A10`, `0x2C358C4` |
| Connection color inheritance | `0x2C33F7C`, `0x2C341C8`, `0x2C352C4` |
| Stable long-note internal ordering | `0x2D474C0`, `0x2D488C0` |
| Hold combo construction | `0x2C35B5C`, `0x2D461FC` |
| Hidden-node width interpolation and easing arithmetic | `0x2C392F0`, `0x2D3A630`, `0x3B2D508` |

The strict importer intentionally rejects non-hexadecimal long channels (`g-z`)
instead of silently dropping them or treating them as base 36. It also preserves
the original CRLF / comma-space handling of speed and volume directives. Do not
normalize input line endings in the test fixtures or corpus snapshot.

## Focused tests

```sh
cmake -S SusToJsonCpp -B /tmp/sus-build -DCMAKE_BUILD_TYPE=Release
cmake --build /tmp/sus-build -j2
ctest --test-dir /tmp/sus-build --output-on-failure

dotnet build tests/ParityDriver/ParityDriver.csproj -c Release --artifacts-path /tmp/sus-cs
python3 tests/check_ipa_cases.py \
  --cpp /tmp/sus-build/sus_corpus_driver \
  --csharp /tmp/sus-cs/bin/ParityDriver/release/ParityDriver.dll
```

The shared tests assert behavior independently of output equality. Both corpus
drivers call the actual production CLI entry point repeatedly in one process.

## Whole-corpus comparisons

```sh
python3 tests/compare_corpus.py \
  --scores /path/to/music_score \
  --cpp /tmp/sus-build/sus_corpus_driver \
  --csharp /tmp/sus-cs/bin/ParityDriver/release/ParityDriver.dll \
  --masterdata /path/to/musicDifficulties.json \
  --out /tmp/sus-comparison
```

The default modes cover default JSON, mirror, combo nodes, mirrored combo nodes,
combo count, no-pair, repository wrapping, and a different combo subdivision.
Each source is SHA-256 recorded. Reports include exact JSON/byte equality,
field-level changes, failures, and optional official combo-count comparisons.

To include a baseline, build its core/CLI from the old checkout and compile the
current corpus driver against that old CLI and library:

```sh
cmake -S /path/to/before/SusToJsonCpp -B /tmp/sus-before -DCMAKE_BUILD_TYPE=Release
cmake --build /tmp/sus-before -j2
c++ -O2 -std=c++17 -I /path/to/before/SusToJsonCpp/src \
  -I /path/to/before/SusToJsonCpp/include tests/CorpusDriver.cpp \
  /tmp/sus-before/libsus_to_json_core.a -o /tmp/sus-before-driver

dotnet build tests/ParityDriver/ParityDriver.csproj -c Release \
  -p:SusToolProject=/path/to/before/SusToJsonTool/SusToJsonTool.csproj \
  --artifacts-path /tmp/sus-before-cs
```

Pass `--baseline-cpp /tmp/sus-before-driver` and
`--baseline-csharp /tmp/sus-before-cs/bin/ParityDriver/release/ParityDriver.dll`
to `compare_corpus.py`. This compares all four results for every case, without
treating a changed result as correct merely because both new ports agree.

For the browser WASM build, add `--wasm /path/to/sus_to_json_wasm.js` and use
`--modes default,combo,combo-count`, the options exposed by that ABI. Node loads
the actual browser module with its `.wasm` supplied explicitly; it does not
substitute the native implementation.
