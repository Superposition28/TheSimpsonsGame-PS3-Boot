using TheSimpsonsGame.Boot.GameFlow;

namespace TheSimpsonsGame.Boot.Scripting;

/// <summary>
/// Registers all verified GameFlow and CostumeRegistry bindings from <c>080_lua_bindings_catalog.json</c>:
/// <c>CostumeRegistry</c>, <c>GameFlowPkgBase</c>, <c>GamePkg</c>, <c>EpisodePkg</c>, <c>MapPkg</c>,
/// <c>MoviePkg</c>, <c>ModePkg</c>, <c>MetricScreenPkg</c>, <c>GameFlowManager</c>, and all 18
/// <c>CONTEXT_EPISODE_*</c> constants.
/// </summary>
internal static class GameFlowBindings
{
    private static readonly (string Name, int Value)[] EpisodeContextConstants =
    [
        ("CONTEXT_EPISODE_CHOCOLATE", 0),
        ("CONTEXT_EPISODE_BARTMAN", 1),
        ("CONTEXT_EPISODE_80BITES", 2),
        ("CONTEXT_EPISODE_TREEHUGGER", 3),
        ("CONTEXT_EPISODE_MOBRULES", 4),
        ("CONTEXT_EPISODE_CHEATERCHEATER", 5),
        ("CONTEXT_EPISODE_DOLPHIN", 6),
        ("CONTEXT_EPISODE_DONUT", 7),
        ("CONTEXT_EPISODE_SPRINGFIELDSTOODSTILL", 8),
        ("CONTEXT_EPISODE_BARGAINBIN", 9),
        ("CONTEXT_EPISODE_NEVERQUEST", 10),
        ("CONTEXT_EPISODE_GRANDTHEFTSCRATCHY", 11),
        ("CONTEXT_EPISODE_MEDALOFHOMER", 12),
        ("CONTEXT_EPISODE_HAPPYFUNFUN", 13),
        ("CONTEXT_EPISODE_RHYMESWITHCOMPLAINING", 14),
        ("CONTEXT_EPISODE_MEETTHYPLAYER", 15),
        ("CONTEXT_EPISODE_SPRINGFIELD_HUB", 16),
        ("CONTEXT_EPISODE_GAME_HUB", 17)
    ];

