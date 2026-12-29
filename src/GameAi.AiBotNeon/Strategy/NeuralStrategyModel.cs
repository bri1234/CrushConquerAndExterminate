using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Immutable strategy weights with strict observation, package and feature metadata.</summary>
public sealed class NeuralStrategyModel
{
    /// <summary>The strategy-specific model envelope; economy models cannot be loaded as strategy models.</summary>
    public const string Schema = "neon-strategy-model-1";
    private readonly double[] _weights;
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Gets hidden layer width.</summary>
    public int HiddenUnits { get; }
    /// <summary>Gets the training random seed.</summary>
    public int Seed { get; }
    /// <summary>Gets total parameter count.</summary>
    public int ParameterCount => _weights.Length;

    /// <summary>Copies and validates finite bounded weights.</summary>
    public NeuralStrategyModel(int hiddenUnits, IEnumerable<double> weights, int seed)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (hiddenUnits is < 1 or > NeuralEconomyModel.MaximumHiddenUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(hiddenUnits));
        }
        _weights = weights.ToArray();
        if (_weights.Length != DenseRankingNetwork.WeightCount(hiddenUnits, StrategyCandidateEncoder.Count) ||
            _weights.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100))
        {
            throw new ArgumentException("Invalid strategy weights.");
        }
        HiddenUnits = hiddenUnits;
        Seed = seed;
    }

    /// <summary>Scores a finite normalized candidate vector without mutable inference buffers.</summary>
    public double Score(ReadOnlySpan<double> features)
    {
        if (features.Length != StrategyCandidateEncoder.Count)
        {
            throw new ArgumentException("Strategy input dimensions do not match.", nameof(features));
        }
        foreach (double value in features)
        {
            if (!double.IsFinite(value) || value is < -1 or > 1)
            {
                throw new ArgumentException("Strategy inputs must be finite and normalized.", nameof(features));
            }
        }
        return DenseRankingNetwork.Score(_weights, HiddenUnits, features, []);
    }

    /// <summary>Copies trainable parameters without exposing inference storage.</summary>
    public double[] CopyWeights() => (double[])_weights.Clone();

    /// <summary>Writes a complete model; checkpoint replacement is the host's responsibility.</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new ModelData
    {
        Format = Schema, Observation = StrategyFeatureEncoder.Schema, Encoder = StrategyCandidateEncoder.Schema,
        Packages = StrategyCandidates.Schema, HiddenUnits = HiddenUnits, Seed = Seed, Weights = _weights,
    }, Json));

    /// <summary>Loads a strategy file and validates its complete metadata.</summary>
    public static NeuralStrategyModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Loads a model without taking ownership of the supplied stream.</summary>
    public static NeuralStrategyModel Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var data = JsonSerializer.Deserialize<ModelData>(stream, Json) ?? throw new InvalidDataException("Missing strategy model.");
        if (data.Format != Schema || data.Observation != StrategyFeatureEncoder.Schema || data.Encoder != StrategyCandidateEncoder.Schema ||
            data.Packages != StrategyCandidates.Schema || data.Weights is null)
        {
            throw new InvalidDataException("Incompatible or incomplete strategy model.");
        }
        return new(data.HiddenUnits, data.Weights, data.Seed);
    }

    /// <summary>Serialization fields independent of immutable inference storage.</summary>
    private sealed class ModelData
    {
        public string? Format { get; set; }
        public string? Observation { get; set; }
        public string? Encoder { get; set; }
        public string? Packages { get; set; }
        public int HiddenUnits { get; set; }
        public int Seed { get; set; }
        public double[]? Weights { get; set; }
    }
}
