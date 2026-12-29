using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Explains each idle military producer from current demand, queues and offered legal actions.</summary>
public sealed record ProductionStatus(int Producer, string Reason)
{
    /// <summary>Distinguishes satisfied demand, blocked prerequisites, missing funds and a neural wait.</summary>
    public static IReadOnlyList<ProductionStatus> Capture(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates)
    {
        var result = new List<ProductionStatus>();
        foreach (var building in context.Observation.Buildings)
        {
            var products = context.Definitions.Products.Values.Where(product => product.ProducerId == building.DefinitionId &&
                Composition.ArmyCapabilities.IsCombatUnit(product.Id)).ToArray();
            if (products.Length == 0 || context.Observation.Orders.Any(order => order.ProducerId == building.Id && order.RemainingCount > 0)) continue;
            var goals = context.Demand.Goals.OfType<EconomyUnitGoal>().Where(goal => products.Any(product => product.Id == goal.ProductId) &&
                context.Observation.UnitCount(goal.ProductId, queued: true) < goal.Count).ToArray();
            string reason = goals.Length == 0 ? "target-covered" : goals.All(goal => goal.DeadlineTick <= context.Observation.Tick) ? "deadline-cooldown" :
                candidates.Any(candidate => candidate.Action is { Kind: EconomyActionKind.Produce } action && action.ProducerId == building.Id) ? "available-action" :
                goals.All(goal => context.Definitions.Products[goal.ProductId].Cost > context.SpendableResources) ? "funding" : "prerequisite-or-admission";
            result.Add(new(building.Id, reason));
        }
        return result;
    }
}
