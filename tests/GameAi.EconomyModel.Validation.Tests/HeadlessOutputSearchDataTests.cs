using System.Security.Cryptography;
using System.Text.Json;
using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks actor identity, training partition isolation and preservation of actual actor choices.</summary>
public sealed class HeadlessOutputSearchDataTests
{
    /// <summary>Teacher labels cannot replace actor decisions, and held-out or unrelated evidence is rejected.</summary>
    [Fact]
    public void AnchorsRequireOriginalActorAndTrainingCases()
    {
        string root = Path.Combine(Path.GetTempPath(), "neon-output-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var configuration = new HeadlessTrainingConfiguration
            {
                UseRecoveryCurriculum = true, TrainingPerFaction = 12,
                ValidationPerFaction = 12, EvaluationPerFaction = 12,
            };
            var partitions = configuration.Episodes();
            string urgent = partitions.Training.First(episode => episode.Category == "saving-urgent").Name;
            double[] weights = new double[EconomyFeatureEncoder.Count + 2];
            weights[0] = 1;
            weights[^1] = 1;
            var model = new NeuralEconomyModel(1, weights, 1729);
            string modelPath = Path.Combine(root, "model.json");
            string examples = Path.Combine(root, "examples.jsonl");
            model.Save(modelPath);
            File.WriteAllText(Path.Combine(root, "provenance.json"), JsonSerializer.Serialize(new
            {
                InitialModelSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(modelPath))),
            }));
            double[] zero = new double[EconomyFeatureEncoder.Count];
            double[] positive = (double[])zero.Clone();
            positive[0] = 1;
            var row = new { Episode = urgent, Source = "initial", Features = new[] { zero, positive }, Target = 0 };
            File.WriteAllText(examples, JsonSerializer.Serialize(row));
            var data = HeadlessOutputSearchData.Load(examples, modelPath, model, configuration);
            Assert.Equal(1, Assert.Single(data.Anchors).Target);
            Assert.Same(data.Anchors[0], Assert.Single(data.All));

            File.WriteAllText(examples, JsonSerializer.Serialize(row with { Episode = partitions.Validation[0].Name }));
            Assert.Throws<InvalidDataException>(() => HeadlessOutputSearchData.Load(examples, modelPath, model, configuration));
            File.WriteAllText(examples, JsonSerializer.Serialize(row with { Source = "counterexample" }));
            Assert.Throws<InvalidDataException>(() => HeadlessOutputSearchData.Load(examples, modelPath, model, configuration));
            File.WriteAllText(examples, JsonSerializer.Serialize(row));
            File.AppendAllText(modelPath, " ");
            Assert.Throws<InvalidDataException>(() => HeadlessOutputSearchData.Load(examples, modelPath, model, configuration));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
