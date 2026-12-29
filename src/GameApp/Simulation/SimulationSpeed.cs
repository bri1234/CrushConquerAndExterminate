/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
namespace GameApp.Simulation;

/// <summary>Specifies simulation pacing in half-speed units, independently of gameplay tick duration.</summary>
internal enum SimulationSpeed : byte
{
    /// <summary>Half real-time speed.</summary>
    Half = 1,
    /// <summary>Normal real-time speed.</summary>
    Normal = 2,
    /// <summary>Twice real-time speed.</summary>
    Double = 4,
    /// <summary>Four times real-time speed.</summary>
    Quadruple = 8,
    /// <summary>Eight times real-time speed, available only in the bot arena.</summary>
    Eight = 16,
    /// <summary>Sixteen times real-time speed, available only in the bot arena.</summary>
    Sixteen = 32,
}

/// <summary>Validates and presents the discrete pacing choices shared by UI, saves, and networking.</summary>
internal static class SimulationSpeeds
{
    private static readonly SimulationSpeed[] Values = [SimulationSpeed.Half, SimulationSpeed.Normal,
        SimulationSpeed.Double, SimulationSpeed.Quadruple, SimulationSpeed.Eight, SimulationSpeed.Sixteen];

    /// <summary>Checks whether a value belongs to the allowed regular or arena range.</summary>
    internal static bool IsAllowed(SimulationSpeed speed, bool arena = false) =>
        Enum.IsDefined(speed) && (arena || speed <= SimulationSpeed.Quadruple);

    /// <summary>Moves one discrete step, clamping hotkeys or wrapping a cyclic menu selection.</summary>
    internal static SimulationSpeed Step(SimulationSpeed speed, int direction, bool arena = false, bool wrap = false)
    {
        if (!IsAllowed(speed, arena))
        {
            throw new ArgumentOutOfRangeException(nameof(speed));
        }

        if (direction is not -1 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        int count = arena ? Values.Length : 4;
        int index = Array.IndexOf(Values, speed) + direction;
        return Values[wrap ? (index + count) % count : Math.Clamp(index, 0, count - 1)];
    }

    /// <summary>Formats a short, culture-independent label supported by the game font.</summary>
    internal static string Label(SimulationSpeed speed) => speed == SimulationSpeed.Half ? "0.5x" : $"{(int)speed / 2}x";
}
