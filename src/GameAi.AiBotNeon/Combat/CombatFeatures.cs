namespace GameAi.AiBotNeon.Combat;

/// <summary>Stable feature indices; slots 0-6 encode actions and 22-28 encode continuation, followed by situation inputs.</summary>
public static class CombatFeatures
{
    public const int GroupSize = 7;
    public const int GroupHealth = 8;
    public const int LocalPowerShare = 9;
    public const int NearbyEnemyShare = 10;
    public const int TravelDistance = 11;
    public const int HomeDistance = 12;
    public const int ThreatensHome = 13;
    public const int TargetPowerShare = 14;
    public const int TargetHealth = 15;
    public const int Armor = 16;
    public const int WeaponRange = 17;
    public const int TargetRange = 18;
    public const int GroupSpread = 19;
    public const int SameOrder = 20;
    public const int EnemyVisible = 21;
    public const int ContinuationOffset = 22;
    public const int RecentDamage = 29;
    public const int RecentLosses = 30;
    public const int EnemyInfantry = 31;
    public const int EnemyVehicles = 32;
    public const int EnemyAircraft = 33;
    public const int TargetValue = 34;
    public const int EconomicTarget = 35;
    public const int ContactConfidence = 36;
    public const int DestinationPressure = 37;
    public const int Count = 38;
}
