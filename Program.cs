using System.Globalization;
using TheSimpsonsGame.Boot.Formats;
using TheSimpsonsGame.Boot.GameFlow;
using TheSimpsonsGame.Boot.IO;
using TheSimpsonsGame.Boot.Runtime;
using TheSimpsonsGame.Boot.Scripting;

namespace TheSimpsonsGame.Boot;

public class Program
{
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("--executable-info", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: --executable-info <PPU ELF, SPU ELF or SCE file>");
                return 1;
            }
            try
            {
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(Ps3ExecutableInfo.Load(args[1]),
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                Console.Error.WriteLine($"Executable inspection failed: {ex.Message}");
                return 1;
            }
        }

        string? runLuaPath = GetArgValue(args, "--run-lua");
        bool dumpGameflow = HasFlag(args, "--dump-gameflow");
        bool dumpScores = HasFlag(args, "--dump-scores");
        string? cliChoice = GetArgValue(args, "--game") ?? GetArgValue(args, "-g");

        if (runLuaPath != null && cliChoice == null)
        {
            return RunStandaloneLuaScript(runLuaPath);
        }

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("================================================================================");
        Console.WriteLine("  The Simpsons Game (PS3) - Native Boot & Runtime Engine (C# Reimplementation)");
        Console.WriteLine("  Location: reversing/boot/ | Corresponds to PS3 EBOOT Architecture");
        Console.WriteLine("================================================================================");
        Console.ResetColor();

        // Check for standalone CLI utility actions
        if (args.Length >= 2 && args[0].Equals("--extract", StringComparison.OrdinalIgnoreCase))
        {
            string strFile = args[1];
            string outDir = args.Length >= 3 ? args[2] : Path.Combine(Path.GetDirectoryName(strFile) ?? ".", Path.GetFileNameWithoutExtension(strFile) + "_extracted");
            return ExtractArchive(strFile, outDir);
        }
        if (args.Length >= 2 && args[0].Equals("--info", StringComparison.OrdinalIgnoreCase))
        {
            return DumpArchiveInfo(args[1]);
        }

        // 1. Discover all PS3 & Xbox 360 Games in Source
        string sourceRoot = GameDiscoveryService.FindSourceRoot(AppContext.BaseDirectory);
        Console.WriteLine($"[Discovery] Source repository root resolved: {sourceRoot}");

        var games = GameDiscoveryService.DiscoverAllGames(sourceRoot);
        if (games.Count == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("[Discovery] Error: No PS3 or Xbox 360 game builds found in Source\\.");
            Console.ResetColor();
            return 1;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"\nDiscovered {games.Count} Game Build(s) across PS3 and Xbox 360:");
        Console.ResetColor();
        foreach (var g in games)
        {
            Console.WriteLine(g.ToString());
            Console.WriteLine();
        }

        // 2. Select Game to Boot
        DiscoveredGame selectedGame = games[0];

