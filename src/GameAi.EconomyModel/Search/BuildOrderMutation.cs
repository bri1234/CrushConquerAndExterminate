using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>A mutated, normalized build order and the operations applied to create it, in order.</summary>
public sealed record BuildOrderMutation(BuildOrderStrategy Strategy, IReadOnlyList<BuildOrderMutationOperation> Operations);

/// <summary>Changes that a mutation can make to a build order.</summary>
public enum BuildOrderMutationOperation
{
    /// <summary>Inserts a search token at a random position.</summary>
    InsertStep,

    /// <summary>Removes a random entry.</summary>
    DeleteEntry,

    /// <summary>Inserts a copy of a random step without explicit target after it, so that it targets the next count or level.</summary>
    DuplicateStep,

    /// <summary>Swaps two adjacent entries.</summary>
    SwapNeighbours,

    /// <summary>Moves a random entry to a random position.</summary>
    MoveEntry,

    /// <summary>Inserts a wait for the preceding steps.</summary>
    InsertWait,

    /// <summary>Inserts a credit one step away from the credit in effect.</summary>
    InsertCredit,

    /// <summary>Inserts a producer limit one step away from the limit in effect.</summary>
    InsertLimit,

    /// <summary>Changes a credit or limit entry by one step.</summary>
    ChangeParameter,

    /// <summary>Changes the level or the number of buildings of an upgrade by one.</summary>
    ChangeUpgrade,

    /// <summary>Adds a sustained unit.</summary>
    AddSustain,

    /// <summary>Removes a sustained unit.</summary>
    RemoveSustain,

    /// <summary>Replaces a sustained unit by another.</summary>
    ReplaceSustain,

    /// <summary>Swaps two sustained units.</summary>
    SwapSustain,

    /// <summary>Changes the initial credit by one step.</summary>
    ChangeInitialCredit,

    /// <summary>Changes the initial producer limit by one.</summary>
    ChangeInitialLimit,
}
