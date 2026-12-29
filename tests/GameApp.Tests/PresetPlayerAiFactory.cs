/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Tests;

/// <summary>
/// A passive computer player that accepts one named preset and rejects every other, for the
/// paths that handle an unavailable saved or selected preset.
/// </summary>
internal sealed class PresetPlayerAiFactory : IPlayerAiFactory
{
    /// <summary>The identifier a lobby slot selects this implementation by.</summary>
    internal const string FactoryId = "preset-test-ai";

    /// <summary>The only preset this implementation knows.</summary>
    internal const string KnownPreset = "known-preset";

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Preset Test AI";

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (configurationId is not (null or KnownPreset))
        {
            throw new ArgumentException($"Unknown preset '{configurationId}'.", nameof(configurationId));
        }

        return new PassivePlayerAi(setup.PlayerId);
    }

    /// <summary>One slot that never issues a command.</summary>
    /// <param name="playerId">The slot this instance controls.</param>
    internal sealed class PassivePlayerAi(int playerId) : IPlayerAi
    {
        /// <inheritdoc/>
        public int PlayerId { get; } = playerId;

        /// <inheritdoc/>
        public AiSkillProfile Profile { get; } = AiSkillProfile.FromSkill(MultiplayerAiSkill.Normal);

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
        }
    }
}
