namespace GameCoreLib.Ai;

/// <summary>Preserves a host-only player's permitted knowledge and execution commitments in a save game.</summary>
/// <remarks>Payloads never enter simulation hashes or client snapshots. Restore precedes Prepare.</remarks>
public interface IPersistentPlayerAi
{
    /// <summary>Captures detached state between completed simulation ticks.</summary>
    string SaveState();

    /// <summary>Loads the payload for the same player and model, rejecting incompatible data explicitly.</summary>
    void RestoreState(string state);
}
