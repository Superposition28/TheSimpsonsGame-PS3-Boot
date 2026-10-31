namespace TheSimpsonsGame.Boot.Runtime;

public interface IApplicationState
{
    string Name { get; }
    uint Key { get; }
    void Enter(uint previousStateKey);
    int Update();
    void Leave();
    uint GetNextStateKey();
}

/// <summary>
/// 16-slot Application State Machine mimicking 0x005B443C, 0x005B46A4, 0x005B475C.
/// Documented in 010_LOOP_STATE_MACHINE.md.
/// </summary>
public class ApplicationStateMachine
{
    private readonly Dictionary<uint, IApplicationState> _states = new(16);
    private IApplicationState? _currentState;

    public IApplicationState? CurrentState => _currentState;

    public void RegisterState(IApplicationState state)
    {
        if (_states.Count >= 16)
            throw new InvalidOperationException("State machine maximum 16 states exceeded");

        _states[state.Key] = state;
    }

    public bool TransitionTo(uint stateKey)
    {
        if (!_states.TryGetValue(stateKey, out var nextState))
            return false;

        uint previousKey = _currentState?.Key ?? 0;
        _currentState?.Leave();
        _currentState = nextState;
        _currentState.Enter(previousKey);
        return true;
    }

    /// <summary>
    /// Executes one tick of the state machine dispatcher (0x005B475C).
    /// </summary>
    public int Tick()
    {
        if (_currentState == null)
            return 1; // Terminate

        int result = _currentState.Update();
        if (result == 2) // Transition requested
        {
            uint nextKey = _currentState.GetNextStateKey();
            if (!TransitionTo(nextKey))
            {
                Console.WriteLine($"[StateMachine] Transition failed: unknown state key 0x{nextKey:X8}");
                return 1; // Terminate
            }
            return 0; // Transitioned, continue
        }
        else if (result == 1) // Exit requested
        {
            return 1;
        }

        return 0; // Continue
    }
}

