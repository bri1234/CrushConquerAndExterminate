using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Gives the ordinary bundled factory a test-local catalog identity without replacing the default.</summary>
internal sealed class PrototypeFactory(NeonModelBundle bundle) : IPlayerAiFactory
{
    private readonly NeonPlayerAiFactory _factory = new(bundle);
    /// <inheritdoc/>
    public string Id => "neon-nn2-prototype-test";
    /// <inheritdoc/>
    public string DisplayName => "Neon NN2 prototype";
    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => _factory.Create(setup, configurationId);
}
