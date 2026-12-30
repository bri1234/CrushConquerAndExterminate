using GameCoreLib.Actions;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;

namespace GameCoreLib.Render;

/// <summary>Tracks a single unit across draw calls and changes of mesh detail.</summary>
internal sealed class ModelAnimationController
{
    private Vector2 _position;
    private float? _lastTime;
    private byte _heading;

    /// <summary>Gets the bank around the forward axis, in radians.</summary>
    internal float Bank { get; private set; }

    private uint _shotSequence;
    private int _secondaryGroup;
    private float _shotTime = float.NegativeInfinity;

    internal float Phase { get; private set; }
    internal float Motion { get; private set; }
    internal float Attack { get; private set; }
    internal float AttackTime { get; private set; }
    internal float Flash { get; private set; }
    internal bool SecondaryShot { get; private set; }
    internal float Recoil { get; private set; }

    /// <summary>Advances the ground cycle by distance and blends from the current weights on interruption.</summary>
    internal void Advance(MobileEntity unit, float scale, float seconds)
    {
        Vector2 position = unit.Position.ToVector2();
        float elapsed = seconds - (_lastTime ?? seconds);
        bool continuous = _lastTime.HasValue && elapsed is >= 0 and < 0.5f;
        if (continuous && unit is not Aircraft)
        {
            float distance = ModelAlignment.Ground(position - _position).Length();
            Phase = (Phase + distance / (scale * CycleLength(unit.DefinitionId))) % 1;
        }

        if (unit is Aircraft aircraftModel)
        {
            UpdateBank(aircraftModel, continuous, elapsed);
        }

        // FiringSteps includes wind-up and recovery. Only an emitted projectile advances ShotSequence.
        if (!continuous)
        {
            _shotTime = float.NegativeInfinity;
        }
        else if (unit.ShotSequence != _shotSequence)
        {
            _shotTime = seconds;
            SecondaryShot = unit.SecondaryMuzzleGroupIndex != _secondaryGroup;
        }

        _secondaryGroup = unit.SecondaryMuzzleGroupIndex;
        _shotSequence = unit.ShotSequence;
        float age = seconds - _shotTime;
        float recovery = Math.Max(0, 1 - age / 0.18f);
        Flash = Math.Max(0, 1 - age / 0.075f);
        Recoil = SecondaryShot ? 0 : recovery * recovery;

        bool moving = unit is Aircraft aircraft ? aircraft.IsAirborne
            : Rolls(unit.DefinitionId) || unit.Velocity != FixedVector2.Zero;
        bool aiming = unit.IsFiring || unit is Infantry infantry &&
            (age < 0.12f || infantry.IdlePoseKind == UnitIdlePoseKind.AttackPose ||
             !moving && infantry.PendingActionKind == UnitActionKind.Attack);
        float delta = continuous ? elapsed : 1;
        Motion = Fade(Motion, moving, delta / 0.15f);
        Attack = Fade(Attack, aiming, delta / (aiming ? 0.10f : 0.15f));

        if (unit.IsFiring)
        {
            int duration = MuzzleCatalog.GetFiringDurationTicks(unit.DefinitionId, 0, unit.FiringStartAngle);
            AttackTime = Math.Clamp(1 - unit.FiringTicks / (float)Math.Max(1, duration), 0, 1);
        }
        else if (aiming || Attack == 0)
        {
            AttackTime = 0;
        }

        _position = position;
        _lastTime = seconds;
    }

    /// <summary>Rolls into a turn and eases back to level flight as the heading steadies.</summary>
    private void UpdateBank(Aircraft aircraft, bool continuous, float elapsed)
    {
        if (!continuous || aircraft.FlightState != AircraftFlightState.Flying)
        {
            Bank = 0;
        }
        else if (elapsed > 0)
        {
            int change = UnitTurning.GetSignedDifference(_heading, aircraft.BodyAngle);
            float desired = change * .005f / elapsed;
            Bank = Math.Clamp(Bank + (desired - Bank) * (1 - MathF.Exp(-7 * elapsed)), -.55f, .55f);
        }

        _heading = aircraft.BodyAngle;
    }

    /// <summary>Limits the weight change to one transition per configured interval.</summary>
    private static float Fade(float current, bool active, float step) =>
        Math.Clamp(current + (active ? step : -step), 0, 1);

    /// <summary>Rotating parts stop where they are, without rewinding through the chassis.</summary>
    private static bool Rolls(int id) => id is 42 or 43 or 44 or 45 or 46 or 48 or 50 or 51 or 53
        or 54 or 56 or 57 or 65 or 68 or 133 or 135 or 136 or 138 or 139 or 141 or 154;

    /// <summary>
    /// Ground travel per Move_loop in GLB units. Use the belt perimeter, wheel circumference
    /// or planted foot travel per stance, including repeated steps within the same clip.
    /// Hovering and articulated units without a planted foot use an estimated travel distance.
    /// </summary>
    internal static float CycleLength(int id) => id switch
    {
        6 => 0.93f, 7 => 1.08f, 8 => 1.20f,
        9 => 0.98f, 10 => 0.92f, 11 => 1.12f,
        12 => 0.90f, 13 => 0.72f, 14 => 1.17f,
        15 => 0.97f, 16 => 0.65f, 17 => 1.46f,
        18 => 1.15f, 19 => 0.95f, 20 => 1.51f,
        21 => 0.96f, 22 => 0.74f, 23 => 1.52f,
        24 => 1.10f, 25 => 0.72f, 26 => 1.60f,

        42 => 3.45f, 43 => 2.42f, 44 => 5.57f,
        45 => 2.00f, 46 => 3.20f, 47 => 0.55f,
        48 => 1.54f, 49 => 0.55f, 50 => 1.57f,
        51 => 1.82f, 52 => 2.50f, 53 => 1.60f,
        54 => 3.94f, 55 => 4.00f, 56 => 2.54f, 57 => 6.26f,
        58 => 0.47f, 59 => 0.45f, 60 => 0.31f,
        61 => 0.30f, 62 => 0.38f, 63 => 0.39f, 64 => 0.61f,
        65 => 1.04f, 66 => 1.25f, 67 => 2.00f,
        68 => 4.00f, 69 => 3.20f, 70 => 1.58f, 71 => 0.79f,

        133 => 1.51f, 134 => 0.26f, 135 => 0.91f,
        136 => 2.36f, 137 => 0.52f, 138 => 1.19f,
        139 => 3.17f, 140 => 0.44f, 141 => 5.83f,
        148 => 2.10f, 149 => 1.38f, 150 => 1.77f, 154 => 7.54f,
        _ => 1,
    };
}