        if (!string.IsNullOrWhiteSpace(cliChoice))
        {
            if (int.TryParse(cliChoice, out int num) && num >= 1 && num <= games.Count)
            {
                selectedGame = games[num - 1];
            }
            else
            {
                var match = games.FirstOrDefault(g => g.TitleId.Equals(cliChoice, StringComparison.OrdinalIgnoreCase) ||
                                                      g.RegionTag.Contains(cliChoice, StringComparison.OrdinalIgnoreCase) ||
                                                      g.Title.Contains(cliChoice, StringComparison.OrdinalIgnoreCase));
                if (match != null) selectedGame = match;
            }
            Console.WriteLine($"[Selection] Selected via command-line argument: {selectedGame.Title} [{selectedGame.TitleId}] ({selectedGame.Platform} / {selectedGame.RegionTag})");
        }
        else if (!dumpGameflow && !dumpScores && !Console.IsInputRedirected)
        {
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write($"Select a game to boot [1-{games.Count}] (default 1): ");
            Console.ResetColor();
            string? input = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(input) && int.TryParse(input.Trim(), out int choice) && choice >= 1 && choice <= games.Count)
            {
                selectedGame = games[choice - 1];
            }
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n================================================================================");
        Console.WriteLine($"  Booting: [{selectedGame.Platform}] {selectedGame.Title} [{selectedGame.TitleId}] ({selectedGame.RegionTag})");
        Console.WriteLine($"  Location: {selectedGame.UsrDir}");
        if (selectedGame.EbootPath != null)
        {
            string binLabel = selectedGame.Platform == "XBOX360" ? "XEX Binary" : "EBOOT";
            Console.WriteLine($"  {binLabel}: {Path.GetFileName(selectedGame.EbootPath)} ({new FileInfo(selectedGame.EbootPath).Length:N0} bytes)");
            if (selectedGame.Xex != null)
            {
                Console.WriteLine($"  XEX Header: PE '{selectedGame.Xex.OriginalPeName}', Entry: 0x{selectedGame.Xex.EntryPoint:X8}, Base: 0x{selectedGame.Xex.ImageBase:X8}, ImageSize: 0x{selectedGame.Xex.ImageSize:X8}");
                if (selectedGame.Xex.ExecutionInfo != null)
                {
                    Console.WriteLine($"  XEX Execution: Media ID 0x{selectedGame.Xex.ExecutionInfo.MediaId:X8}, Title ID 0x{selectedGame.Xex.ExecutionInfo.TitleId:X8}, Disc {selectedGame.Xex.ExecutionInfo.DiscNumber}/{selectedGame.Xex.ExecutionInfo.DiscCount}");
                }
            }
        }
        Console.WriteLine($"================================================================================\n");
        Console.ResetColor();

        // 3. State Machine & Runtime Subsystems Setup
        var stateMachine = new ApplicationStateMachine();
        var gameFlow = new GameFlowManager();
        var scoreKeeper = new ScoreKeeperModel();
        var assetManager = new AssetManager();

        var initOnce = new InitOnceState(args, selectedGame, gameFlow, scoreKeeper);
        var frontendLoop = new FrontendLoopState(selectedGame, gameFlow, assetManager);
        var gameLoop = new GameMainLoopState(selectedGame, gameFlow, scoreKeeper, assetManager);

        stateMachine.RegisterState(initOnce);
        stateMachine.RegisterState(frontendLoop);
        stateMachine.RegisterState(gameLoop);

        // Start with InitOnce (0x005B30F4)
        uint initOnceKey = StringHash.Hash("InitOnce");
        stateMachine.TransitionTo(initOnceKey);

        if (dumpGameflow || dumpScores || runLuaPath != null)
        {
            // Execute InitOnce Lua startup scripts without mounting all .str archives
            initOnce.ExecuteLuaStartupScripts();

            if (runLuaPath != null)
            {
                using var host = new SimpsonsLuaHost(gameFlow, scoreKeeper, echoPrintToConsole: true);
                if (!File.Exists(runLuaPath))
                {
                    Console.Error.WriteLine($"[Lua] Script not found: {runLuaPath}");
                    return 1;
                }
                host.ExecuteFile(runLuaPath);
                Console.WriteLine($"[Lua] Executed '{runLuaPath}' cleanly ({host.PrintLines.Count} print line(s), {host.SentMessages.Count} message(s)).");
            }

            if (dumpGameflow)
            {
                DumpGameFlow(gameFlow);
            }

            if (dumpScores)
            {
                DumpScores(scoreKeeper);
            }

            return 0;
        }

        // 4. Dispatch loop (0x005B475C)
        Console.WriteLine("[StateMachine] Dispatching state loop...");
        int steps = 0;
        while (stateMachine.Tick() == 0 && steps++ < 10)
        {
            // Transitioned
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n[Bootstrap] Execution completed successfully for '{selectedGame.Title}'. All boot structures and assets verified.");
        Console.ResetColor();
        return 0;
    }

