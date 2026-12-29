namespace GameAi.AiBotNeon.Exploration;

/// <summary>Stable NN5 input positions; the first four positions encode <see cref="ExplorationAction"/>.</summary>
public static class ExplorationFeatures
{
    public const int IsExpansion = 4;
    public const int Information = 5;
    public const int Staleness = 6;
    public const int TravelCost = 7;
    public const int ObservedRisk = 8;
    public const int Health = 9;
    public const int KnownContact = 10;
    public const int Continuation = 11;
    public const int OilStock = 12;
    public const int NeedsIncome = 13;
    public const int Resources = 14;
    public const int VisibleBuildings = 15;
    public const int Engaged = 16;
    public const int Blocked = 17;
    public const int GroupSize = 18;
    public const int ObserveSource = 19;
}
