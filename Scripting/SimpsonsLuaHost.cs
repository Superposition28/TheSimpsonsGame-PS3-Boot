using TheSimpsonsGame.Boot.GameFlow;

namespace TheSimpsonsGame.Boot.Scripting;

/// <summary>
/// Full EBOOT-accurate Lua 5.0.2 + <c>tolua++</c> host environment for executing
/// <c>simpsons_scores.lua</c>, <c>simpsons_gameflow_helpers.lua</c>, <c>simpsons_gameflow.lua</c>,
/// and standalone Lua scripts.
/// </summary>
public sealed class SimpsonsLuaHost : IDisposable
{
    public LuaVm Vm { get; }
    public ToluaRuntime Tolua { get; }
    public GameFlowManager GameFlow { get; }
    public ScoreKeeperModel ScoreKeeper { get; }
    internal EngineLuaBindings.EngineLuaState EngineState { get; }

    public IReadOnlyList<string> PrintLines => EngineState.PrintLines;
    public IReadOnlyList<DispatchedLuaMessage> SentMessages => EngineState.SentMessages;

    public SimpsonsLuaHost(GameFlowManager? gameFlow = null, ScoreKeeperModel? scoreKeeper = null, bool echoPrintToConsole = false)
    {
        GameFlow = gameFlow ?? new GameFlowManager();
        ScoreKeeper = scoreKeeper ?? new ScoreKeeperModel();
        EngineState = new EngineLuaBindings.EngineLuaState { EchoPrintToConsole = echoPrintToConsole };

        Vm = new LuaVm();
        Tolua = new ToluaRuntime(Vm);

        EngineLuaBindings.Register(Tolua, EngineState);
        ScoreKeeperBindings.Register(Tolua, ScoreKeeper);
        GameFlowBindings.Register(Tolua, GameFlow);
    }

    public void ExecuteFile(string scriptPath) => Vm.ExecuteFile(scriptPath);

    public void ExecuteString(string script, string chunkName = "chunk") => Vm.ExecuteString(script, chunkName);

    public void ExecuteStartupScripts(string? scoresPath, string? helpersPath, string? gameflowPath)
    {
        if (!string.IsNullOrWhiteSpace(scoresPath) && File.Exists(scoresPath))
        {
            Vm.ExecuteFile(scoresPath);
        }

        if (!string.IsNullOrWhiteSpace(helpersPath) && File.Exists(helpersPath))
        {
            Vm.ExecuteFile(helpersPath);
        }

        if (!string.IsNullOrWhiteSpace(gameflowPath) && File.Exists(gameflowPath))
        {
            Vm.ExecuteFile(gameflowPath);
        }
    }

    public void Dispose() => Vm.Dispose();
}