    public static void Register(ToluaRuntime tolua, GameFlowManager gameFlow)
    {
        foreach (var (name, value) in EpisodeContextConstants)
        {
            tolua.SetGlobalNumber(name, value);
        }

        // CostumeRegistry (0x00281C10)
        tolua.DefineClass("CostumeRegistry")
            .AddMethod("GetCostumeRegistry", v =>
            {
                tolua.PushObject(gameFlow.Costumes, "CostumeRegistry");
                return 1;
            })
            .AddMethod("RegisterCostume", v =>
            {
                var reg = tolua.CheckObject<CostumeRegistry>(1, "CostumeRegistry");
                string id = v.CheckString(2);
                string character = v.CheckString(3);
                string localizedKey = v.OptString(4) ?? string.Empty;
                string assetPath = v.CheckString(5);
                string? unlockScore = v.OptString(6);
                reg.RegisterCostume(id, character, localizedKey, assetPath, unlockScore, isDownloaded: false);
                return 0;
            })
            .AddMethod("RegisterDownloadedCostume", v =>
            {
                var reg = tolua.CheckObject<CostumeRegistry>(1, "CostumeRegistry");
                string id = v.CheckString(2);
                string character = v.CheckString(3);
                string localizedKey = v.OptString(4) ?? string.Empty;
                string assetPath = v.CheckString(5);
                string? unlockScore = v.OptString(6);
                reg.RegisterCostume(id, character, localizedKey, assetPath, unlockScore, isDownloaded: true);
                return 0;
            })
            .Commit();

        // GameFlowPkgBase (0x0038F6E4)
        tolua.DefineClass("GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .Commit();

        // GamePkg : GameFlowPkgBase
        tolua.DefineClass("GamePkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string name = v.CheckString(start);
                string gameType = v.CheckString(start + 1);
                tolua.PushObject(new GamePkg { Name = name, Type = gameType }, "GamePkg");
                return 1;
            })
            .AddMethod("AddEpisode", v =>
            {
                var game = tolua.CheckObject<GamePkg>(1, "GamePkg");
                var ep = tolua.CheckObject<EpisodePkg>(2, "EpisodePkg");
                game.Episodes.Add(ep);
                return 0;
            })
            .AddMethod("FindEpisode", v =>
            {
                var game = tolua.CheckObject<GamePkg>(1, "GamePkg");
                string name = v.CheckString(2);
                var ep = game.FindEpisode(name);
                tolua.PushObject(ep, "EpisodePkg");
                return 1;
            })
            .Commit();

        // EpisodePkg : GameFlowPkgBase
        tolua.DefineClass("EpisodePkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string name = v.CheckString(start);
                string? localizedKey = v.OptString(start + 1);
                string? completeScore = v.OptString(start + 2);
                string? lockedScore = v.OptString(start + 3);
                tolua.PushObject(new EpisodePkg
                {
                    Name = name,
                    LocalizedKey = localizedKey,
                    CompleteScore = completeScore,
                    LockedScore = lockedScore
                }, "EpisodePkg");
                return 1;
            })
            .AddMethod("AddEntry", v =>
            {
                var ep = tolua.CheckObject<EpisodePkg>(1, "EpisodePkg");
                var entry = tolua.CheckObject<GameFlowPkgBase>(2, "GameFlowPkgBase");
                if (entry is ModePkg mode)
                {
                    ep.Modes.Add(mode);
                }
                else
                {
                    ep.ExtraEntries.Add(entry);
                }
                return 0;
            })
            .AddMethod("SetCheatScoreEventName", v =>
            {
                var ep = tolua.CheckObject<EpisodePkg>(1, "EpisodePkg");
                ep.CheatScoreEvent = v.OptString(2);
                return 0;
            })
            .AddMethod("DisableQuit", SetEpisodeFlag(tolua, EpisodeFlags.DisableQuit))
            .AddMethod("SetDefault", SetEpisodeFlag(tolua, EpisodeFlags.Default))
            .AddMethod("SetRoot", SetEpisodeFlag(tolua, EpisodeFlags.Root))
            .AddMethod("SetRestorePlayerPositions", SetEpisodeFlag(tolua, EpisodeFlags.RestorePlayerPositions))
            .AddMethod("SetSpawnDefaultPlayers", SetEpisodeFlag(tolua, EpisodeFlags.SpawnDefaultPlayers))
            .AddMethod("SetLastEpisode", SetEpisodeFlag(tolua, EpisodeFlags.LastEpisode))
            .AddMethod("SetBusStopFail", SetEpisodeFlag(tolua, EpisodeFlags.BusStopFail))
            .AddMethod("SetHidden", SetEpisodeFlag(tolua, EpisodeFlags.Hidden))
            .AddMethod("SetDownloaded", SetEpisodeFlag(tolua, EpisodeFlags.Downloaded))
            .AddMethod("SetAlwaysResetControlledPlayerArray", SetEpisodeFlag(tolua, EpisodeFlags.AlwaysResetControlledPlayerArray))
            .AddMethod("SetReplayDisabled", SetEpisodeFlag(tolua, EpisodeFlags.ReplayDisabled))
            .AddMethod("SetRichPresenceID", v =>
            {
                var ep = tolua.CheckObject<EpisodePkg>(1, "EpisodePkg");
                ep.RichPresenceId = v.CheckInt(2);
                return 0;
            })
            .Commit();

