using System.Security.Cryptography;
using System.Text.Json.Nodes;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Requires complete, compatible, hash-pinned neural policies for the prototype release.</summary>
public sealed class ReleaseModelTests
{
    /// <summary>All six policies and their manifest can change line endings independently without changing bundle identity or weights.</summary>
    [Theory]
    [InlineData("\n", "\n")]
    [InlineData("\n", "\r\n")]
    [InlineData("\r\n", "\n")]
    [InlineData("\r\n", "\r\n")]
    public void BundleIdentityAndWeightsIgnoreLineEndings(string modelLineEnding, string manifestLineEnding)
    {
        string directory = Path.Combine(Path.GetTempPath(), "neon-line-endings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var expected = FullGameBundle.Save(NeonModelBundle.LoadEmbedded(), directory);
            foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
            {
                string lineEnding = Path.GetFileName(path) == "bundle.json" ? manifestLineEnding : modelLineEnding;
                File.WriteAllText(path, File.ReadAllText(path).ReplaceLineEndings(lineEnding));
            }

            var actual = NeonModelBundle.Load(Path.Combine(directory, "bundle.json"));
            Assert.Equal(expected.Id, actual.Id);
            foreach (string policy in FullGameBundle.Policies)
                Assert.Equal(FullGameBundle.Weights(expected, policy), FullGameBundle.Weights(actual, policy));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Normalizing line endings must not let altered weights pass an unchanged manifest checksum.</summary>
    [Theory]
    [InlineData("economy")]
    [InlineData("strategy")]
    [InlineData("combat")]
    [InlineData("composition")]
    [InlineData("exploration")]
    [InlineData("placement")]
    public void ChangedWeightsAreRejectedAfterLineEndingConversion(string policy)
    {
        string directory = Path.Combine(Path.GetTempPath(), "neon-changed-weights-" + Guid.NewGuid().ToString("N"));
        try
        {
            FullGameBundle.Save(NeonModelBundle.LoadEmbedded(), directory);
            string path = Path.Combine(directory, policy + ".json");
            var data = JsonNode.Parse(File.ReadAllText(path))!;
            data["Weights"]![0] = data["Weights"]![0]!.GetValue<double>() + 0.01;
            File.WriteAllText(path, data.ToJsonString(new() { WriteIndented = true }).ReplaceLineEndings("\r\n"));

            var failure = Assert.Throws<InvalidDataException>(() => NeonModelBundle.Load(Path.Combine(directory, "bundle.json")));
            Assert.Equal($"Neon model hash does not match the manifest: {policy}.json", failure.Message);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    /// <summary>The default bundle contains every required policy.</summary>
    [Fact]
    public void EmbeddedBundleContainsEveryPolicy()
    {
        var bundle = NeonModelBundle.LoadEmbedded();
        bundle.ValidateComplete();
    }

    /// <summary>Pins the four retained policies and both independently retrained decision policies bit for bit.</summary>
    [Theory]
    [InlineData("economy", "2BD5826782A52188736DA49751DD6CCF29D55EEA3A036E31CD9459BF8CE666B0")]
    [InlineData("strategy", "F2FBFE430E28662431A81CB122766B8CBD24920505C8D66849E905F6DAC14051")]
    [InlineData("combat", "5A18C32A7A8AA04062E4ABC23C823EE3A20D4207941C63326E9496A5EE857F13")]
    [InlineData("composition", "AE9DF9D71C939E7380768AFEF174DA26CEA58B1672DCA8E576F2B271E701A1F1")]
    [InlineData("exploration", "F46C9BE745F7D7B79E3BB029C47827B8F3040F19E57168C18B2ABCE42D19FD75")]
    [InlineData("placement", "F23DA35A0A865BE359F92F7CFBAD0AF830FFA9BE0F9885BC2613B42DDB63127C")]
    public void ReleaseRetainsAllSelectedWeights(string policy, string expectedHash)
    {
        var weights = FullGameBundle.Weights(NeonModelBundle.LoadEmbedded(), policy);
        byte[] bytes = weights.SelectMany(BitConverter.GetBytes).ToArray();
        Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    /// <summary>Invalid schemas, dimensions and weights cannot be hidden behind an updated file checksum.</summary>
    [Theory]
    [InlineData("economy")]
    [InlineData("strategy")]
    [InlineData("combat")]
    [InlineData("composition")]
    [InlineData("exploration")]
    [InlineData("placement")]
    public void EveryPolicyRejectsIncompatibleContent(string policy)
    {
        foreach (string defect in new[] { "schema", "dimensions", "nonfinite" })
        {
            string directory = Path.Combine(Path.GetTempPath(), "neon-release-model-" + Guid.NewGuid().ToString("N"));
            try
            {
                FullGameBundle.Save(NeonModelBundle.LoadEmbedded(), directory);
                string path = Path.Combine(directory, policy + ".json");
                var data = JsonNode.Parse(File.ReadAllText(path))!;
                switch (defect)
                {
                    case "schema": data["Format"] = "incompatible"; break;
                    case "dimensions": data["Weights"]!.AsArray().RemoveAt(0); break;
                    case "nonfinite": data["Weights"]![0] = JsonNode.Parse("1e999"); break;
                }
                File.WriteAllText(path, data.ToJsonString());
                string manifestPath = Path.Combine(directory, "bundle.json");
                var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
                string prefix = char.ToUpperInvariant(policy[0]) + policy[1..];
                manifest[prefix + "Sha256"] = NeonModelBundle.ComputeHash(File.ReadAllBytes(path));
                File.WriteAllText(manifestPath, manifest.ToJsonString());
                var failure = Record.Exception(() => NeonModelBundle.Load(manifestPath));
                Assert.True(failure is ArgumentException or InvalidDataException or System.Text.Json.JsonException,
                    $"{policy}/{defect} must be rejected explicitly: {failure}");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        }
    }
}
