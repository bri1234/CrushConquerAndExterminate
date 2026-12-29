/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Ai;

/// <summary>
/// Captures one prototype design stored in an owned vehicle factory.
/// </summary>
public sealed class AiPrototypeDesignObservation
{
    /// <summary>Gets the factory holding the design.</summary>
    public Guid FactoryEntityId
    {
        get;
    }

    /// <summary>Gets the zero-based design slot.</summary>
    public int SlotIndex
    {
        get;
    }

    /// <summary>Gets the immutable prototype configuration.</summary>
    public PrototypeConfiguration Configuration
    {
        get;
    }

    /// <summary>Creates one immutable prototype-design observation.</summary>
    /// <param name="factoryEntityId">The factory holding the design.</param>
    /// <param name="slotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The immutable prototype configuration.</param>
    internal AiPrototypeDesignObservation(
        Guid factoryEntityId,
        int slotIndex,
        PrototypeConfiguration configuration)
    {
        FactoryEntityId = factoryEntityId;
        SlotIndex = slotIndex;
        Configuration = configuration;
    }
}
