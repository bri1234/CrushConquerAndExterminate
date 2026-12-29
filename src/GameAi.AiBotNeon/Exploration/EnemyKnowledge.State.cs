using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class EnemyKnowledge
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new SavedState(_contacts));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<SavedState>(state);
        _contacts.Clear();
        foreach (var pair in saved.Contacts) _contacts.Add(pair.Key, pair.Value);

    }

    /// <summary>The bounded host-only save contract, never a mutable world reference.</summary>
    private sealed record SavedState(Dictionary<Guid, EnemySighting> Contacts);
}
