using GameAi.AiBotNeon;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;

namespace NeonComparison;

/// <summary>Changes only match-local learning for a controlled evaluation.</summary>
internal sealed class EvaluationNeonFactory(bool learning, string? diagnosticsPath = null) : IPlayerAiFactory
{
    private readonly NeonPlayerAiFactory _factory = new();

    /// <inheritdoc/>
    public string Id => _factory.Id;

    /// <inheritdoc/>
    public string DisplayName => _factory.DisplayName;

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => _factory.GetSkillSettings(skill);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        var player = (NeonPlayerAi)_factory.Create(setup, configurationId);
        player.SetOnlineLearning(learning);
        return diagnosticsPath is null ? player : new MissionDiagnosticPlayer(player, diagnosticsPath);
    }
}
