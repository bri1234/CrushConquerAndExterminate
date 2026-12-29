using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Derives short changes exclusively from visible strategy and reachable combat options.</summary>
internal sealed class VisibleTrends(bool fog)
{
    private float[]? _previous;
    private int? _seen;

    /// <summary>Keeps unknown strength distinct from confirmed absence on an uncovered map.</summary>
    internal float[] Encode(Position p)
    {
        float[] x = p.State;
        if (x.Length != 48) throw new InvalidDataException("Missing visible state.");
        if (x[26] > 0) _seen = p.Tick;
        _previous ??= x;
        float[] features = [.. x, Delta(6), Delta(1), Delta(36), Delta(7), Delta(20), Delta(18),
            Delta(16), Delta(28), Delta(37), Delta(38), p.Route ? 1 : 0,
            _seen.HasValue ? Math.Clamp((p.Tick - _seen.Value) / 1200f, 0, 1) : 1,
            fog && x[26] == 0 ? 1 : 0, !fog && x[26] == 0 ? 1 : 0];
        _previous = x;
        return features;

        /// <summary>Uses the previous sampled observation from this match only.</summary>
        float Delta(int i) => Math.Clamp(x[i] - _previous[i], -1, 1);
    }

    /// <summary>Single-group ablations preserve an identical input layout for all temporal models.</summary>
    internal static float[] Select(float[] frame, string group)
    {
        if (group == "base") return frame[..48];
        var selected = frame.ToArray();
        if (group == "all") return selected;
        for (int i = 48; i < selected.Length; i++)
        {
            string feature = i switch { <= 51 => "forces", <= 54 => "economy", <= 58 => "pressure", _ => "sightings" };
            if (feature != group) selected[i] = 0;
        }
        return selected;
    }
}
