using GameCoreLib.Render;

namespace GameApp.Application;

/// <summary>Compares three identical passes using real intervals between displayed frames.</summary>
internal sealed class GraphicsBenchmark
{
    private const double WarmupSeconds = 1;
    private const double SampleSeconds = 4;
    private const double PassSeconds = WarmupSeconds + SampleSeconds;
    private static readonly GraphicsQuality[] Presets = [GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High];

    private int _pass;
    private int _frames;
    private int _slowFrames;
    private double _sampleTime;

    internal GraphicsQuality Quality => Presets[_pass];
    internal GraphicsQuality Recommendation { get; private set; } = GraphicsQuality.Low;
    internal double Seconds { get; private set; }
    internal double Progress => (_pass + Seconds / PassSeconds) / Presets.Length;
    internal bool Finished => _pass == Presets.Length;
    internal double[] FramesPerSecond { get; } = new double[Presets.Length];

    /// <summary>Discards shader and texture setup, then checks average throughput and frame pacing.</summary>
    internal void Advance(TimeSpan interval)
    {
        if (Finished || interval <= TimeSpan.Zero) return;

        if (Seconds < WarmupSeconds)
        {
            Seconds = Math.Min(WarmupSeconds, Seconds + interval.TotalSeconds);
            return;
        }

        _frames++;
        if (interval.TotalMilliseconds > 20) _slowFrames++;
        _sampleTime += interval.TotalSeconds;
        Seconds = WarmupSeconds + _sampleTime;
        if (_sampleTime < SampleSeconds) return;

        double fps = _frames / _sampleTime;
        FramesPerSecond[_pass] = fps;
        if (fps >= 57 && _slowFrames <= _frames * 0.05)
        {
            Recommendation = Quality;
        }

        _pass++;
        Seconds = 0;
        _frames = 0;
        _slowFrames = 0;
        _sampleTime = 0;
    }
}
