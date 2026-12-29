using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>Detached host save state for the current headquarters deployment.</summary>
public sealed record HeadquartersDeploymentState(Point? Anchor, bool NeedsRecovery, int MoveOrders,
    int? ArrivalTick, Point[] Rejected, Dictionary<Guid, int> Clearance);
