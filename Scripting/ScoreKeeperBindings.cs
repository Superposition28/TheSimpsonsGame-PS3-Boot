using TheSimpsonsGame.Boot.GameFlow;

namespace TheSimpsonsGame.Boot.Scripting;

/// <summary>
/// Registers all verified ScoreKeeper classes, methods, and constants from <c>080_lua_bindings_catalog.json</c>:
/// <c>Score</c> (13 methods), <c>ScoreEvent</c> (4 methods), <c>ScoreKeeper</c> (14 methods), and all 57 constants
/// (<c>SCORE_CONTEXT_*</c>, <c>FLT_MAX</c>, <c>ACHIEVEMENT_AWARD</c>/<c>CLICHE_AWARD</c>, comparison ops, and 44 <c>ACHIEVEMENT_*</c>).
/// </summary>
internal static class ScoreKeeperBindings
{
    private static readonly (string Name, int Value)[] ScoreKeeperIntConstants =
    [
        ("SCORE_CONTEXT_GLOBAL", 0),
        ("SCORE_CONTEXT_P1", 1),
        ("SCORE_CONTEXT_P2", 2),
        ("SCORE_CONTEXT_MAX", 3),
        ("ACHIEVEMENT_AWARD", 0),
        ("CLICHE_AWARD", 1),
        ("LESS_THAN", 0),
        ("LESS_THAN_OR_EQUAL", 1),
        ("EQUAL", 2),
        ("NOT_EQUAL", 3),
        ("GREATER_THAN", 4),
        ("GREATER_THAN_OR_EQUAL", 5),
        ("ACHIEVEMENT_PRESS_START_TO_PLAY", 32),
        ("ACHIEVEMENT_CHOCOLATE_VICTORY", 33),
        ("ACHIEVEMENT_HEIST_HIJINX", 34),
        ("ACHIEVEMENT_BURGER_VICTORY", 35),
        ("ACHIEVEMENT_BURNS_BABY_BURNS", 36),
        ("ACHIEVEMENT_FIGHT_THE_POWER", 37),
        ("ACHIEVEMENT_POWER_UP", 38),
        ("ACHIEVEMENT_THE_ALIENATOR", 39),
        ("ACHIEVEMENT_A_PASSIVE_FISH", 40),
        ("ACHIEVEMENT_MMM_DONUT", 41),
        ("ACHIEVEMENT_SAVE_THE_SIMPSONS", 42),
        ("ACHIEVEMENT_VICTORY_AT_SEA", 43),
        ("ACHIEVEMENT_DRAGON_SLAYER", 44),
        ("ACHIEVEMENT_DOGGIE_DAZED", 45),
        ("ACHIEVEMENT_SPARKLING_DEFEAT", 46),
        ("ACHIEVEMENT_ON_THE_MATT", 47),
        ("ACHIEVEMENT_CLOUD_NINE", 48),
        ("ACHIEVEMENT_GOES_TO_11", 49),
        ("ACHIEVEMENT_DUFFTACULAR_FINISH", 50),
        ("ACHIEVEMENT_HAIRS_TO_YOU", 51),
        ("ACHIEVEMENT_DOLL_CRAZY", 52),
        ("ACHIEVEMENT_POSTER_PASTER", 54),
        ("ACHIEVEMENT_WORST_CLICHE_EVER", 55),
        ("ACHIEVEMENT_COMPLETE_PACKAGE", 56),
        ("ACHIEVEMENT_FAST_TIMES", 57),
        ("ACHIEVEMENT_HEAVENLY_SCORE", 58),
        ("ACHIEVEMENT_PWND", 59),
        ("ACHIEVEMENT_CHALLENGER", 60),
        ("ACHIEVEMENT_CHOCOLATE_HEAVEN", 61),
        ("ACHIEVEMENT_UP_AND_ATOM", 62),
        ("ACHIEVEMENT_TABLE_SMASHER_2000", 63),
        ("ACHIEVEMENT_WOOD_CHIPPIN", 64),
        ("ACHIEVEMENT_STEADY_MOBBIN", 65),
        ("ACHIEVEMENT_ENGINE_FUN", 66),
        ("ACHIEVEMENT_MALL_RISING", 67),
        ("ACHIEVEMENT_CLOWN_AROUND", 68),
        ("ACHIEVEMENT_NICE_CANS", 69),
        ("ACHIEVEMENT_SIM_SANDWICH", 70),
        ("ACHIEVEMENT_MY_PRECIOUS", 71),
        ("ACHIEVEMENT_SHOOTERS_REJOICE", 73),
        ("ACHIEVEMENT_MAKI_ROLL_MANIA", 74),
        ("ACHIEVEMENT_HOT_COFFEE", 75),
        ("ACHIEVEMENT_BACK_TO_THE_FUTURAMA", 76),
        ("ACHIEVEMENT_HEAVENLY_JOY", 77)
    ];