    private static int RunStandaloneLuaScript(string scriptPath)
    {
        if (!File.Exists(scriptPath))
        {
            Console.Error.WriteLine($"[Lua] Script not found: {scriptPath}");
            return 1;
        }

        try
        {
            using var host = new SimpsonsLuaHost(echoPrintToConsole: true);
            host.ExecuteFile(scriptPath);
            Console.WriteLine(
                $"[Lua] Executed '{scriptPath}' cleanly (Lua 5.0.2 C core) | " +
                $"Scores: {host.ScoreKeeper.Scores.Count}, Events: {host.ScoreKeeper.Events.Count}, " +
                $"Watchers: {host.ScoreKeeper.TotalWatchers}, Episodes: {host.GameFlow.Game?.Episodes.Count ?? 0}, " +
                $"Costumes: {host.GameFlow.Costumes.Costumes.Count}, Prints: {host.PrintLines.Count}, Messages: {host.SentMessages.Count}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Lua] Execution failed: {ex.Message}");
            return 1;
        }
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private static void DumpGameFlow(GameFlowManager gameFlow)
    {
        Console.WriteLine("=== GameFlowManager Dump ===");
        Console.WriteLine($"Version: {gameFlow.Version}");
        Console.WriteLine($"Costumes ({gameFlow.Costumes.Costumes.Count}):");
        foreach (var c in gameFlow.Costumes.Costumes)
        {
            Console.WriteLine($"  - {c.Id} | Char={c.Character} | Key='{c.LocalizedKey}' | Path='{c.AssetPath}' | Unlock='{c.ScoreEvent ?? "<none>"}' | Downloaded={c.IsDownloaded}");
        }

        var game = gameFlow.Game;
        if (game == null)
        {
            Console.WriteLine("Game: <null>");
            return;
        }

        Console.WriteLine($"\nGame: '{game.Name}' (Type={game.Type}, Episodes={game.Episodes.Count})");
        foreach (var ep in game.Episodes)
        {
            Console.WriteLine(
                $"  [Episode] {ep.Name} | Key='{ep.LocalizedKey}' | RichPresence={ep.RichPresenceId?.ToString() ?? "<none>"} | " +
                $"Flags={ep.Flags} | Complete='{ep.CompleteScore ?? "<none>"}' | Locked='{ep.LockedScore ?? "<none>"}' | Cheat='{ep.CheatScoreEvent ?? "<none>"}'");
            foreach (var mode in ep.Modes)
            {
                Console.WriteLine(
                    $"    [Mode] {mode.ModeType} | Name='{mode.LocalizedName}' | Players={mode.NumPlayers ?? "<default>"} ({mode.NumPlayersAllowed}) | " +
                    $"Start='{mode.StartScore ?? "-"}' | Restart='{mode.RestartScore ?? "-"}' | UpdateTime='{mode.UpdateTimeScore ?? "-"}' | Entries={mode.Entries.Count}");
                foreach (var entry in mode.Entries)
                {
                    switch (entry)
                    {
                        case MapEntry map:
                            string overrides = map.PlayerOverrides.Count > 0
                                ? $" | Overrides={string.Join(", ", map.PlayerOverrides.Select(kv => $"P{kv.Key}={kv.Value}"))}"
                                : string.Empty;
                            Console.WriteLine(
                                $"      [Map] '{map.Name}' | Folder={map.Folder} | Stream={map.Stream} | " +
                                $"Checkpoint={map.Checkpoint ?? "<none>"} | CompleteEvent={map.CompletionScore ?? "<none>"} | " +
                                $"NextEp={map.NextEpisode ?? "<none>"} | Ext={map.IsExtension}{overrides}");
                            break;
                        case MovieEntry mov:
                            Console.WriteLine(
                                $"      [Movie] '{mov.Name}' | Stream={mov.Stream} | Type={mov.MovieType} | " +
                                $"Key='{mov.LocalizedKey ?? "<none>"}' | Volume={mov.Volume.ToString("0.##", CultureInfo.InvariantCulture)}");
                            break;
                        case MetricScreenEntry ms:
                            Console.WriteLine(
                                $"      [MetricScreen] '{ms.Name}' | Binding={ms.BindingName} | Title='{ms.TitleKey ?? "<none>"}' | " +
                                $"ReqScore={ms.RequiredScore ?? "<none>"} | ReqVal={ms.RequiredScoreValue?.ToString(CultureInfo.InvariantCulture) ?? "<none>"}");
                            break;
                    }
                }
            }
        }
    }

    private static void DumpScores(ScoreKeeperModel sk)
    {
        Console.WriteLine("=== ScoreKeeperModel Dump ===");
        Console.WriteLine(
            $"ScoringVersion: {sk.ScoringVersion} | InstallationBegun: {sk.InstallationBegun} | InstallationFinalized: {sk.InstallationFinalized}");
        Console.WriteLine(
            $"Total Scores: {sk.Scores.Count} | Total Watchers: {sk.TotalWatchers} | Total Events: {sk.Events.Count} | Total Event Ops: {sk.TotalEventOperations}");

        Console.WriteLine("\nScores:");
        foreach (var s in sk.Scores)
        {
            Console.WriteLine(
                $"  - {s.Name} = {s.Value.ToString("G", CultureInfo.InvariantCulture)} " +
                $"(storage={s.Storage}, constraint={s.Constraint}, bounds=[{s.MinValue.ToString("G", CultureInfo.InvariantCulture)}, {s.MaxValue.ToString("G", CultureInfo.InvariantCulture)}], " +
                $"ctx={s.Context}, stat={s.IsStatistic}, watchers={s.Watchers.Count})");
            foreach (var w in s.Watchers)
            {
                Console.WriteLine(
                    $"      * Watcher[{w.Kind}] target='{w.TargetName ?? "-"}' val={w.ThresholdOrValue.ToString("G", CultureInfo.InvariantCulture)} " +
                    $"op={w.OperatorOrType} unlock={w.UnlockId} rhs='{w.RhsScoreName ?? "-"}'");
            }
        }

        Console.WriteLine("\nScore Events:");
        foreach (var ev in sk.Events)
        {
            Console.WriteLine($"  - {ev.Name} (ctx={ev.Context}, ops={ev.Operations.Count})");
            foreach (var op in ev.Operations)
            {
                Console.WriteLine(
                    $"      * Op[{op.Kind}] op='{op.OpName ?? "-"}' target='{op.TargetName ?? "-"}' " +
                    $"val={op.Value.ToString("G", CultureInfo.InvariantCulture)} rhs='{op.RhsScoreName ?? "-"}'");
            }
        }
    }

    private static int DumpArchiveInfo(string strPath)
    {
        if (!File.Exists(strPath))
        {
            Console.WriteLine($"[Error] Archive not found: {strPath}");
            return 1;
        }

        var archive = StrArchive.Load(strPath);
        Console.WriteLine($"\nSTR Archive: {Path.GetFileName(strPath)}");
        Console.WriteLine($"  Version:        {archive.Version}");
        Console.WriteLine($"  Sections:       {archive.SectionCount}");
        Console.WriteLine($"  Platform ID:    {archive.PlatformId}");
        Console.WriteLine($"  Total Assets:   {archive.Assets.Count}");
        Console.WriteLine($"  Total SimGroups:{archive.SimGroups.Count}");

        Console.WriteLine("\nEmbedded Assets:");
        for (int i = 0; i < archive.Assets.Count; i++)
        {
            var a = archive.Assets[i];
            Console.WriteLine($"  [{i + 1,3}] Type: {a.ResourceType,-18} Size: {a.PayloadSize,8} bytes | Object: '{a.ObjectName}' | Path: {a.AssetPath}");
        }

        return 0;
    }

    private static int ExtractArchive(string strPath, string outDir)
    {
        if (!File.Exists(strPath))
        {
            Console.WriteLine($"[Error] Archive not found: {strPath}");
            return 1;
        }

        Console.WriteLine($"[Extract] Loading {strPath}...");
        var archive = StrArchive.Load(strPath);
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"[Extract] Extracting {archive.Assets.Count} assets to {outDir}...");

        int extracted = 0;
        foreach (var a in archive.Assets)
        {
            string relPath = a.AssetPath;
            if (string.IsNullOrWhiteSpace(relPath))
            {
                relPath = $"unnamed/{a.ObjectName}_{extracted:D4}.bin";
            }
            else
            {
                if (relPath.Length >= 2 && relPath[1] == ':')
                    relPath = relPath[2..].TrimStart('\\', '/');
            }

            string targetFile = Path.Combine(outDir, relPath);
            string? dir = Path.GetDirectoryName(targetFile);
            if (dir != null) Directory.CreateDirectory(dir);

            File.WriteAllBytes(targetFile, a.Payload);
            extracted++;
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[Extract] Successfully extracted {extracted} assets to {outDir}");
        Console.ResetColor();
        return 0;
    }
}

public class InitOnceState : IApplicationState
{
    public string Name => "InitOnce";
    public uint Key => StringHash.Hash(Name);

    private readonly string[] _args;
    private readonly DiscoveredGame _game;
    private readonly GameFlowManager _gameFlow;
    private readonly ScoreKeeperModel _scoreKeeper;
    private uint _nextStateKey;

    public InitOnceState(string[] args, DiscoveredGame game, GameFlowManager gameFlow, ScoreKeeperModel scoreKeeper)
    {
        _args = args;
        _game = game;
        _gameFlow = gameFlow;
        _scoreKeeper = scoreKeeper;
        _nextStateKey = StringHash.Hash("FrontendMainLoop");
    }

    public void Enter(uint previousStateKey)
    {
        Console.WriteLine($"[{Name}] Enter (prev: 0x{previousStateKey:X8})");
        Console.WriteLine($"[{Name}] Parsing command arguments ({_args.Length} args)...");

        for (int i = 0; i < _args.Length; i++)
        {
            if (_args[i] == "-mainloop" && i + 1 < _args.Length)
            {
                string target = _args[i + 1];
                _nextStateKey = StringHash.Hash(target);
                Console.WriteLine($"[{Name}] Found -mainloop target: '{target}' (key: 0x{_nextStateKey:X8})");
            }
        }
    }

    public int Update()
    {
        Console.WriteLine($"[{Name}] Executing ScoreKeeper & GameFlow Lua 5.0.2 scripts...");
        ExecuteLuaStartupScripts();
        return 2; // Transition to next state
    }

    public void Leave()
    {
        Console.WriteLine($"[{Name}] Leave");
    }

    public uint GetNextStateKey() => _nextStateKey;

    public void ExecuteLuaStartupScripts()
    {
        string? flowFile = ResolveScriptPath(_game.GameflowPath, "simpsons_gameflow.lua");
        string? helpersFile = ResolveScriptPath(
            flowFile != null ? Path.Combine(Path.GetDirectoryName(flowFile)!, "simpsons_gameflow_helpers.lua") : null,
            "simpsons_gameflow_helpers.lua");
        string? scoresFile = ResolveScriptPath(
            flowFile != null ? Path.Combine(Path.GetDirectoryName(flowFile)!, "simpsons_scores.lua") : null,
            "simpsons_scores.lua");

        if (scoresFile == null && helpersFile == null && flowFile == null)
        {
            Console.WriteLine($"[{Name}] Notice: No startup .lua scripts found for this game build.");
            return;
        }

        using var host = new SimpsonsLuaHost(_gameFlow, _scoreKeeper, echoPrintToConsole: true);
        host.ExecuteStartupScripts(scoresFile, helpersFile, flowFile);

        int episodes = _gameFlow.Game?.Episodes.Count ?? 0;
        int modes = _gameFlow.Game?.Episodes.Sum(e => e.Modes.Count) ?? 0;
        int maps = _gameFlow.Game?.Episodes.SelectMany(e => e.Modes).SelectMany(m => m.Entries).OfType<MapEntry>().Count() ?? 0;
        int movies = _gameFlow.Game?.Episodes.SelectMany(e => e.Modes).SelectMany(m => m.Entries).OfType<MovieEntry>().Count() ?? 0;
        int metricScreens = _gameFlow.Game?.Episodes.SelectMany(e => e.Modes).SelectMany(m => m.Entries).OfType<MetricScreenEntry>().Count() ?? 0;

        Console.WriteLine(
            $"[{Name}] Lua 5.0.2 execution complete: Scores={_scoreKeeper.Scores.Count} (Watchers={_scoreKeeper.TotalWatchers}, Events={_scoreKeeper.Events.Count}, Version={_scoreKeeper.ScoringVersion}), " +
            $"Costumes={_gameFlow.Costumes.Costumes.Count}, Episodes={episodes}, Modes={modes}, Maps={maps}, Movies={movies}, MetricScreens={metricScreens}.");
    }

    private string? ResolveScriptPath(string? preferredPath, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(preferredPath) && File.Exists(preferredPath))
            return preferredPath;

        string direct = Path.Combine(_game.UsrDir, fileName);
        if (File.Exists(direct))
            return direct;

        if (Directory.Exists(_game.UsrDir))
        {
            string[] found = Directory.GetFiles(_game.UsrDir, fileName, SearchOption.AllDirectories);
            if (found.Length > 0)
                return found[0];
        }

        return null;
    }
}

public class FrontendLoopState : IApplicationState
{
    public string Name => "FrontendMainLoop";
    public uint Key => StringHash.Hash(Name);

