/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Creates explicitly untrained models for loading and lifecycle tests only.</summary>
internal sealed class ModelBundleFixture : IDisposable
{
    /// <summary>Gets the owned temporary directory.</summary>
    internal string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "neon-bundle-" + Guid.NewGuid().ToString("N"));

    /// <summary>Gets the manifest whose model paths are relative to its directory.</summary>
    internal string ManifestPath => Path.Combine(DirectoryPath, "bundle.json");

    /// <summary>Gets mutable manifest fields for invalid-input exercises.</summary>
    internal Dictionary<string, string> Manifest { get; }

    /// <summary>Saves distinct economy/strategy schemas without coupling them to a simulation build.</summary>
    internal ModelBundleFixture()
    {
        Directory.CreateDirectory(DirectoryPath);
        new NeuralEconomyModel(1, new double[EconomyFeatureEncoder.Count + 2], 1)
            .Save(Path.Combine(DirectoryPath, "economy.json"));
        new NeuralStrategyModel(1, new double[StrategyCandidateEncoder.Count + 2], 1)
            .Save(Path.Combine(DirectoryPath, "strategy.json"));
        Manifest = new()
        {
            ["Format"] = NeonModelBundle.Schema,
            ["EconomyModel"] = "economy.json", ["EconomySha256"] = Hash("economy.json"),
            ["StrategyModel"] = "strategy.json", ["StrategySha256"] = Hash("strategy.json"),
        };
        WriteManifest();
    }

    /// <summary>Rewrites intentionally changed test input without altering either checkpoint.</summary>
    internal void WriteManifest() => File.WriteAllText(ManifestPath, JsonSerializer.Serialize(Manifest));

    /// <summary>Hashes the serialized checkpoint using the bundle's line-ending normalization.</summary>
    internal string Hash(string file) => NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(DirectoryPath, file)));

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(DirectoryPath, recursive: true);
}
