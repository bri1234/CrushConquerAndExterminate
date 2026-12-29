using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Combat;

/// <summary>A legal group alternative with detached normalized model inputs.</summary>
public sealed record CombatChoice(CombatAction Action, Guid? Target, FixedVector2 Destination,
    double[] Features, CombatAction? ContinuedAction = null);
