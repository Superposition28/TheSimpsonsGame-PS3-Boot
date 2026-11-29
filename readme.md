# The Simpsons Game Boot Runtime (`tsgboot`)

`reversing/boot` ([TheSimpsonsGame-PS3-Boot](https://github.com/Superposition28/TheSimpsonsGame-PS3-Boot), assembly `tsgboot`, root namespace `TheSimpsonsGame.Boot`) is an experimental .NET 10 C# reimplementation of *The Simpsons Game* (2007) PS3 `EBOOT` boot flow, Lua 5.0.2 / `tolua++` scripting host, and asset verification pipeline. It discovers local PS3 (`PARAM.SFO` / `EBOOT.BIN` / `EBOOT.elf`) and Xbox 360 (`default.xex`) game builds and exercises their startup scripts and binary asset containers without launching an emulator.

Original game dumps are excluded via `.gitignore` and must be supplied locally by the user under `Source/PS3/` or `Source/XBOX360/`.

## Requirements & Build

- **.NET 10 SDK** (`net10.0`, C# `latest`)
- **Windows x64** runtime for native Lua 5.0.2 interop (`Native/lua502.dll` is copied to the build output by `boot.csproj`)

Build from the `TheSimpsonsGame-PS3` game module root:

```powershell
dotnet build reversing/boot/boot.slnx
```

Or directly inside `reversing/boot/`:

```powershell
dotnet build
```

### Rebuilding `Native/lua502.dll` (Optional)

`Native/lua502.dll` is committed as a prebuilt binary. `Native/lua-5.0.2/` is gitignored and not included in the Git checkout; if you supply the official Lua 5.0.2 C source tree under `Native/lua-5.0.2/`, you can rebuild `Native/lua502.dll` using `Native/build_lua502.ps1` (requires LLVM `clang.exe` and MSVC x64 `link.exe`):
`tsg_lua_shim.c` is the only file from the Lua source tree that is explicitly included in the repository.

```powershell
pwsh -File reversing/boot/Native/build_lua502.ps1
```

## CLI Usage

Run commands from the `TheSimpsonsGame-PS3` game module root (or pass `--project boot.csproj` inside `reversing/boot/`):

### Full Boot Simulation

Discovers PS3 and Xbox 360 builds under `Source/`, prompts interactively to pick a build (unless input is redirected or `--game` / `-g` is passed), and runs `InitOnce` -> `FrontendMainLoop` -> `GameMainLoop`:

```powershell
dotnet run --project reversing/boot/boot.csproj
dotnet run --project reversing/boot/boot.csproj -- --game BLES00142
dotnet run --project reversing/boot/boot.csproj -- -g 1 -mainloop GameMainLoop
```

- `--game <selector>` / `-g <selector>`: Select a discovered build by 1-based index, Title ID, region tag, or title substring.
- `-mainloop <stateName>`: Override the state entered after `InitOnce` (default `FrontendMainLoop`, e.g., `GameMainLoop`).

### Lua 5.0.2 & Startup Script Inspection

```powershell
# Run a standalone Lua 5.0.2 script in SimpsonsLuaHost (without game discovery)
dotnet run --project reversing/boot/boot.csproj -- --run-lua "path/to/script.lua"

# Run InitOnce startup scripts for a build, then execute a Lua script in that state
dotnet run --project reversing/boot/boot.csproj -- --game BLES00142 --run-lua "path/to/script.lua"

# Execute InitOnce startup scripts without mounting .str archives and dump GameFlow / ScoreKeeper
dotnet run --project reversing/boot/boot.csproj -- --game BLES00142 --dump-gameflow
dotnet run --project reversing/boot/boot.csproj -- --game BLES00142 --dump-scores
```

- `--run-lua <script.lua>`: Without `--game`/`-g`, initializes a clean `SimpsonsLuaHost`, executes the script, and prints summary counts. With `--game`/`-g`, runs the selected build's `InitOnce` Lua startup scripts first and then executes `<script.lua>`.
- `--dump-gameflow`: Runs `InitOnce` startup scripts without mounting `.str` archives and prints `GameFlowManager` costumes, episodes, modes, maps, movies, and metric screens.
- `--dump-scores`: Runs `InitOnce` startup scripts without mounting `.str` archives and prints `ScoreKeeperModel` scores, watchers, and score events.
- `--dump-gameflow`, `--dump-scores`, and `--run-lua` can be combined with `--game` / `-g`.

### STR Archive Tools

```powershell
dotnet run --project reversing/boot/boot.csproj -- --info "path/to/archive.str"
dotnet run --project reversing/boot/boot.csproj -- --extract "path/to/archive.str" "path/to/output_dir"
```

- `--info <archive.str>`: Prints `SToc` header fields, section/asset/SimGroup counts, and the embedded asset table.
- `--extract <archive.str> [output_dir]`: Unpacks embedded assets to `output_dir` (defaults to `<archive>_extracted` beside the archive).

### Read-Only PS3 Executable Inspection

```powershell
dotnet run --project reversing/boot/boot.csproj -- --executable-info "reversing/REA/inputs/retail/EBOOT.elf"
```

- `--executable-info <file>`: Emits indented JSON metadata for PS3 `SCE` wrappers (`EBOOT.BIN`, outer signature/version only), `ELF64` big-endian PPC64 executables (`EBOOT.elf`, including program/section tables, entry descriptor/TOC, and embedded `SPU` images), or standalone `ELF32` big-endian `EM_SPU` images. No decryption or target execution is performed.

## Boot Architecture & Pipeline

### Game Discovery (`Runtime/GameDiscovery.cs`)

`GameDiscoveryService.FindSourceRoot` walks upward from `AppContext.BaseDirectory` to locate `Source/PS3` and `Source/XBOX360`:

- **PS3**: Scans `PARAM.SFO` files under `Source/PS3`, choosing the `USRDIR` / `-USRDIR---` folder with `simpsons_gameflow.lua` and `.str` archives, locates `EBOOT.BIN` / `EBOOT.elf` / `DEMO_EBOOT.elf`, and also checks `Source/PS3/REA/source` if not already listed.
- **Xbox 360**: Scans `default.xex` (`XEX2`) under `Source/XBOX360` (skipping `REA_WORK` directories).

### Application State Machine (`Runtime/ApplicationStateMachine.cs`, `Runtime/StringHash.cs`)

16-slot state dispatcher keyed by the ASCII lowercase-folding `65599` hash (`0x00522090`):

1. `InitOnceState` (`InitOnce`): Parses `-mainloop` overrides and runs `ExecuteLuaStartupScripts()` (`simpsons_scores.lua`, `simpsons_gameflow_helpers.lua`, `simpsons_gameflow.lua`).
2. `FrontendLoopState` (`FrontendMainLoop`): Mounts all `.str` archives in `AssetManager` and verifies parsed `EARS_MESH` geometry, `rwID_TEXDICTIONARY` textures, `LH2` localization tables, `SimGroup` world entities, and `.msb`/`.mus` music banks.
3. `GameMainLoopState` (`GameMainLoop`): Reports the active episode, first map stream, registered costumes, and installed `ScoreKeeperModel` summary.

### Lua 5.0.2 + `tolua++` Host (`Scripting/`, `GameFlow/`)

- **`LuaNative.cs` & `LuaVm.cs`**: P/Invoke wrapper over `Native/lua502.dll` (`base`, `table`, `string`, and `math` libraries; `io` and `debug` omitted) using a C dispatch trampoline (`tsg_lua_shim.c`) so Lua `longjmp` errors never unwind across CLR frames.
- **`ToluaRuntime.cs`**: `tolua++`-compatible class inheritance, weak `tolua_ubox` and `tolua_peers` registry tables, property getters/setters, constants, and object ownership tracking.
- **`SimpsonsLuaHost.cs`**: Executes startup scripts in EBOOT order: `simpsons_scores.lua` -> `simpsons_gameflow_helpers.lua` -> `simpsons_gameflow.lua`.
- **Registered Binding Modules**:
  - `EngineLuaBindings`: `print`, `SendMessage`, `FindVariable`/`Variable`, `UInt32`, `Int32`, `MessageReceiverNew`/`MessageReceiver`, plus the embedded `MessageReceiver` Lua helper chunk.
  - `ScoreKeeperBindings` -> `ScoreKeeperModel`: `Score`, `ScoreEvent`, `ScoreKeeper`, and 57 constants (`SCORE_CONTEXT_*`, `FLT_MAX`, `ACHIEVEMENT_AWARD`/`CLICHE_AWARD`, comparison operators, and 44 `ACHIEVEMENT_*` IDs).
  - `GameFlowBindings` -> `GameFlowManager`: `CostumeRegistry`, `GameFlowPkgBase`, `GamePkg`, `EpisodePkg`, `MapPkg`, `MoviePkg`, `ModePkg`, `MetricScreenPkg`, `GameFlowManager`, and 18 `CONTEXT_EPISODE_*` constants.

## Supported Containers & Formats

| Component | Format / Scope |
| --- | --- |
| `IO/ParamSfo.cs` | PS3 `PARAM.SFO` (`\0PSF`) title, Title ID, version, and category metadata. |
| `IO/Ps3ExecutableInfo.cs`, `IO/SpuElfInfo.cs` | Read-only PS3 `SCE` wrapper header, `ELF64` BE PPC64 headers/tables/TOC descriptors, and standalone or embedded `ELF32` BE `EM_SPU` images. |
| `IO/XexFile.cs` | Xbox 360 `XEX2` headers, optional headers, execution info, original PE name, and static/import library lists. |
| `IO/StrArchive.cs`, `IO/RefPack.cs` | EA `SToc` stream archives, section descriptors, embedded asset and SimGroup extraction, and `10 FB` RefPack decompression. |
| `Formats/PreinstancedMesh.cs` | RenderWare Clump + `EARS_MESH` (`0xEA33`) submesh vertex/index buffers, material texture names, and relocation selectors. |
| `Formats/TextureDictionary.cs` | RenderWare `rwID_TEXDICTIONARY` (`0x16`) / `rwID_TEXTURENATIVE` (`0x15`) texture metadata and pixel formats (`DXT1`, `DXT3`, `DXT5`, `ARGB8888`, `A8/L8`). |
| `Formats/LocalizationTable.cs` | `LH2` (`2HCL`) localization IDs, pointer matrices, and Latin-1 string columns. |
| `Formats/SimGroup.cs`, `Runtime/AssetManager.cs` | `SimGroup` (`SimG`, `0x2207`) entity packets, GUID128 offsets, and `BehaviorId` resolution against 149 registered EBOOT entity classes. |
| `Formats/MsbFile.cs` | Pathfinder interactive music bank (`.msb` / `PFDx`) headers, plaintext symbol trailers (`events`, `parts`, `defines`), and `.mus` checksum verification (`VerifyAgainstMus`). |
| `Formats/SoundBank.cs` | Sound bank (`knbs`) header parser (available in `Formats/`, not yet wired into `FrontendLoopState`). |

## Project Layout

```text
reversing/boot/
├── boot.csproj                # .NET 10 console app (tsgboot); copies Native/lua502.dll
├── boot.slnx                  # Visual Studio / dotnet solution
├── Directory.Build.props      # bin/ and obj/ layout, excludes .history/
├── Program.cs                 # CLI entry point, state machine bootstrap, and dumpers
├── Formats/                   # Binary asset parsers (PreinstancedMesh, TXD, LH2, SimGroup, MSB, SBK)
├── GameFlow/                  # Managed GameFlowManager and ScoreKeeperModel structures
├── IO/                        # Container/executable readers (STR, RefPack, PARAM.SFO, ELF/SPU, XEX2)
├── Native/                    # Bundled Windows x64 lua502.dll and build_lua502.ps1
├── Runtime/                   # GameDiscoveryService, ApplicationStateMachine, AssetManager, StringHash
└── Scripting/                 # Lua 5.0.2 P/Invoke VM, ToluaRuntime, and EBOOT Lua bindings
```

## Project Links

- [Main project (`TheSimpsonsGame-PS3`)](https://github.com/Superposition28/TheSimpsonsGame-PS3)
- [Boot runtime (`TheSimpsonsGame-PS3-Boot`)](https://github.com/Superposition28/TheSimpsonsGame-PS3-Boot)
- [File viewer (`TheSimpsonsGame-PS3-FileViewer`)](https://github.com/Superposition28/TheSimpsonsGame-PS3-FileViewer)
- [Documentation repository (`TheSimpsonsGame-PS3-Docs`)](https://github.com/Superposition28/TheSimpsonsGame-PS3-Docs)
- When checked out inside `TheSimpsonsGame-PS3`, see the local [format references](../docs/PS3_GAME/FormatAnalysis/index.html)

## License

Intended for educational and reverse engineering purposes only. Requires legally obtained original game files.
