# Sekai SUS Parser

Convert SUS charts to `MusicScoreMakerData` JSON.

This repository contains two implementations:

- `SusToJsonTool`: the C#/.NET implementation.
- `SusToJsonCpp`: a standalone C++17 implementation with CLI, library, and WebAssembly support.

Both target the iOS 7.1.0 SUS import behavior, including mirror directions,
duplicate timing events, and long-note linking. Long channels use hexadecimal
IDs (`0-f`); `g-z` are rejected as in the original importer. Preserve SUS line
endings: speed/volume directives use the original CRLF / comma-space rules.
See [compatibility tests](tests/README.md) for the reference addresses, focused
tests, and full-corpus before/after comparison commands.

## C# / .NET

Requirements: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

Build:

```sh
dotnet build SusToJsonTool/SusToJsonTool.csproj
```

Convert a SUS file:

```sh
dotnet run --project SusToJsonTool/SusToJsonTool.csproj -- input.sus -o output.json
```

Other examples:

```sh
dotnet run --project SusToJsonTool/SusToJsonTool.csproj -- input.sus --combo
dotnet run --project SusToJsonTool/SusToJsonTool.csproj -- input.sus --combo-count
dotnet run --project SusToJsonTool/SusToJsonTool.csproj -- input.sus --mirror -o output.json
```

## C++17

Requirements: a C++17 compiler and CMake 3.16 or newer.

Build:

```sh
cmake -S SusToJsonCpp -B build
cmake --build build
```

Convert a SUS file:

```sh
./build/sus_to_json input.sus -o output.json
```

Other examples:

```sh
./build/sus_to_json input.sus --combo
./build/sus_to_json input.sus --combo-count
./build/sus_to_json input.sus --mirror -o output.json
```

The native API is declared in `SusToJsonCpp/include/SusToJson.hpp`:

```cpp
susjson::ConvertSusToMakerJson(susText, options);
susjson::CalculateSusComboCount(susText, options);
```

## WebAssembly

Requirements: an activated [Emscripten SDK](https://emscripten.org/docs/getting_started/downloads.html).

Build:

```sh
emcmake cmake -S SusToJsonCpp -B build-wasm
cmake --build build-wasm --target sus_to_json_wasm
```

JavaScript example:

```js
import createSusToJsonModule from "./sus_to_json_wasm.js";

const Module = await createSusToJsonModule();
const convert = Module.cwrap(
  "sus_to_json",
  "number",
  ["string", "number"],
);

const resultPtr = convert(susText, 1);
const json = Module.UTF8ToString(resultPtr);
Module.ccall("sus_free", null, ["number"], [resultPtr]);
```

The WASM shim exports:

- `sus_to_json(const char* susText, int needCombo) -> char*`
- `sus_combo_count(const char* susText) -> int`
- `sus_free(char* ptr)`

Strings returned by `sus_to_json` must be released with `sus_free`.

## CLI options

Both implementations support:

```text
-o, --output PATH
--mirror
--combo
--no-combo
--combo-count
--combo-beat N
--no-pair
--repository
--base-score-id ID
--base-difficulty-id N
```

Without `-o`, JSON or combo count output is written to standard output.

## License

[MIT](LICENSE)

