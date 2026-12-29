/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Models;

/// <summary>Shares the embedded 4,544-parameter NN2 dynamic-demand repair of the NN1 economy weights.</summary>
internal static class NeonEconomyModel
{
    private static readonly Lazy<NeuralEconomyModel> Shared = new(Load);

    /// <summary>Gets immutable weights; policy and command state remain separate for every player.</summary>
    internal static NeuralEconomyModel Instance => Shared.Value;

    /// <summary>Loads the model from the bot assembly independently of working directory or loose files.</summary>
    private static NeuralEconomyModel Load()
    {
        using Stream stream = typeof(NeonEconomyModel).Assembly.GetManifestResourceStream("Neon.EconomyModel")
            ?? throw new InvalidDataException("The embedded Neon economy model is missing.");
        return NeuralEconomyModel.Load(stream);
    }
}
