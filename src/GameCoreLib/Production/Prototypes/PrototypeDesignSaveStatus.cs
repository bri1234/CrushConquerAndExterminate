/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Production.Prototypes;

/// <summary>Identifies why a modular prototype design can or cannot be saved.</summary>
public enum PrototypeDesignSaveStatus
{
    /// <summary>The design can be saved in the requested factory slot.</summary>
    CanSave,

    /// <summary>The requested slot is outside the factory's design store.</summary>
    InvalidSlot,

    /// <summary>The selected modules exceed the chassis load capacity.</summary>
    LoadCapacityExceeded,

    /// <summary>The player does not exist in the current production state.</summary>
    PlayerUnavailable,

    /// <summary>The requested owned operational factory cannot hold this chassis.</summary>
    FactoryUnavailable,

    /// <summary>The factory or faction-wide research has not unlocked every selected module.</summary>
    ModuleLocked,
}
