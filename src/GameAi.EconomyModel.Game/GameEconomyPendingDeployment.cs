using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Game;

/// <summary>Tracks execution of one selected deployment without choosing another vehicle or source.</summary>
internal sealed partial class GameEconomyPendingDeployment(int tick)
{
    private const int MaximumAttempts = 4;
    private const int MaximumStallTicks = 600;
    private const int MaximumExecutionTicks = 9600;
    private int _startedTick = tick;
    private int _lastProgressTick = tick;
    private int _lastOrderTick = tick;
    private FixedVector2? _lastPosition;

    /// <summary>Gets whether execution needs another order for the same selected target.</summary>
    internal bool NeedsRetry { get; private set; }
    /// <summary>Gets the number of submitted attempts, including the initial accepted command.</summary>
    internal int Attempts { get; private set; } = 1;
    /// <summary>Gets the observed execution condition requiring a retry.</summary>
    internal string RetryReason { get; private set; } = string.Empty;
    /// <summary>Gets the explicit reason why this commitment ended unsuccessfully.</summary>
    internal string Failure { get; private set; } = string.Empty;

    /// <summary>Retains progress and marks bounded retries after cancellation or a stationary route.</summary>
    internal bool Observe(AiWorldView world, Guid vehicleId, Guid? sourceId, bool transforming)
    {
        var vehicle = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == vehicleId);
        var source = sourceId is Guid id ? world.VisibleOilPatchObservations.FirstOrDefault(source => source.Id == id) : null;
        // Losing sight of a previously accepted target is uncertainty, not proof that it became unusable.
        Failure = vehicle is null && !transforming ? "deployment vehicle or unfinished extractor was destroyed" :
            sourceId is not null && !transforming && source is not null && (source.IsOccupied || source.IsBurning || source.OilContent == 0)
                ? "selected oil source is no longer usable" :
            world.CurrentTick - _startedTick >= MaximumExecutionTicks ? "deployment exceeded its bounded execution period" : string.Empty;
        if (Failure.Length > 0)
        {
            return false;
        }
        if (transforming)
        {
            NeedsRetry = false;
            return true;
        }
        if (_lastPosition != vehicle!.Position)
        {
            _lastPosition = vehicle.Position;
            _lastProgressTick = world.CurrentTick;
        }
        // Clearing a blocked action does not stop the engine's movement. Let that route finish
        // before rearming deployment; repeatedly resetting it can prevent congestion detours.
        bool cancelled = sourceId is not null && (vehicle.PendingActionKind != UnitActionKind.DeployOilExtractor || vehicle.TargetEntityId != sourceId);
        bool arrived = source is not null && vehicle.Position == source.Position;
        bool stalled = world.CurrentTick - _lastProgressTick >= MaximumStallTicks;
        NeedsRetry = (cancelled && arrived || stalled) && world.CurrentTick > _lastOrderTick;
        RetryReason = cancelled ? "engine cancelled the selected deployment; reissue the same vehicle/source" :
            "vehicle made no positional progress for 600 ticks; replan the same deployment";
        if (NeedsRetry && Attempts >= MaximumAttempts)
        {
            Failure = $"selected deployment did not complete after {Attempts} attempts ({RetryReason})";
            return false;
        }
        return true;
    }

    /// <summary>Rearms only the original deployment after arrival or an observed stationary route.</summary>
    internal AiCommandResult Retry(AiWorldView world, AiCommandIssuer commands, Guid vehicleId, AiOilPatchObservation? source)
    {
        var result = source is null ? commands.DeployHeadquarters(vehicleId) : commands.DeployOilExtractor(vehicleId, source.Id);
        Retried(world.CurrentTick, result.Accepted);
        return result;
    }

    /// <summary>Counts an attempt and resets movement monitoring without changing the original commitment.</summary>
    private void Retried(int tick, bool accepted)
    {
        Attempts++;
        _lastOrderTick = tick;
        _lastProgressTick = tick;
        NeedsRetry = false;
        if (!accepted)
        {
            RetryReason = "retry was rejected by the current game rules";
        }
    }
}
