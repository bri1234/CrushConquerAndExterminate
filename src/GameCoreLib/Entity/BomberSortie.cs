namespace GameCoreLib.Entity;

/// <summary>Tracks the two bombing runs between takeoff and ground servicing.</summary>
internal sealed class BomberSortie(FixedVector2 home)
{
    internal const int ReloadDuration = 10 * GameRules.TicksPerSecond;
    internal const int PassCount = 2;
    internal const int BombsPerPass = 3;

    /// <summary>Gets the anchor where this aircraft took off, including a flight that began as a move.</summary>
    internal FixedVector2 Home { get; set; } = home;

    /// <summary>Gets the number of passes completed by flying clear of the target.</summary>
    internal int CompletedPasses { get; private set; }

    /// <summary>Gets the number of bombs actually released on this pass.</summary>
    internal int Released { get; private set; }

    /// <summary>Gets whether the bomber has been sent home to reload.</summary>
    internal bool Returning { get; private set; }

    /// <summary>Gets the remaining ground service time in simulation ticks.</summary>
    internal int ReloadTicks { get; private set; }

    /// <summary>Gets whether combat orders must wait for the next sortie.</summary>
    internal bool Unavailable => Returning || ReloadTicks > 0;

    /// <summary>Counts a release only after the projectile has been created.</summary>
    internal void RecordRelease() => Released++;

    /// <summary>Opens the next rack only after the aircraft has left the drop zone.</summary>
    internal void FinishPass(Aircraft bomber)
    {
        Released = 0;
        if (++CompletedPasses == PassCount)
        {
            ReturnHome(bomber);
        }
    }

    /// <summary>Replaces the attack order with a flight back to the original landing site.</summary>
    internal void ReturnHome(Aircraft bomber)
    {
        Returning = true;
        bomber.AssignDestination(Home);
    }

    /// <summary>Starts servicing on touchdown, including a partially spent load.</summary>
    internal void Land()
    {
        if (CompletedPasses > 0 || Released > 0)
        {
            ReloadTicks = ReloadDuration;
        }

        CompletedPasses = 0;
        Released = 0;
        Returning = false;
    }

    /// <summary>Serves one tick while parked.</summary>
    internal void Reload() => ReloadTicks--;

    /// <summary>Restores the sortie without replaying a release or resetting the takeoff point.</summary>
    internal void Restore(FixedVector2 start, int passes, int released, bool returning, int reloadTicks)
    {
        if (passes is < 0 or > PassCount || released is < 0 or > BombsPerPass ||
            reloadTicks is < 0 or > ReloadDuration || passes == PassCount && (!returning || released != 0) ||
            reloadTicks > 0 && (passes != 0 || released != 0 || returning))
        {
            throw new InvalidDataException("Invalid bomber sortie.");
        }

        Home = start;
        CompletedPasses = passes;
        Released = released;
        Returning = returning;
        ReloadTicks = reloadTicks;
    }
}
