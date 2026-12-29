/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameApp.Simulation;
using Microsoft.Xna.Framework.Input;

namespace GameApp.UI;

/// <summary>Maps unambiguous keyboard edges to regular or arena speed selections.</summary>
internal static class SimulationSpeedControls
{
    /// <summary>Reads Ctrl+plus/minus and Ctrl+Home without using map-navigation or control-group keys.</summary>
    internal static SimulationSpeed? Read(KeyboardEdge keyboard, SimulationSpeed current, bool arena = false)
    {
        if (!keyboard.IsControlDown || keyboard.IsAltDown)
        {
            return null;
        }

        if (keyboard.IsNewPress(Keys.Home))
        {
            return SimulationSpeed.Normal;
        }

        if (keyboard.IsNewPress(Keys.Add) || keyboard.IsNewPress(Keys.OemPlus))
        {
            return SimulationSpeeds.Step(current, 1, arena);
        }

        if (keyboard.IsNewPress(Keys.Subtract) || keyboard.IsNewPress(Keys.OemMinus))
        {
            return SimulationSpeeds.Step(current, -1, arena);
        }

        return null;
    }
}