        // MapPkg : GameFlowPkgBase
        tolua.DefineClass("MapPkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string mapName = v.CheckString(start);
                string folder = v.CheckString(start + 1);
                string stream = v.CheckString(start + 2);
                tolua.PushObject(new MapEntry
                {
                    Name = mapName,
                    Folder = folder,
                    Stream = stream
                }, "MapPkg");
                return 1;
            })
            .AddMethod("SetCheckpoint", v =>
            {
                var map = tolua.CheckObject<MapEntry>(1, "MapPkg");
                map.Checkpoint = v.OptString(2);
                return 0;
            })
            .AddMethod("SetNextEpisode", v =>
            {
                var map = tolua.CheckObject<MapEntry>(1, "MapPkg");
                map.NextEpisode = v.CheckString(2);
                return 0;
            })
            .AddMethod("SetCompletionScoreEvent", v =>
            {
                var map = tolua.CheckObject<MapEntry>(1, "MapPkg");
                map.CompletionScore = v.CheckString(2);
                return 0;
            })
            .AddMethod("SetPlayerOverride", v =>
            {
                var map = tolua.CheckObject<MapEntry>(1, "MapPkg");
                int slot = v.CheckInt(2);
                string playerName = v.CheckString(3);
                map.PlayerOverrides[slot] = playerName;
                return 0;
            })
            .AddMethod("MarkAsExtension", v =>
            {
                var map = tolua.CheckObject<MapEntry>(1, "MapPkg");
                map.IsExtension = true;
                return 0;
            })
            .Commit();

        // MoviePkg : GameFlowPkgBase
        tolua.DefineClass("MoviePkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string movieName = v.CheckString(start);
                string stream = v.CheckString(start + 1);
                string movieType = v.CheckString(start + 2);
                tolua.PushObject(new MovieEntry
                {
                    Name = movieName,
                    Stream = stream,
                    MovieType = movieType
                }, "MoviePkg");
                return 1;
            })
            .AddMethod("SetLocalizedKey", v =>
            {
                var movie = tolua.CheckObject<MovieEntry>(1, "MoviePkg");
                movie.LocalizedKey = v.OptString(2);
                return 0;
            })
            .AddMethod("SetMovieVolume", v =>
            {
                var movie = tolua.CheckObject<MovieEntry>(1, "MoviePkg");
                movie.Volume = v.CheckNumber(2);
                return 0;
            })
            .Commit();

        // ModePkg : GameFlowPkgBase
        tolua.DefineClass("ModePkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string modeType = v.CheckString(start);
                tolua.PushObject(new ModePkg { ModeType = modeType }, "ModePkg");
                return 1;
            })
            .AddMethod("AddEntry", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                var entry = tolua.CheckObject<ModeEntry>(2, "GameFlowPkgBase");
                mode.Entries.Add(entry);
                return 0;
            })
            .AddMethod("SetLocalizedName", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                mode.LocalizedName = v.OptString(2);
                return 0;
            })
            .AddMethod("SetCompletionScoreEvent", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                mode.CompletionScore = v.OptString(2);
                return 0;
            })
            .AddMethod("SetStartScoreEvent", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                mode.StartScore = v.OptString(2);
                return 0;
            })
            .AddMethod("SetRestartScoreEvent", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                mode.RestartScore = v.OptString(2);
                return 0;
            })
            .AddMethod("SetUpdateTimeScoreEvent", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                mode.UpdateTimeScore = v.OptString(2);
                return 0;
            })
            .AddMethod("SetNumPlayersAllowed", v =>
            {
                var mode = tolua.CheckObject<ModePkg>(1, "ModePkg");
                string modeStr = v.CheckString(2);
                mode.NumPlayers = modeStr;
                mode.NumPlayersAllowed = modeStr switch
                {
                    "GameMode_TwoPlayer" => 2,
                    "GameMode_OnePlayer" => 1,
                    _ => int.TryParse(modeStr, out int n) ? n : 1
                };
                return 0;
            })
            .Commit();

        // MetricScreenPkg : GameFlowPkgBase
        tolua.DefineClass("MetricScreenPkg", "GameFlowPkgBase")
            .AddMethod("delete", v => DeletePkg(tolua, v))
            .AddMethod("New", v =>
            {
                int start = StaticArgStart(v);
                string name = v.CheckString(start);
                string bindingName = v.CheckString(start + 1);
                string titleKey = v.OptString(start + 2) ?? string.Empty;
                tolua.PushObject(new MetricScreenEntry
                {
                    Name = name,
                    BindingName = bindingName,
                    TitleKey = titleKey
                }, "MetricScreenPkg");
                return 1;
            })
            .AddMethod("AddMetric", v =>
            {
                var screen = tolua.CheckObject<MetricScreenEntry>(1, "MetricScreenPkg");
                string scoreName = v.CheckString(2);
                string metricLabel = v.CheckString(3);
                screen.Metrics.Add((scoreName, metricLabel));
                return 0;
            })
            .AddMethod("SetRequiredScore", v =>
            {
                var screen = tolua.CheckObject<MetricScreenEntry>(1, "MetricScreenPkg");
                screen.RequiredScore = v.CheckString(2);
                return 0;
            })
            .AddMethod("SetRequiredScoreValue", v =>
            {
                var screen = tolua.CheckObject<MetricScreenEntry>(1, "MetricScreenPkg");
                screen.RequiredScoreValue = v.CheckNumber(2);
                return 0;
            })
            .Commit();

        // GameFlowManager (0x0038F2F8..0x0038F5F0)
        tolua.DefineClass("GameFlowManager")
            .AddMethod("GetGameFlowManager", v =>
            {
                tolua.PushObject(gameFlow, "GameFlowManager");
                return 1;
            })
            .AddMethod("SetGameFlowVersion", v =>
            {
                var mgr = tolua.CheckObject<GameFlowManager>(1, "GameFlowManager");
                mgr.Version = v.CheckInt(2);
                return 0;
            })
            .AddMethod("SetGame", v =>
            {
                var mgr = tolua.CheckObject<GameFlowManager>(1, "GameFlowManager");
                var game = tolua.OptObject<GamePkg>(2, "GamePkg");
                mgr.Game = game;
                return 0;
            })
            .AddMethod("GetGame", v =>
            {
                var mgr = tolua.CheckObject<GameFlowManager>(1, "GameFlowManager");
                tolua.PushObject(mgr.Game, "GamePkg");
                return 1;
            })
            .Commit();
    }

    private static int StaticArgStart(LuaVm vm) =>
        (vm.IsTable(1) || vm.IsUserdata(1)) ? 2 : 1;

    private static Func<LuaVm, int> SetEpisodeFlag(ToluaRuntime tolua, EpisodeFlags flag) =>
        v =>
        {
            var ep = tolua.CheckObject<EpisodePkg>(1, "EpisodePkg");
            ep.Flags |= flag;
            return 0;
        };

    private static int DeletePkg(ToluaRuntime tolua, LuaVm vm)
    {
        if (tolua.TryGetObject(1) is GameFlowPkgBase pkg)
        {
            pkg.IsDisposed = true;
        }
        return 0;
    }
}
