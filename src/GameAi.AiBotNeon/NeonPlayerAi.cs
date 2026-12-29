using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Exploration;
/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameAi.EconomyModel;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;

namespace GameAi.AiBotNeon;

/// <summary>Represents one Neon computer player and delegates its lifecycle to the commander.</summary>
/// <remarks>Uses shared headless-trained economy weights with independent policy and placement state per player.</remarks>
public sealed partial class NeonPlayerAi : IPlayerAi, IAiStateSource
{
    /// <summary>Gets the commander retained for the complete match.</summary>
    public NeonCommander Commander { get; }

    /// <inheritdoc/>
    public int PlayerId { get; }

    /// <inheritdoc/>
    public AiSkillProfile Profile { get; }

    /// <summary>Gets the selected bundle's hash, or null for directly constructed reference-policy players.</summary>
    public string? ModelBundleId { get; internal init; }

    /// <summary>Enables or disables all match-local learning for controlled paired evaluations.</summary>
    public void SetOnlineLearning(bool enabled)
    {
        foreach (var exploration in Commander.Managers.OfType<Exploration.ExplorationManager>())
            exploration.Experience.Enabled = enabled;
        foreach (var air in Commander.Managers.OfType<Air.AirMissionManager>())
            air.Experience.Enabled = enabled;
        foreach (var combat in Commander.Managers.OfType<CombatManager>())
            combat.Learning.Experience.Enabled = enabled;
        foreach (var economy in Commander.Managers.OfType<Managers.Economy.EconomyManager>())
            economy.Learning.Experience.Enabled = enabled;
        foreach (var opening in Commander.Managers.OfType<Managers.Opening.OpeningManager>())
            if (opening.Placement is { } placement) placement.Learning.Enabled = enabled;
    }

    /// <summary>Creates a Neon computer player for one lobby slot.</summary>
    /// <param name="setup">The lobby slot controlled by this instance.</param>
    public NeonPlayerAi(AiPlayerSetup setup, NeuralEconomyModel? economyModel = null, IStrategyPolicy? strategyPolicy = null,
        NeuralCombatModel? combatModel = null, NeuralCompositionModel? compositionModel = null, NeuralExplorationModel? explorationModel = null, NeuralPlacementModel? placementModel = null)
    {
        ArgumentNullException.ThrowIfNull(setup);

        PlayerId = setup.PlayerId;
        Profile = NeonPlayerAiFactory.GetSettings(setup.Skill).ToProfile(setup.Skill);
        Commander = new NeonCommander(setup.RandomSeed, Profile.ThinkIntervalTicks, economyModel, strategyPolicy, combatModel, compositionModel, explorationModel, placementModel);
    }

    /// <inheritdoc/>
    public void Prepare(AiWorldView world)
    {
        Commander.Prepare(world);
        if (ModelBundleId is not null)
        {
            world.Decisions.Record(nameof(NeonPlayerAi), "ModelBundle", "frozen neural model bundle",
                values: new Dictionary<string, object?> { ["bundleSha256"] = ModelBundleId });
        }
    }

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands) => Commander.Think(world, commands);

    /// <inheritdoc/>
    public IReadOnlyList<AiStateEntry> DescribeState()
    {
        var entries = Commander.DescribeState();
        return ModelBundleId is null ? entries : entries.Append(new AiStateEntry(nameof(NeonPlayerAi), "Models",
            new Dictionary<string, object?> { ["bundleSha256"] = ModelBundleId })).ToArray();
    }
}