    public static void Register(ToluaRuntime tolua, ScoreKeeperModel scoreKeeper)
    {
        foreach (var (name, value) in ScoreKeeperIntConstants)
        {
            tolua.SetGlobalNumber(name, value);
        }
        tolua.SetGlobalNumber("FLT_MAX", tolua.Vm.FloatMax);

        // Score (0x0026D910..0x0026E7DC)
        tolua.DefineClass("Score")
            .AddMethod("GetValue", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                v.PushNumber(score.Value);
                return 1;
            })
            .AddMethod("GetMinValue", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                v.PushNumber(score.MinValue);
                return 1;
            })
            .AddMethod("GetMaxValue", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                v.PushNumber(score.MaxValue);
                return 1;
            })
            .AddMethod("SetValue", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                double val = v.CheckNumber(2);
                score.Value = Math.Clamp(val, score.MinValue, score.MaxValue);
                return 0;
            })
            .AddMethod("SetBounds", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                double minVal = v.OptNumber(2, -v.FloatMax);
                double maxVal = v.OptNumber(3, v.FloatMax);
                score.MinValue = minVal;
                score.MaxValue = maxVal;
                return 0;
            })
            .AddMethod("SetStorage", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                score.Storage = v.CheckString(2);
                return 0;
            })
            .AddMethod("SetConstraint", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                score.Constraint = v.CheckString(2);
                return 0;
            })
            .AddMethod("MarkAsStatistic", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                score.IsStatistic = true;
                return 0;
            })
            .AddMethod("AddMessageWatcher", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                string messageName = v.CheckString(2);
                double threshold = v.CheckNumber(3);
                double modeOrArg = v.CheckNumber(4);
                score.Watchers.Add(new ScoreWatcherRecord(
                    ScoreWatcherKind.Message,
                    TargetName: messageName,
                    ThresholdOrValue: threshold,
                    SecondaryArg: modeOrArg));
                return 0;
            })
            .AddMethod("AddEventWatcher", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                string eventName = v.CheckString(2);
                double threshold = v.CheckNumber(3);
                double modeOrArg = v.CheckNumber(4);
                score.Watchers.Add(new ScoreWatcherRecord(
                    ScoreWatcherKind.Event,
                    TargetName: eventName,
                    ThresholdOrValue: threshold,
                    SecondaryArg: modeOrArg));
                return 0;
            })
            .AddMethod("AddDifferenceWatcher", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                string targetScoreName = v.CheckString(2);
                double multiplier = v.OptNumber(3, 1.0);
                score.Watchers.Add(new ScoreWatcherRecord(
                    ScoreWatcherKind.Difference,
                    TargetName: targetScoreName,
                    ThresholdOrValue: multiplier));
                return 0;
            })
            .AddMethod("AddComparisonWatcher", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                int cmpOp = v.CheckInt(2);
                double targetValue = v.CheckNumber(3);
                string destScoreName = v.CheckString(4);
                string? rhsScoreName = v.OptString(5);
                score.Watchers.Add(new ScoreWatcherRecord(
                    ScoreWatcherKind.Comparison,
                    TargetName: destScoreName,
                    ThresholdOrValue: targetValue,
                    OperatorOrType: cmpOp,
                    RhsScoreName: rhsScoreName));
                return 0;
            })
            .AddMethod("AddUnlockWatcher", v =>
            {
                var score = tolua.CheckObject<ScoreRecord>(1, "Score");
                int awardType = v.CheckInt(2);
                int unlockId = v.CheckInt(3);
                double arg3 = v.OptNumber(4, -1.0);
                score.Watchers.Add(new ScoreWatcherRecord(
                    ScoreWatcherKind.Unlock,
                    ThresholdOrValue: arg3,
                    OperatorOrType: awardType,
                    UnlockId: unlockId));
                return 0;
            })
            .Commit();

        // ScoreEvent (0x0026E994..0x0026EDA8)
        tolua.DefineClass("ScoreEvent")
            .AddMethod("AddNumericOp", v =>
            {
                var ev = tolua.CheckObject<ScoreEventRecord>(1, "ScoreEvent");
                string opName = v.CheckString(2);
                string targetScore = v.CheckString(3);
                double value = v.CheckNumber(4);
                string? rhsScore = v.OptString(5);
                ev.Operations.Add(new ScoreOperationRecord(
                    ScoreOperationKind.Numeric,
                    OpName: opName,
                    TargetName: targetScore,
                    Value: value,
                    RhsScoreName: rhsScore));
                return 0;
            })
            .AddMethod("AddMessageOp", v =>
            {
                var ev = tolua.CheckObject<ScoreEventRecord>(1, "ScoreEvent");
                string messageName = v.CheckString(2);
                ev.Operations.Add(new ScoreOperationRecord(ScoreOperationKind.Message, TargetName: messageName));
                return 0;
            })
            .AddMethod("AddEventOp", v =>
            {
                var ev = tolua.CheckObject<ScoreEventRecord>(1, "ScoreEvent");
                string eventName = v.CheckString(2);
                ev.Operations.Add(new ScoreOperationRecord(ScoreOperationKind.Event, TargetName: eventName));
                return 0;
            })
            .AddMethod("AddTimeOp", v =>
            {
                var ev = tolua.CheckObject<ScoreEventRecord>(1, "ScoreEvent");
                string scoreName = v.CheckString(2);
                ev.Operations.Add(new ScoreOperationRecord(ScoreOperationKind.Time, TargetName: scoreName));
                return 0;
            })
            .Commit();

        // ScoreKeeper (0x0026EEC0..0x002708E8)
        tolua.DefineClass("ScoreKeeper")
            .AddMethod("GetScoreKeeper", v =>
            {
                tolua.PushObject(scoreKeeper, "ScoreKeeper");
                return 1;
            })
            .AddMethod("SetScoringVersion", v =>
            {
                int start = StaticArgStart(v);
                scoreKeeper.ScoringVersion = v.CheckInt(start);
                return 0;
            })
            .AddMethod("BeginScoreInstallation", v =>
            {
                scoreKeeper.InstallationBegun = true;
                return 0;
            })
            .AddMethod("FinalizeScoreInstallation", v =>
            {
                scoreKeeper.InstallationFinalized = true;
                return 0;
            })
            .AddMethod("GetScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                int context = v.OptInt(argStart + 1, 0);
                v.PushNumber(sk.GetScore(scoreName, context));
                return 1;
            })
            .AddMethod("SetScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                double val = v.CheckNumber(argStart + 1);
                int context = v.OptInt(argStart + 2, 0);
                sk.SetScore(scoreName, val, context);
                return 0;
            })
            .AddMethod("AddScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                double val = v.CheckNumber(argStart + 1);
                int context = v.OptInt(argStart + 2, 0);
                sk.AddScore(scoreName, val, context);
                return 0;
            })
            .AddMethod("SubtractScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                double val = v.CheckNumber(argStart + 1);
                int context = v.OptInt(argStart + 2, 0);
                sk.SubtractScore(scoreName, val, context);
                return 0;
            })
            .AddMethod("MultiplyScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                double val = v.CheckNumber(argStart + 1);
                int context = v.OptInt(argStart + 2, 0);
                sk.MultiplyScore(scoreName, val, context);
                return 0;
            })
            .AddMethod("IssueScoreEvent", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string eventName = v.CheckString(argStart);
                int context = v.OptInt(argStart + 1, 0);
                sk.IssueScoreEvent(eventName, context);
                return 0;
            })
            .AddMethod("FindScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                int context = v.OptInt(argStart + 1, 0);
                tolua.PushObject(sk.FindScore(scoreName, context), "Score");
                return 1;
            })
            .AddMethod("FindEvent", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string eventName = v.CheckString(argStart);
                tolua.PushObject(sk.FindEvent(eventName), "ScoreEvent");
                return 1;
            })
            .AddMethod("CreateScore", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string scoreName = v.CheckString(argStart);
                double initialValue = v.CheckNumber(argStart + 1);
                int context = v.OptInt(argStart + 2, 0);
                int persistFlag = v.OptInt(argStart + 3, 1);
                var score = sk.CreateScore(scoreName, initialValue, context, persistFlag);
                tolua.PushObject(score, "Score");
                return 1;
            })
            .AddMethod("CreateScoreEvent", v =>
            {
                var sk = ResolveScoreKeeper(tolua, v, scoreKeeper, out int argStart);
                string eventName = v.CheckString(argStart);
                int context = v.OptInt(argStart + 1, 0);
                var ev = sk.CreateScoreEvent(eventName, context);
                tolua.PushObject(ev, "ScoreEvent");
                return 1;
            })
            .Commit();
    }

    private static int StaticArgStart(LuaVm vm) =>
        (vm.IsTable(1) || vm.IsUserdata(1)) ? 2 : 1;

    private static ScoreKeeperModel ResolveScoreKeeper(
        ToluaRuntime tolua,
        LuaVm vm,
        ScoreKeeperModel singleton,
        out int argStart)
    {
        if (tolua.TryGetObject(1) is ScoreKeeperModel instance)
        {
            argStart = 2;
            return instance;
        }
        argStart = vm.IsTable(1) ? 2 : 1;
        return singleton;
    }
}
