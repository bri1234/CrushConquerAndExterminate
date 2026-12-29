using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Strategy;

/// <summary>Persists detached commitments and permitted observations across host save/load.</summary>
public sealed partial class StrategyManager
{
    /// <summary>Captures only explicitly listed player-owned state.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new SavedState(_observations.SaveState(), Controller.SaveState(), Composition?.SaveState()));

    /// <summary>Restores state before the next decision without issuing commands.</summary>
    public override void RestoreState(JsonElement state)
    {
        _restored = true;
        var saved = AiStateJson.Read<SavedState>(state);

        _observations.RestoreState(saved.Observations); Controller.RestoreState(saved.Controller);
        if (saved.Composition is { } composition) Composition!.RestoreState(composition);
    }

    private bool _restored;

    /// <summary>The host-only save contract contains no mutable world references.</summary>
    private sealed record SavedState(JsonElement Observations,
        JsonElement Controller,
        JsonElement? Composition);
}
