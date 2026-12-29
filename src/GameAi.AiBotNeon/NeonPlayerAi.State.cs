using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon;

/// <summary>Persists neural commitments and permitted memory independently of the simulation snapshot.</summary>
public sealed partial class NeonPlayerAi : IPersistentPlayerAi
{
    private const string StateFormat = "neon-state-6";

    /// <inheritdoc/>
    public string SaveState()
    {
        var managers = new Dictionary<string, JsonElement>();
        foreach (var manager in Commander.Managers)
        {
            managers.Add(manager.Name, manager.SaveState());
        }

        return AiStateJson.Write(new SavedState(StateFormat, PlayerId, ModelBundleId, managers)).GetRawText();
    }

    /// <inheritdoc/>
    public void RestoreState(string state)
    {
        if (state.Length > 4 * 1024 * 1024) throw new InvalidDataException("Neon save state exceeds its size limit.");
        using var document = JsonDocument.Parse(state);
        var saved = AiStateJson.Read<SavedState>(document.RootElement);
        if (saved.Format != StateFormat || saved.Player != PlayerId || saved.Bundle != ModelBundleId)
            throw new InvalidDataException("Neon save requires the same player and exact model bundle.");
        if (saved.Managers is null || saved.Managers.Count != Commander.Managers.Count)
            throw new InvalidDataException("Neon save has an incompatible manager set.");
        foreach (var manager in Commander.Managers)
        {
            if (!saved.Managers.TryGetValue(manager.Name, out var data)) throw new InvalidDataException("Missing saved Neon manager.");

            manager.RestoreState(data);
        }
    }

    /// <summary>Pins the implementation schema, player and weights along with explicit manager contracts.</summary>
    private sealed record SavedState(string Format, int Player, string? Bundle, Dictionary<string, JsonElement> Managers);
}