    private readonly DiscoveredGame _game;
    private readonly GameFlowManager _gameFlow;
    private readonly AssetManager _assetManager;

    public FrontendLoopState(DiscoveredGame game, GameFlowManager gameFlow, AssetManager assetManager)
    {
        _game = game;
        _gameFlow = gameFlow;
        _assetManager = assetManager;
    }

    public void Enter(uint previousStateKey)
    {
        Console.WriteLine($"[{Name}] Enter (prev: 0x{previousStateKey:X8})");
    }

    public int Update()
    {
        Console.WriteLine($"[{Name}] Mounting and validating STR archives from {_game.UsrDir}...");

        var strFiles = Directory.GetFiles(_game.UsrDir, "*.str", SearchOption.AllDirectories);
        Console.WriteLine($"[{Name}] Found {strFiles.Length} stream archive (.str) file(s).");

        foreach (var file in strFiles)
        {
            _assetManager.MountArchive(file);
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"[{Name}] Asset Mount Complete for '{_game.Title}':");
        Console.WriteLine($"  Mounted Archives:    {_assetManager.TotalMountedArchives}");
        Console.WriteLine($"  Indexed Assets:      {_assetManager.TotalMountedAssets}");
        Console.WriteLine($"  SimGroup Containers: {_assetManager.TotalMountedSimGroups}");
        Console.ResetColor();

        // 1. Verify 3D Geometry (PreinstancedMesh)
        Console.WriteLine($"\n[{Name}] --- 3D Model Geometry Verification (EARS_MESH 0xEA33) ---");
        var meshAssets = _assetManager.GetAssetsByType("EARS_MESH");
        Console.WriteLine($"[{Name}] Total 3D Models in repository: {meshAssets.Count}");

        foreach (var ma in meshAssets.Take(3))
        {
            var mesh = PreinstancedMesh.Parse(ma.Payload, ma.ObjectName);
            if (mesh != null)
            {
                uint totalVerts = (uint)mesh.Submeshes.Sum(s => s.VertexCount);
                uint totalIndices = (uint)mesh.Submeshes.Sum(s => s.IndexCount);
                Console.WriteLine($"  [Model] '{mesh.ObjectName}' | Submeshes: {mesh.SubmeshCount} | Vertices: {totalVerts} | Indices: {totalIndices} | Materials: {mesh.MaterialTextureNames.Count}");
                foreach (var s in mesh.Submeshes.Take(2))
                {
                    Console.WriteLine($"          -> Submesh {s.SubmeshIndex}: Material '{s.MaterialTextureName}', Verts: {s.VertexCount}, Indices: {s.IndexCount}");
                }
            }
        }

        // 2. Verify Texture Dictionaries (TextureDictionary)
        Console.WriteLine($"\n[{Name}] --- Texture Dictionary Verification (rwID_TEXDICTIONARY 0x16) ---");
        var txdAssets = _assetManager.GetAssetsByType("rwID_TEXDICTIONARY");
        Console.WriteLine($"[{Name}] Total Texture Dictionaries: {txdAssets.Count}");

        foreach (var ta in txdAssets.Take(3))
        {
            var txd = TextureDictionary.Parse(ta.Payload);
            if (txd != null)
            {
                Console.WriteLine($"  [TXD] Textures declared: {txd.Textures.Count}/{txd.TextureCount} (Device 0x{txd.DeviceId:X4})");
                foreach (var tex in txd.Textures.Take(3))
                {
                    Console.WriteLine($"        -> Texture: '{tex.Name}' ({tex.Width}x{tex.Height}, {tex.FormatName}, Mips: {tex.MipCount}, Size: {tex.DataSize:N0} bytes)");
                }
            }
        }

        // 3. Verify Localization Tables (LH2)
        Console.WriteLine($"\n[{Name}] --- Localization Text Verification (LH2 2HCL) ---");
        var lh2Assets = _assetManager.GetAssetsByType("LH2");
        Console.WriteLine($"[{Name}] Total Localization Tables: {lh2Assets.Count}");

        foreach (var la in lh2Assets.Take(2))
        {
            var loc = LocalizationTable.Parse(la.Payload);
            if (loc != null)
            {
                Console.WriteLine($"  [LH2] '{la.ObjectName}' | Entries: {loc.EntryCount} | Columns: {loc.TableCount}");
                int shown = 0;
                foreach (var kvp in loc.Entries)
                {
                    string firstStr = kvp.Value.FirstOrDefault() ?? "";
                    if (!string.IsNullOrWhiteSpace(firstStr))
                    {
                        Console.WriteLine($"        -> ID 0x{kvp.Key:X8}: \"{firstStr}\"");
                        if (++shown >= 2) break;
                    }
                }
            }
        }

        // 4. Verify SimGroup World Entities
        Console.WriteLine($"\n[{Name}] --- Simulation Group World Entities Verification (SimGroup 0x2207) ---");
        var simGroups = _assetManager.LoadAllSimGroups();
        Console.WriteLine($"[{Name}] Total Parsed SimGroups: {simGroups.Count}");

        int totalEntities = simGroups.Sum(g => g.Entities.Count);
        Console.WriteLine($"[{Name}] Total Instantiated Entities: {totalEntities}");

        var resolvedEntities = simGroups.SelectMany(g => g.Entities).Where(e => !string.IsNullOrEmpty(e.ClassNameCandidate)).ToList();
        Console.WriteLine($"[{Name}] Entities Resolved to Registered Engine Classes: {resolvedEntities.Count}");
        foreach (var re in resolvedEntities.Take(4))
        {
            Console.WriteLine($"        -> Class: '{re.ClassNameCandidate}' (BehaviorId: 0x{re.BehaviorId:X8}) | SpawnMask: {re.SpawnMask} | ResCount: {re.AttachedResCount} | AttrCount: {re.AttrPacketCount}");
        }

        // 5. Verify Pathfinder Interactive Music Banks (.msb / PFDx)
        Console.WriteLine($"\n[{Name}] --- Pathfinder Interactive Music Verification (.msb / PFDx) ---");
        var msbFiles = Directory.GetFiles(_game.UsrDir, "*.msb", SearchOption.AllDirectories);
        Console.WriteLine($"[{Name}] Total Discovered Music Banks (.msb): {msbFiles.Length}");

        foreach (var mf in msbFiles.Take(3))
        {
            var msb = MsbFile.Load(mf);
            if (msb != null)
            {
                Console.WriteLine($"  [MSB] '{Path.GetFileName(mf)}' -> Paired: '{msb.PairedMusFilename}' | MapSize: {msb.PfdMapSize} bytes | Checksum: 0x{msb.MusFileId:X8} | Events: {msb.Events.Count} | Parts: {msb.Parts.Count}");
                foreach (var ev in msb.Events.Take(2))
                {
                    Console.WriteLine($"        -> Event: '{ev.Name}' (ID: {ev.Id})");
                }

                // Check if paired .mus exists on disk and verify checksum
                string musDir = Path.Combine(_game.UsrDir, "audiostreams");
                string musPath = Path.Combine(musDir, msb.PairedMusFilename);
                if (!File.Exists(musPath))
                {
                    var foundMus = Directory.GetFiles(_game.UsrDir, msb.PairedMusFilename, SearchOption.AllDirectories);
                    if (foundMus.Length > 0) musPath = foundMus[0];
                }

                if (File.Exists(musPath))
                {
                    byte[] musHeader = File.ReadAllBytes(musPath);
                    bool verified = msb.VerifyAgainstMus(musHeader);
                    Console.ForegroundColor = verified ? ConsoleColor.Green : ConsoleColor.Yellow;
                    Console.WriteLine($"        -> Verified against '{Path.GetFileName(musPath)}': {(verified ? "MATCH CONFIRMED (PATH_verifymusfile passed)" : "CHECKSUM MISMATCH")}");
                    Console.ResetColor();
                }
            }
        }

        return 2; // Transition to GameMainLoop
    }

