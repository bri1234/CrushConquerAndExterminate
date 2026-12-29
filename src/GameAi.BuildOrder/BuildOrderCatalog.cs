using System.Collections.ObjectModel;

namespace GameAi.BuildOrder;

/// <summary>Engine-independent description of one product that a build order can name.</summary>
public sealed record BuildOrderProduct(int Id, int Cost, int ProducerId, int RequiredLevel, bool IsBuilding,
    int MaximumCount = int.MaxValue, int? GrantedUnitId = null, bool Upgradeable = false, bool IsResearch = false,
    int RequiredWeaponsDefinitionId = 0, int RequiredWeaponsLevel = 0, int DeploymentTarget = 0, bool IsExtractor = false);

/// <summary>Faction-independent role names that resolve to definition identifiers.</summary>
public static class BuildOrderRoles
{
    public const string Headquarters = nameof(Headquarters);
    public const string PowerStation = nameof(PowerStation);
    public const string OilExtractor = nameof(OilExtractor);
    public const string InfantryFactory = nameof(InfantryFactory);
    public const string VehicleFactory = nameof(VehicleFactory);
    public const string WeaponsBuilding = nameof(WeaponsBuilding);
    /// <summary>Faction-specific building that repairs vehicles.</summary>
    public const string RepairBuilding = nameof(RepairBuilding);
    public const string ResearchBuilding = nameof(ResearchBuilding);
    /// <summary>Faction-specific building with the larger passive resource payment.</summary>
    public const string HighYieldBuilding = nameof(HighYieldBuilding);
    /// <summary>Faction-specific building with the smaller passive resource payment.</summary>
    public const string LowYieldBuilding = nameof(LowYieldBuilding);
    /// <summary>Faction-specific tower requiring weapons level one.</summary>
    public const string TowerLevel1 = nameof(TowerLevel1);
    /// <summary>Faction-specific tower requiring weapons level two.</summary>
    public const string TowerLevel2 = nameof(TowerLevel2);
    /// <summary>Faction-specific tower requiring weapons level three.</summary>
    public const string TowerLevel3 = nameof(TowerLevel3);
    /// <summary>Faction-specific tower requiring weapons level four.</summary>
    public const string TowerLevel4 = nameof(TowerLevel4);

    /// <summary>Infantry types in production-menu order, shared by every faction.</summary>
    public const string InfantryType1 = nameof(InfantryType1);
    public const string InfantryType2 = nameof(InfantryType2);
    public const string InfantryType3 = nameof(InfantryType3);
    public const string InfantryType4 = nameof(InfantryType4);
    public const string InfantryType5 = nameof(InfantryType5);
    public const string InfantryType6 = nameof(InfantryType6);
    public const string InfantryType7 = nameof(InfantryType7);

    /// <summary>Regular vehicle types in production-menu order, shared by every faction.</summary>
    public const string VehicleType1 = nameof(VehicleType1);
    public const string VehicleType2 = nameof(VehicleType2);
    public const string VehicleType3 = nameof(VehicleType3);
    public const string VehicleType4 = nameof(VehicleType4);
    public const string VehicleType5 = nameof(VehicleType5);
    public const string VehicleType6 = nameof(VehicleType6);
    public const string VehicleType7 = nameof(VehicleType7);

    /// <summary>Aircraft types in production-menu order, shared by every faction.</summary>
    public const string AircraftType1 = nameof(AircraftType1);
    public const string AircraftType2 = nameof(AircraftType2);
    public const string AircraftType3 = nameof(AircraftType3);

    public const string Tanker = nameof(Tanker);
    public const string ExtractorVehicle = nameof(ExtractorVehicle);
}

/// <summary>Products, upgrade prices, technology limit and roles of one faction and match.</summary>
public sealed class BuildOrderCatalog
{
    private readonly Dictionary<int, BuildOrderProduct> _deploymentVehicles;

    /// <summary>Products by definition identifier.</summary>
    public IReadOnlyDictionary<int, BuildOrderProduct> Products
    {
        get;
    }

    /// <summary>Upgrade price by level of the research building that performs the upgrade.</summary>
    public IReadOnlyList<int> UpgradeCosts
    {
        get;
    }

    /// <summary>Highest upgrade level allowed in the match.</summary>
    public int TechnologyLimit
    {
        get;
    }

    /// <summary>Definition identifier by role name.</summary>
    public IReadOnlyDictionary<string, int> Roles
    {
        get;
    }

    /// <summary>Detaches the caller's collections and checks that every role names a known product.</summary>
    public BuildOrderCatalog(IEnumerable<BuildOrderProduct> products, IEnumerable<int> upgradeCosts, int technologyLimit,
        IReadOnlyDictionary<string, int> roles)
    {
        Products = new ReadOnlyDictionary<int, BuildOrderProduct>(products.ToDictionary(p => p.Id));
        UpgradeCosts = Array.AsReadOnly(upgradeCosts.ToArray());
        Roles = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(roles));
        if (technologyLimit < 0 || technologyLimit >= UpgradeCosts.Count || Roles.Values.Any(id => !Products.ContainsKey(id)))
        {
            throw new ArgumentException("Invalid technology limit or role.");
        }

        TechnologyLimit = technologyLimit;
        _deploymentVehicles = Products.Values.Where(p => p.DeploymentTarget != 0).GroupBy(p => p.DeploymentTarget)
            .ToDictionary(g => g.Key, g => g.MinBy(p => p.Id)!);
    }

    /// <summary>Finds the vehicle with the lowest identifier that deploys into a building, or null when there is none.</summary>
    public BuildOrderProduct? DeploymentVehicle(int buildingId) => _deploymentVehicles.GetValueOrDefault(buildingId);

    /// <summary>Finds the building that performs upgrades, preferring the research role.</summary>
    public BuildOrderProduct? ResearchBuilding() => Roles.TryGetValue(BuildOrderRoles.ResearchBuilding, out int id)
        ? Products[id] : Products.Values.Where(p => p.IsResearch).OrderBy(p => p.Id).FirstOrDefault();
}
