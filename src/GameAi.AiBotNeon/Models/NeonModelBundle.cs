using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Exploration;
/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;

namespace GameAi.AiBotNeon.Models;

/// <summary>Loads immutable neural policies from hash-pinned manifests; the ordinary prototype requires all six models.</summary>
public sealed class NeonModelBundle
{
    /// <summary>The model-bundle manifest format, independent of game save and map formats.</summary>
    public const string Schema = "neon-model-bundle-1";

    /// <summary>Gets the SHA-256 of the manifest with CRLF normalized to LF, identifying this evaluation bundle.</summary>
    public string Id { get; }

    /// <summary>Gets the economic weights shared read-only by the bundle's players.</summary>
    public NeuralEconomyModel EconomyModel { get; }

    /// <summary>Gets the strategic weights shared read-only by the bundle's players.</summary>
    public NeuralStrategyModel StrategyModel { get; }

    /// <summary>Gets optional NN3 ground combat weights; absent in an NN2-only bundle.</summary>
    public NeuralCombatModel? CombatModel { get; }

    /// <summary>Gets optional NN4 composition weights, used together with the frozen military model.</summary>
    public NeuralCompositionModel? CompositionModel { get; }

    /// <summary>Gets optional NN5 spatial weights for fog search and land expansion.</summary>
    public NeuralExplorationModel? ExplorationModel { get; }

    /// <summary>Gets optional NN6 opening, building and rally weights.</summary>
    public NeuralPlacementModel? PlacementModel { get; }

    /// <summary>Retains validated models without changing their compatibility metadata.</summary>
    private NeonModelBundle(string id, NeuralEconomyModel economy, NeuralStrategyModel strategy, NeuralCombatModel? combat, NeuralCompositionModel? composition, NeuralExplorationModel? exploration, NeuralPlacementModel? placement)
    {
        Id = id;
        EconomyModel = economy;
        StrategyModel = strategy;
        CombatModel = combat;
        CompositionModel = composition;
        ExplorationModel = exploration;
        PlacementModel = placement;
    }

    /// <summary>Loads hash-pinned model paths relative to a strict manifest; economy and strategy are required.</summary>
    public static NeonModelBundle Load(string path)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return Load(File.ReadAllBytes(path), name => File.ReadAllBytes(Path.Combine(directory, name)));
    }

    /// <summary>Loads the validated decision-improvement bundle from assembly resources without temporary files.</summary>
    public static NeonModelBundle LoadEmbedded() => Load(ReadResource("bundle-adaptive.json"), ReadResource);

    /// <summary>Computes SHA-256 of UTF-8 JSON with CRLF normalized to LF, preserving all other bytes.</summary>
    public static string ComputeHash(ReadOnlySpan<byte> json)
    {
        if (!json.Contains((byte)'\r'))
            return Convert.ToHexString(SHA256.HashData(json));

        byte[] normalized = new byte[json.Length];
        int length = 0;
        for (int index = 0; index < json.Length; index++)
        {
            if (json[index] == '\r' && index + 1 < json.Length && json[index + 1] == '\n')
                continue;

            normalized[length++] = json[index];
        }

        return Convert.ToHexString(SHA256.HashData(normalized.AsSpan(0, length)));
    }

    /// <summary>Reads one immutable embedded checkpoint.</summary>
    private static byte[] ReadResource(string name)
    {
        using var stream = typeof(NeonModelBundle).Assembly.GetManifestResourceStream(name == "economy.json" ? "Neon.EconomyModel" : "Neon.Models." + name)
            ?? throw new InvalidDataException("Missing embedded Neon model: " + name);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>Checks that every policy required by the default player is present.</summary>
    public void ValidateComplete()
    {
        if (CombatModel is null || CompositionModel is null || ExplorationModel is null || PlacementModel is null)
            throw new InvalidDataException("The Neon prototype requires all six models.");
    }

    /// <summary>Uses the same strict manifest and hash checks for disk and embedded bundles.</summary>
    private static NeonModelBundle Load(byte[] manifest, Func<string, byte[]> read)
    {
        var data = JsonSerializer.Deserialize<Manifest>(manifest, new JsonSerializerOptions
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        }) ?? throw new InvalidDataException("Missing Neon model bundle.");

        if (data.Format != Schema)
        {
            throw new InvalidDataException("Incompatible Neon model bundle format.");
        }

        using var economyStream = new MemoryStream(ReadModel(read, data.EconomyModel, data.EconomySha256));
        using var strategyStream = new MemoryStream(ReadModel(read, data.StrategyModel, data.StrategySha256));
        var economy = NeuralEconomyModel.Load(economyStream);
        var strategy = NeuralStrategyModel.Load(strategyStream);

        NeuralCombatModel? combat = null;
        if (data.CombatModel is not null || data.CombatSha256 is not null)
        {
            using var combatStream = new MemoryStream(ReadModel(read, data.CombatModel, data.CombatSha256));
            combat = NeuralCombatModel.Load(combatStream);
        }
        NeuralCompositionModel? composition = null;
        if (data.CompositionModel is not null || data.CompositionSha256 is not null)
        {
            if (combat is null) throw new InvalidDataException("NN4 requires a frozen combat model.");
            using var stream = new MemoryStream(ReadModel(read, data.CompositionModel, data.CompositionSha256));
            composition = NeuralCompositionModel.Load(stream);
        }
        NeuralExplorationModel? exploration = null;
        if (data.ExplorationModel is not null || data.ExplorationSha256 is not null)
        {
            if (composition is null) throw new InvalidDataException("NN5 requires the frozen NN4 bundle.");
            using var stream = new MemoryStream(ReadModel(read, data.ExplorationModel, data.ExplorationSha256));
            exploration = NeuralExplorationModel.Load(stream);
        }
        NeuralPlacementModel? placement = null;
        if (data.PlacementModel is not null || data.PlacementSha256 is not null)
        {
            if (exploration is null) throw new InvalidDataException("NN6 requires the frozen NN5 bundle.");
            using var stream = new MemoryStream(ReadModel(read, data.PlacementModel, data.PlacementSha256));
            placement = NeuralPlacementModel.Load(stream);
        }
        return new(ComputeHash(manifest), economy, strategy, combat, composition, exploration, placement);
    }

    /// <summary>Checks model bytes with CRLF normalized to LF, preventing unnoticed checkpoint replacement.</summary>
    private static byte[] ReadModel(Func<string, byte[]> read, string? path, string? expectedHash)
    {
        if (string.IsNullOrWhiteSpace(path) || expectedHash is null || expectedHash.Length != 64 ||
            !expectedHash.All(char.IsAsciiHexDigit))
        {
            throw new InvalidDataException("Neon bundles require model paths and their SHA-256 hashes.");
        }

        byte[] bytes = read(path);
        if (!string.Equals(ComputeHash(bytes), expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Neon model hash does not match the manifest: {path}");
        }

        return bytes;
    }

    /// <summary>Strict manifest fields; absent models never imply a reference-policy fallback.</summary>
    private sealed class Manifest
    {
        public string? Format { get; init; }
        public string? EconomyModel { get; init; }
        public string? EconomySha256 { get; init; }
        public string? StrategyModel { get; init; }
        public string? StrategySha256 { get; init; }
        public string? CombatModel { get; init; }
        public string? CombatSha256 { get; init; }
        public string? CompositionModel { get; init; }
        public string? CompositionSha256 { get; init; }
        public string? ExplorationModel { get; init; }
        public string? ExplorationSha256 { get; init; }
        public string? PlacementModel { get; init; }
        public string? PlacementSha256 { get; init; }
    }
}
