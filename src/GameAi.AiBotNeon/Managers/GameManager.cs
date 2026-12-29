/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Managers;

/// <summary>Defines the preparation, decision, persistence and diagnostic hooks shared by Neon's managers.</summary>
/// <remarks>World views and command issuers are borrowed and must not be retained after a call.</remarks>
public abstract class GameManager
{
    /// <summary>Gets the manager's name for diagnostics and saved state.</summary>
    public string Name => GetType().Name;

    /// <summary>Captures the manager's explicit state without retaining mutable world references.</summary>
    /// <returns>The detached state needed to resume the manager's decisions.</returns>
    public abstract JsonElement SaveState();

    /// <summary>Restores the manager's state before the next decision without issuing commands.</summary>
    /// <param name="state">The state previously captured by this manager.</param>
    public abstract void RestoreState(JsonElement state);

    /// <summary>Validates the borrowed world view and prepares the manager for the match.</summary>
    /// <param name="world">The world view borrowed for this preparation.</param>
    public void Prepare(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        OnPrepare(world);
    }

    /// <summary>Validates the borrowed game access and runs the manager once per decision.</summary>
    /// <param name="world">The world view borrowed for this decision.</param>
    /// <param name="commands">The command issuer borrowed for this decision.</param>
    public void Decide(AiWorldView world, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        OnDecide(world, commands);
    }

    /// <summary>Prepares the manager; the default implementation does nothing.</summary>
    /// <param name="world">The validated world view borrowed for this preparation.</param>
    protected virtual void OnPrepare(AiWorldView world)
    {
    }

    /// <summary>Performs the manager's work for the current decision.</summary>
    /// <param name="world">The validated world view borrowed for this decision.</param>
    /// <param name="commands">The validated command issuer borrowed for this decision.</param>
    protected abstract void OnDecide(AiWorldView world, AiCommandIssuer commands);

    /// <summary>Appends published diagnostic state; the default implementation adds nothing.</summary>
    /// <param name="entries">The collection receiving the manager's state.</param>
    internal virtual void DescribeState(ICollection<AiStateEntry> entries)
    {
    }
}
