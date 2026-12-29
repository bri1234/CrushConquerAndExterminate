namespace GameAi.BuildOrder;

/// <summary>One operational building.</summary>
public sealed record BuildOrderBuilding(int Id, int DefinitionId, int Level);

/// <summary>
/// One running order. Upgrades name their target building; deployments name the building that the
/// vehicle deploys into and have no producer.
/// </summary>
public sealed record BuildOrderProductionOrder(int ProducerId, int ProductId, int RemainingCount, int RemainingCost,
    int? UpgradeTargetId = null, bool Paused = false, bool Deploying = false);

/// <summary>One oil source with its stock, tanker trip and extractor state.</summary>
public sealed record BuildOrderSource(int Id, long Oil, int TravelTicks, bool HasExtractor, bool Deploying);

/// <summary>Observed state that the interpreter needs for one decision.</summary>
public sealed record BuildOrderObservation(int Tick, long Resources, IReadOnlyList<BuildOrderBuilding> Buildings,
    IReadOnlyDictionary<int, int> Units, IReadOnlyList<BuildOrderProductionOrder> Orders, IReadOnlyList<BuildOrderSource> Sources);

/// <summary>Buildings and available units at the start of a match, used for normalization.</summary>
public sealed record BuildOrderInitialState(IReadOnlyList<BuildOrderBuilding> Buildings, IReadOnlyDictionary<int, int> Units);

/// <summary>Kind of an interpreter command.</summary>
public enum BuildOrderActionKind
{
    Produce, Upgrade, Deploy
}

/// <summary>
/// One command: produce one copy of a product at a producer, upgrade a target building at a research
/// building, or deploy a vehicle on a source.
/// </summary>
public sealed record BuildOrderAction(BuildOrderActionKind Kind, int ProductId = 0, int ProducerId = 0, int TargetId = 0, int SourceId = 0);

/// <summary>First observed start and completion of one step, or the reason it was skipped.</summary>
public sealed record BuildStepProgress(int Index, BuildStep Step, int? StartTick, int? CompletionTick, string? SkipReason);
