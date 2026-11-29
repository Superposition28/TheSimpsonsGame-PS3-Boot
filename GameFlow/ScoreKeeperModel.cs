namespace TheSimpsonsGame.Boot.GameFlow;

public enum ScoreWatcherKind
{
    Message,
    Event,
    Difference,
    Comparison,
    Unlock
}

public sealed record ScoreWatcherRecord(
    ScoreWatcherKind Kind,
    string? TargetName = null,
    double ThresholdOrValue = 0,
    double SecondaryArg = 0,
    int OperatorOrType = 0,
    int UnlockId = 0,
    string? RhsScoreName = null);

public enum ScoreOperationKind
{
    Numeric,
    Message,
    Event,
    Time
}

public sealed record ScoreOperationRecord(
    ScoreOperationKind Kind,
    string? OpName = null,
    string? TargetName = null,
    double Value = 0,
    string? RhsScoreName = null);

public sealed class ScoreRecord
{
    public required string Name { get; init; }
    public double InitialValue { get; init; }
    public double Value { get; set; }
    public int Context { get; init; }
    public int PersistFlag { get; init; } = 1;
    public double MinValue { get; set; } = -float.MaxValue;
    public double MaxValue { get; set; } = float.MaxValue;
    public string Storage { get; set; } = "local";
    public string Constraint { get; set; } = "none";
    public bool IsStatistic { get; set; }
    public List<ScoreWatcherRecord> Watchers { get; } = new();
}

public sealed class ScoreEventRecord
{
    public required string Name { get; init; }
    public int Context { get; init; }
    public List<ScoreOperationRecord> Operations { get; } = new();
}

/// <summary>
/// Managed representation of EBOOT's <c>ScoreKeeper</c> registry populated by <c>simpsons_scores.lua</c>.
/// </summary>
public sealed class ScoreKeeperModel
{
    private readonly Dictionary<(string Name, int Context), ScoreRecord> _scoresByKey = new();
    private readonly Dictionary<string, ScoreEventRecord> _eventsByName = new(StringComparer.Ordinal);

    public int ScoringVersion { get; set; }
    public bool InstallationBegun { get; set; }
    public bool InstallationFinalized { get; set; }
    public List<ScoreRecord> Scores { get; } = new();
    public List<ScoreEventRecord> Events { get; } = new();
    public List<(string EventName, int Context)> IssuedEvents { get; } = new();

    public int TotalWatchers => Scores.Sum(s => s.Watchers.Count);
    public int TotalEventOperations => Events.Sum(e => e.Operations.Count);

    public ScoreRecord CreateScore(string name, double initialValue, int context = 0, int persistFlag = 1)
    {
        var key = (name, context);
        if (_scoresByKey.TryGetValue(key, out var existing))
        {
            existing.Value = initialValue;
            return existing;
        }

        var record = new ScoreRecord
        {
            Name = name,
            InitialValue = initialValue,
            Value = initialValue,
            Context = context,
            PersistFlag = persistFlag
        };
        _scoresByKey[key] = record;
        Scores.Add(record);
        return record;
    }

    public ScoreRecord? FindScore(string name, int context = 0)
    {
        if (_scoresByKey.TryGetValue((name, context), out var exact))
            return exact;

        return context != 0 && _scoresByKey.TryGetValue((name, 0), out var global) ? global : null;
    }

    public double GetScore(string name, int context = 0)
    {
        return FindScore(name, context)?.Value ?? 0.0;
    }

    public void SetScore(string name, double value, int context = 0)
    {
        var score = FindScore(name, context);
        if (score != null)
        {
            score.Value = Math.Clamp(value, score.MinValue, score.MaxValue);
        }
    }

    public void AddScore(string name, double value, int context = 0)
    {
        var score = FindScore(name, context);
        if (score != null)
        {
            score.Value = Math.Clamp(score.Value + value, score.MinValue, score.MaxValue);
        }
    }

    public void SubtractScore(string name, double value, int context = 0)
    {
        AddScore(name, -value, context);
    }

    public void MultiplyScore(string name, double value, int context = 0)
    {
        var score = FindScore(name, context);
        if (score != null)
        {
            score.Value = Math.Clamp(score.Value * value, score.MinValue, score.MaxValue);
        }
    }

    public ScoreEventRecord CreateScoreEvent(string name, int context = 0)
    {
        if (_eventsByName.TryGetValue(name, out var existing))
            return existing;

        var ev = new ScoreEventRecord
        {
            Name = name,
            Context = context
        };
        _eventsByName[name] = ev;
        Events.Add(ev);
        return ev;
    }

    public ScoreEventRecord? FindEvent(string name)
    {
        return _eventsByName.TryGetValue(name, out var ev) ? ev : null;
    }

    public void IssueScoreEvent(string name, int context = 0)
    {
        IssuedEvents.Add((name, context));
    }
}
