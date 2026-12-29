using System.Security.Cryptography;
using System.Text.Json;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Records the authoritative commands and the cost of each decision without influencing play.</summary>
internal sealed class LearningTrace : IMatchObserver, IAiDiagnosticsSink
{
    public IAiDiagnosticsSink AiDiagnostics => this;
    internal List<AiThinkRecord> Decisions { get; } = [];
    private readonly MemoryStream _commands = new();

    /// <inheritdoc/>
    public void OnThink(AiThinkRecord record) => Decisions.Add(record);

    /// <inheritdoc/>
    public void OnDecision(AiDecisionRecord record) { }

    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match) { }

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        if (commands.Count > 0) JsonSerializer.Serialize(_commands, new { match.CurrentTick, commands });
    }

    /// <summary>Starts a fresh measurement window after restoring or warming up.</summary>
    internal void Reset()
    {
        Decisions.Clear();
        _commands.SetLength(0);
    }

    /// <summary>Hashes the entire sequence including the ticks on which commands were issued.</summary>
    internal string Digest() => Convert.ToHexString(SHA256.HashData(_commands.ToArray()));

    /// <summary>Uses the nearest rank for the slowest five percent of decisions.</summary>
    internal static long P95(IEnumerable<long> times)
    {
        var sorted = times.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Length * .95) - 1];
    }
}
