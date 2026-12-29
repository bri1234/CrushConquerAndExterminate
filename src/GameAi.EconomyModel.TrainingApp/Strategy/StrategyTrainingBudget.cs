using System.Diagnostics;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Bounds offline fitting and selection rollouts without changing deterministic match decisions.</summary>
internal sealed class StrategyTrainingBudget : IDisposable
{
    private readonly CancellationTokenSource _cancellation;
    private readonly int _maximumMatches;
    private readonly Stopwatch _timer = Stopwatch.StartNew();
    private int _matches;

    /// <summary>Creates a linked wall-clock limit for the complete optimization stage.</summary>
    internal StrategyTrainingBudget(int maximumMatches, int maximumSeconds, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumMatches, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumSeconds, 1);
        _maximumMatches = maximumMatches;
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _cancellation.CancelAfter(TimeSpan.FromSeconds(maximumSeconds));
    }

    /// <summary>Gets cancellation for offline work only.</summary>
    internal CancellationToken Token => _cancellation.Token;
    /// <summary>Gets rollouts admitted across fitting and validation selection.</summary>
    internal int Matches => Volatile.Read(ref _matches);
    /// <summary>Gets elapsed fitting time.</summary>
    internal double Seconds => _timer.Elapsed.TotalSeconds;

    /// <summary>Reserves one rollout atomically before any simulation work begins.</summary>
    internal void StartMatch()
    {
        lock (_timer)
        {
            Token.ThrowIfCancellationRequested();
            if (_matches >= _maximumMatches)
                throw new InvalidOperationException("Strategy training match budget exhausted; the checkpoint is not acceptance evidence.");
            _matches++;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _cancellation.Dispose();
}
