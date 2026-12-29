/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameAi.EconomyModel.OptimizationApp;

/// <summary>Hosts the graphical build-order optimization application.</summary>
internal static class Program
{
    /// <summary>Opens the optimization and simulation dashboard.</summary>
    private static void Main()
    {
        using var application = new Gui.OptimizationGuiApplication();
        application.Run();
    }
}
