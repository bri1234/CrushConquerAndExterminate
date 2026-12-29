using System.Text.Json;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Offline estimate of expected match score from a player's observed strategic state.</summary>
internal sealed class NeonValueNetwork
{
    private const string Format = "neon-value-1";
    private const int BaseInputs = StrategyFeatureEncoder.Count;
    internal const int TrendInputs = BaseInputs + 14;
    private readonly int Inputs;
    private const int First = 256;
    private const int Second = 128;
    private int SecondStart => First * (Inputs + 1);
    private int OutputStart => SecondStart + Second * (First + 1);
    internal int ParameterCount => OutputStart + Second + 1;
    private readonly double[] _weights;

    /// <summary>Initializes independent hidden units and a neutral sigmoid output.</summary>
    internal NeonValueNetwork(int seed, int inputs = BaseInputs)
    {
        Inputs = inputs is BaseInputs or TrendInputs ? inputs : throw new ArgumentOutOfRangeException(nameof(inputs));
        _weights = new double[ParameterCount];
        var random = new Random(seed);
        Initialize(random, 0, Inputs, First);
        Initialize(random, SecondStart, First, Second);
    }

    /// <summary>Adopts the privately deserialized parameters after validation.</summary>
    private NeonValueNetwork(double[] weights, int inputs)
    {
        Inputs = inputs;
        _weights = weights;
    }

    /// <summary>Distinguishes the temporal observation contract from the original visible inputs.</summary>
    private static string Schema(int inputs) => inputs == BaseInputs ? StrategyFeatureEncoder.Schema : "neon-trends-1";

    /// <summary>Uses fan-in and fan-out scaling with a zero bias at the end of each row.</summary>
    private void Initialize(Random random, int start, int inputs, int outputs)
    {
        double scale = Math.Sqrt(6.0 / (inputs + outputs));
        for (int row = 0; row < outputs; row++)
            for (int col = 0; col < inputs; col++)
                _weights[start + row * (inputs + 1) + col] = (2 * random.NextDouble() - 1) * scale;
    }

    /// <summary>Runs both hidden layers without changing the model.</summary>
    internal double Predict(ReadOnlySpan<float> state) =>
        Forward(state, stackalloc double[First], stackalloc double[Second]);

    /// <summary>Fits one labeled observation by gradient descent on binary cross-entropy.</summary>
    internal void Train(ReadOnlySpan<float> state, double target, double learningRate)
    {
        if (!double.IsFinite(target) || target is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(target));
        if (!double.IsFinite(learningRate) || learningRate is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(learningRate));

        Span<double> first = stackalloc double[First];
        Span<double> second = stackalloc double[Second];
        double error = Forward(state, first, second) - target;
        Span<double> gradient = stackalloc double[First];
        gradient.Clear();
        _weights[^1] -= learningRate * error;

        for (int j = 0; j < Second; j++)
        {
            double delta = error * _weights[OutputStart + j] * (1 - second[j] * second[j]);
            _weights[OutputStart + j] -= learningRate * error * second[j];
            int offset = SecondStart + j * (First + 1);
            for (int i = 0; i < First; i++)
            {
                gradient[i] += delta * _weights[offset + i];
                _weights[offset + i] -= learningRate * delta * first[i];
            }
            _weights[offset + First] -= learningRate * delta;
        }

        for (int i = 0; i < First; i++)
        {
            double step = learningRate * gradient[i] * (1 - first[i] * first[i]);
            int offset = i * (Inputs + 1);
            for (int k = 0; k < Inputs; k++)
                _weights[offset + k] -= step * state[k];
            _weights[offset + Inputs] -= step;
        }
    }

    /// <summary>Evaluates normalized observation features and keeps the activations for a possible update.</summary>
    private double Forward(ReadOnlySpan<float> state, Span<double> first, Span<double> second)
    {
        if (state.Length != Inputs) throw new ArgumentException("Wrong observation width.", nameof(state));
        foreach (float feature in state)
            if (!float.IsFinite(feature) || feature is < -1 or > 1)
                throw new ArgumentException("Invalid strategy observation.", nameof(state));

        for (int i = 0; i < First; i++)
        {
            int offset = i * (Inputs + 1);
            double sum = _weights[offset + Inputs];
            for (int k = 0; k < Inputs; k++) sum += state[k] * _weights[offset + k];
            first[i] = Math.Tanh(sum);
        }

        double score = _weights[^1];
        for (int j = 0; j < Second; j++)
        {
            int offset = SecondStart + j * (First + 1);
            double sum = _weights[offset + First];
            for (int i = 0; i < First; i++) sum += first[i] * _weights[offset + i];
            second[j] = Math.Tanh(sum);
            score += second[j] * _weights[OutputStart + j];
        }
        return 1 / (1 + Math.Exp(-score));
    }

    /// <summary>Stores the value weights separately from the six action ranking models.</summary>
    internal void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(
        new Checkpoint(Format, Schema(Inputs), Inputs, First, Second, _weights), TrainingJson.Strict));

    /// <summary>Verifies the feature schema, layer dimensions and numeric payload before use.</summary>
    internal static NeonValueNetwork Load(string path)
    {
        var data = JsonSerializer.Deserialize<Checkpoint>(File.ReadAllText(path), TrainingJson.Strict);
        if (data?.Format != Format || data.Encoder != Schema(data.Inputs) || data.Inputs is not (BaseInputs or TrendInputs) ||
            data.First != First || data.Second != Second || data.Weights == null ||
            data.Weights.Length != First * (data.Inputs + 1) + Second * (First + 2) + 1 ||
            data.Weights.Any(weight => !double.IsFinite(weight) || Math.Abs(weight) > 100))
            throw new InvalidDataException("Invalid Neon value checkpoint.");
        return new NeonValueNetwork(data.Weights, data.Inputs);
    }

    /// <summary>Flat row-major layers with per-neuron biases and a scalar output.</summary>
    private sealed record Checkpoint(string Format, string Encoder, int Inputs, int First, int Second, double[] Weights);
}
