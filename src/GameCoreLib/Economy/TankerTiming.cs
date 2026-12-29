namespace GameCoreLib.Economy;

/// <summary>Maps oil-transfer steps and payment boundaries onto simulation ticks.</summary>
public static class TankerTiming
{
    /// <summary>The transfer scheduler frequency at normal speed.</summary>
    public const int StepsPerSecond = 30;
    /// <summary>The delay before oil starts flowing at an extractor.</summary>
    public const int LoadingDelaySteps = 61;
    /// <summary>The global interval between resource payments, in 30 Hz steps.</summary>
    public const int PaymentIntervalSteps = 32;
    /// <summary>The maximum number of resources credited by one payment.</summary>
    public const int ResourcesPerPayment = 32;

    /// <summary>Gets the 30 Hz steps completed by a simulation tick.</summary>
    private static long StepsAt(int tick) => (long)tick * StepsPerSecond / GameRules.TicksPerSecond;

    /// <summary>Gets the transfer steps due on one simulation tick.</summary>
    internal static int GetTransferSteps(int tick) => checked((int)(StepsAt(tick) - StepsAt(tick - 1)));

    /// <summary>Checks whether a global payment boundary falls on this simulation tick.</summary>
    internal static bool IsPaymentTick(int tick) =>
        StepsAt(tick) / PaymentIntervalSteps != StepsAt(tick - 1) / PaymentIntervalSteps;

    /// <summary>Gets the completion tick of an uninterrupted loading operation, including its delay.</summary>
    public static int GetLoadingCompletionTick(int startTick, int oilAmount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startTick);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(oilAmount);
        return TickAt(StepsAt(startTick) + LoadingDelaySteps + oilAmount);
    }

    /// <summary>Gets the first payment tick strictly after the supplied tick.</summary>
    public static int GetNextPaymentTick(int tick)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        return TickAt((StepsAt(tick) / PaymentIntervalSteps + 1) * PaymentIntervalSteps);
    }

    /// <summary>Gets the last payment tick for a resource buffer opened at the supplied tick.</summary>
    public static int GetUnloadingCompletionTick(int startTick, int resources)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startTick);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(resources);
        long payments = ((long)resources + ResourcesPerPayment - 1) / ResourcesPerPayment;
        return TickAt((StepsAt(startTick) / PaymentIntervalSteps + payments) * PaymentIntervalSteps);
    }

    /// <summary>Rounds a 30 Hz step up to the simulation tick that processes it.</summary>
    private static int TickAt(long step) =>
        checked((int)((step * GameRules.TicksPerSecond + StepsPerSecond - 1) / StepsPerSecond));
}
