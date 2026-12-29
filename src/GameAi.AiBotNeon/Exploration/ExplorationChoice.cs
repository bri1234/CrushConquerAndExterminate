using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Actions ranked separately for scout assignment and economic source permission.</summary>
public enum ExplorationAction { Wait, Scout, Expand, Continue }

/// <summary>A detached legal assignment or source, with exactly the inputs scored by the network.</summary>
public sealed record ExplorationChoice(ExplorationAction Action, Guid? Unit, Guid? Source,
    FixedVector2 Destination, double[] Features, bool Group = false);
