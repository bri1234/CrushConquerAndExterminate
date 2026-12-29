/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.AiBotNeon;

/// <summary>Creates Neon computer players for the lobby, test arena and headless matches.</summary>
public sealed class NeonPlayerAiFactory : IPlayerAiFactory
{
    private static readonly IReadOnlyDictionary<MultiplayerAiSkill, AiSkillSettings> Skills =
        AiSkillSettingsFile.Load<AiSkillSettings>("AiSettings/neon.json");

    /// <summary>Gets the shared, immutable settings loaded once for this bot.</summary>
    internal static AiSkillSettings GetSettings(MultiplayerAiSkill skill) => Skills[skill];

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => GetSettings(skill);

    /// <summary>Loads and hash-validates the embedded release once per process.</summary>
    private static readonly Lazy<NeonModelBundle> Embedded = new(NeonModelBundle.LoadEmbedded);

    private readonly NeonModelBundle _models;
    private readonly bool _defaultBundle;

    /// <summary>Creates the ordinary default factory or an explicitly selected evaluation factory.</summary>
    public NeonPlayerAiFactory(NeonModelBundle? models = null)
    {
        _defaultBundle = models is null;
        _models = models ?? Embedded.Value;
    }

    /// <summary>The stable identifier of the Neon computer-player implementation.</summary>
    public const string FactoryId = "neon";

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Neon (prototype)";

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (configurationId is not null)
        {
            throw new ArgumentException("Neon has no configurations yet.", nameof(configurationId));
        }

        if (_defaultBundle)
            _models.ValidateComplete();

        return new NeonPlayerAi(setup, _models.EconomyModel,
            new NeuralStrategyPolicy(_models.StrategyModel), _models.CombatModel, _models.CompositionModel, _models.ExplorationModel, _models.PlacementModel)
        {
            ModelBundleId = _models.Id,
        };
    }
}
