using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Game;

/// <summary>Supplies a bot's building sites and optional clearance to the shared economic executor.</summary>
/// <remarks>Queries must not issue commands. Borrowed world views and command issuers must not be retained.</remarks>
public interface IGameEconomyBuildingPlacement
{
    /// <summary>Clears local owned blockers without changing the selected deployment vehicle or source.</summary>
    void ClearDeploymentBlockers(AiWorldView world, AiCommandIssuer commands, Guid vehicleId) { }

    /// <summary>Finds a site that is legal now or after moving the player's blocking units.</summary>
    FixedVector2? FindPosition(AiWorldView world, int definitionId, Guid producerId);

    /// <summary>Prepares the chosen site, returning false while clearance requires another decision.</summary>
    bool Prepare(AiWorldView world, AiCommandIssuer commands, int definitionId, FixedVector2 position);
}