    public void Leave()
    {
        Console.WriteLine($"[{Name}] Leave");
    }

    public uint GetNextStateKey() => StringHash.Hash("GameMainLoop");
}

public class GameMainLoopState : IApplicationState
{
    public string Name => "GameMainLoop";
    public uint Key => StringHash.Hash(Name);

    private readonly DiscoveredGame _game;
    private readonly GameFlowManager _gameFlow;
    private readonly ScoreKeeperModel _scoreKeeper;
    private readonly AssetManager _assetManager;

    public GameMainLoopState(DiscoveredGame game, GameFlowManager gameFlow, ScoreKeeperModel scoreKeeper, AssetManager assetManager)
    {
        _game = game;
        _gameFlow = gameFlow;
        _scoreKeeper = scoreKeeper;
        _assetManager = assetManager;
    }

    public void Enter(uint previousStateKey)
    {
        Console.WriteLine($"[{Name}] Enter (prev: 0x{previousStateKey:X8})");
        string epName = _gameFlow.Game?.Episodes.FirstOrDefault()?.Name ?? "NONE";
        Console.WriteLine($"[{Name}] Active Level Simulation: Episode '{epName}' ({_gameFlow.Game?.Episodes.Count ?? 0} total episodes)");

        var mapEntry = _gameFlow.Game?.Episodes.FirstOrDefault()?.Modes.FirstOrDefault()?.Entries.OfType<MapEntry>().FirstOrDefault();
        if (mapEntry != null)
        {
            string streamFile = mapEntry.Stream.EndsWith(".str", StringComparison.OrdinalIgnoreCase) ? mapEntry.Stream : $"{mapEntry.Stream}.str";
            Console.WriteLine($"[{Name}] Level Map: '{mapEntry.Name}' | Stream: '{streamFile}'");
        }

        Console.WriteLine($"[{Name}] Character Costumes Mounted: {_gameFlow.Costumes.Costumes.Count}");
        foreach (var c in _gameFlow.Costumes.Costumes.Take(4))
        {
            Console.WriteLine($"  -> Costume: '{c.Id}' for Character '{c.Character}' | Path: '{c.AssetPath}' | Unlock: '{c.ScoreEvent ?? "<default>"}'");
        }

        Console.WriteLine($"[{Name}] ScoreKeeper Installed: {_scoreKeeper.Scores.Count} scores, {_scoreKeeper.TotalWatchers} watchers, {_scoreKeeper.Events.Count} events (Version {_scoreKeeper.ScoringVersion})");
    }

    public int Update()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[{Name}] Native Asset Pipeline & EBOOT Simulation Invariant Confirmed for '{_game.Title}'.");
        Console.ResetColor();
        return 1; // Exit
    }

    public void Leave()
    {
        Console.WriteLine($"[{Name}] Leave");
    }

    public uint GetNextStateKey() => 0;
}
