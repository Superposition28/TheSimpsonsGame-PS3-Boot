namespace TheSimpsonsGame.Boot.GameFlow;

[Flags]
public enum EpisodeFlags
{
    None = 0,
    DisableQuit = 0x1,
    Default = 0x2,
    Root = 0x4,
    RestorePlayerPositions = 0x8,
    SpawnDefaultPlayers = 0x10,
    LastEpisode = 0x20,
    BusStopFail = 0x40,
    Hidden = 0x80,
    Downloaded = 0x100,
    AlwaysResetControlledPlayerArray = 0x200,
    ReplayDisabled = 0x400
}

public class GameFlowPkgBase
{
    public bool IsDisposed { get; set; }
}

public class CostumeInfo
{
    public required string Id { get; init; }
    public required string Character { get; init; }
    public required string LocalizedKey { get; init; }
    public required string AssetPath { get; init; }
    public string? ScoreEvent { get; init; }
    public bool IsDownloaded { get; init; }
}

public class CostumeRegistry
{
    public List<CostumeInfo> Costumes { get; } = new();

    public void RegisterCostume(string id, string character, string localizedKey, string assetPath, string? scoreEvent = null, bool isDownloaded = false)
    {
        Costumes.Add(new CostumeInfo
        {
            Id = id,
            Character = character,
            LocalizedKey = localizedKey,
            AssetPath = assetPath,
            ScoreEvent = scoreEvent,
            IsDownloaded = isDownloaded
        });
    }
}

public abstract class ModeEntry : GameFlowPkgBase
{
    public required string Name { get; init; }
}

public class MovieEntry : ModeEntry
{
    public required string Stream { get; init; }
    public required string MovieType { get; init; }
    public string? LocalizedKey { get; set; }
    public double Volume { get; set; } = 1.0;
}

public class MapEntry : ModeEntry
{
    public required string Folder { get; init; }
    public required string Stream { get; init; }
    public string? Checkpoint { get; set; }
    public string? CompletionScore { get; set; }
    public string? NextEpisode { get; set; }
    public bool IsExtension { get; set; }
    public Dictionary<int, string> PlayerOverrides { get; } = new();
}

public class MetricScreenEntry : ModeEntry
{
    public required string BindingName { get; init; }
    public string? TitleKey { get; init; }
    public string? RequiredScore { get; set; }
    public double? RequiredScoreValue { get; set; }
    public List<(string ScoreName, string MetricLabel)> Metrics { get; } = new();
}

public class ModePkg : GameFlowPkgBase
{
    public required string ModeType { get; init; }
    public string? LocalizedName { get; set; }
    public string? CompletionScore { get; set; }
    public string? NumPlayers { get; set; }
    public int NumPlayersAllowed { get; set; } = 1;
    public string? StartScore { get; set; }
    public string? RestartScore { get; set; }
    public string? UpdateTimeScore { get; set; }
    public List<ModeEntry> Entries { get; } = new();
}

public class EpisodePkg : GameFlowPkgBase
{
    public required string Name { get; init; }
    public string? LocalizedKey { get; init; }
    public string? CompleteScore { get; init; }
    public string? LockedScore { get; init; }
    public string? CheatScoreEvent { get; set; }
    public int? RichPresenceId { get; set; }
    public EpisodeFlags Flags { get; set; }
    public List<ModePkg> Modes { get; } = new();
    public List<GameFlowPkgBase> ExtraEntries { get; } = new();
}

public class GamePkg : GameFlowPkgBase
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public List<EpisodePkg> Episodes { get; } = new();

    public EpisodePkg? FindEpisode(string name) =>
        Episodes.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));
}

public class GameFlowManager
{
    public int Version { get; set; } = 1;
    public GamePkg? Game { get; set; }
    public CostumeRegistry Costumes { get; } = new();
}
