namespace TheSimpsonsGame.Boot.GameFlow;

public class CostumeInfo
{
    public required string Id { get; init; }
    public required string Character { get; init; }
    public required string LocalizedKey { get; init; }
    public required string AssetPath { get; init; }
    public string? ScoreEvent { get; init; }
}

public class CostumeRegistry
{
    public List<CostumeInfo> Costumes { get; } = new();

    public void RegisterCostume(string id, string character, string localizedKey, string assetPath, string? scoreEvent = null)
    {
        Costumes.Add(new CostumeInfo
        {
            Id = id,
            Character = character,
            LocalizedKey = localizedKey,
            AssetPath = assetPath,
            ScoreEvent = scoreEvent
        });
    }
}

public abstract class ModeEntry
{
    public required string Name { get; init; }
}

public class MovieEntry : ModeEntry
{
    public required string Stream { get; init; }
    public required string MovieType { get; init; }
    public string? LocalizedKey { get; init; }
    public double Volume { get; init; } = 1.0;
}

public class MapEntry : ModeEntry
{
    public required string Folder { get; init; }
    public required string Stream { get; init; }
    public string? Checkpoint { get; init; }
    public string? CompletionScore { get; init; }
}

public class MetricScreenEntry : ModeEntry
{
    public required string BindingName { get; init; }
    public string? TitleKey { get; init; }
}

public class ModePkg
{
    public required string ModeType { get; init; }
    public string? LocalizedName { get; set; }
    public string? CompletionScore { get; set; }
    public string? NumPlayers { get; set; }
    public string? StartScore { get; set; }
    public string? RestartScore { get; set; }
    public string? UpdateTimeScore { get; set; }
    public List<ModeEntry> Entries { get; } = new();
}

public class EpisodePkg
{
    public required string Name { get; init; }
    public string? LocalizedKey { get; init; }
    public string? CompleteScore { get; init; }
    public string? LockedScore { get; init; }
    public string? CheatScoreEvent { get; set; }
    public int? RichPresenceId { get; set; }
    public List<ModePkg> Modes { get; } = new();
}

public class GamePkg
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public List<EpisodePkg> Episodes { get; } = new();
}

public class GameFlowManager
{
    public int Version { get; set; } = 1;
    public GamePkg? Game { get; set; }
    public CostumeRegistry Costumes { get; } = new();
}

