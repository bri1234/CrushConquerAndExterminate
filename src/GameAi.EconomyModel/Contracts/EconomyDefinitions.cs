using System.Collections.ObjectModel;
using System.Globalization;

namespace GameAi.EconomyModel;

/// <summary>Immutable, engine-independent description of one product or saved unit design.</summary>
public sealed record EconomyProduct(int Id, string Name, int Cost, int BaseRate, int ProducerId,
    int RequiredLevel, bool IsBuilding, int MaximumCount = int.MaxValue, int? GrantedUnitId = null,
    bool Upgradeable = false, bool IsResearch = false, bool FactionWideLevel = false,
    bool IsTanker = false, double MovementSpeed = 0, int GameDefinitionId = 0, int DesignWord = 0,
    int RequiredWeaponsDefinitionId = 0, int RequiredWeaponsLevel = 0, EconomyIncome? PassiveIncome = null,
    int DeploymentTarget = 0, int DeploymentTicks = 0, bool IsExtractor = false, int DurationTicks = 0);

/// <summary>Game-independent recurring payment, first due when the building becomes operational.</summary>
public sealed record EconomyIncome(int Amount, int IntervalTicks);

/// <summary>Immutable upgrade price and rate at a particular research level.</summary>
public sealed record EconomyUpgrade(int Cost, int BaseRate, int OilConversionFactor);

/// <summary>Supplies shared pure rules without coupling the model to the game assembly.</summary>
public interface IEconomyRules
{
    /// <summary>Calculates one effective scheduler increment.</summary>
    int EffectiveRate(int baseRate, int sharedProducts, bool construction, int buildingSpeed);
    /// <summary>Converts an amount of oil while preserving the per-delivery remainder.</summary>
    (int Resources, int Remainder) ConvertOil(int amount, int factor, int remainder);
    /// <summary>Gets the completion tick of loading, including the initial delay.</summary>
    int LoadingCompletionTick(int startTick, int oilAmount);
    /// <summary>Gets the first global payment tick strictly after the supplied tick.</summary>
    int NextPaymentTick(int tick);
    /// <summary>Gets the last payment tick of an uninterrupted resource delivery.</summary>
    int UnloadingCompletionTick(int startTick, int resources);
    /// <summary>Gets the maximum resources credited by each payment.</summary>
    int ResourcesPerPayment
    {
        get;
    }
    /// <summary>Gets the ticks a tanker holds an extractor's entrance besides loading: final approach, backing in and leaving.</summary>
    int ExtractorDockTicks
    {
        get;
    }
    /// <summary>Gets the ticks a tanker holds a station's entrance besides unloading: final approach, backing in and leaving.</summary>
    int StationDockTicks
    {
        get;
    }
}

/// <summary>Frozen game definitions captured once at the start of a run.</summary>
public sealed class EconomyDefinitions
{
    public IReadOnlyDictionary<int, EconomyProduct> Products
    {
        get;
    }
    public IReadOnlyList<EconomyUpgrade> Upgrades
    {
        get;
    }
    public int TicksPerSecond
    {
        get;
    }
    public int StepsPerSecond
    {
        get;
    }
    public int ResourceScale
    {
        get;
    }
    public int TankCapacity
    {
        get;
    }
    public int MaximumQueueCount
    {
        get;
    }
    public string Identity
    {
        get;
    }
    public IEconomyRules Rules
    {
        get;
    }
    /// <summary>Faction-independent role names that resolve to definition identifiers.</summary>
    public IReadOnlyDictionary<string, int> Roles
    {
        get;
    }

    /// <summary>Detaches all caller-owned collections and validates scheduler dimensions.</summary>
    public EconomyDefinitions(IEnumerable<EconomyProduct> products, IEnumerable<EconomyUpgrade> upgrades,
        int ticksPerSecond, int stepsPerSecond, int resourceScale, int tankCapacity,
        int maximumQueueCount, string identity, IEconomyRules rules, IReadOnlyDictionary<string, int>? roles = null)
    {
        foreach (int value in new[] { ticksPerSecond, stepsPerSecond, resourceScale, tankCapacity, maximumQueueCount, rules.ResourcesPerPayment })
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        }

        ArgumentOutOfRangeException.ThrowIfNegative(rules.ExtractorDockTicks);
        ArgumentOutOfRangeException.ThrowIfNegative(rules.StationDockTicks);
        Products = new ReadOnlyDictionary<int, EconomyProduct>(products.ToDictionary(p => p.Id));
        Upgrades = Array.AsReadOnly(upgrades.ToArray());
        if (Products.Count == 0 || Upgrades.Count == 0 || Products.Values.Any(p => p.Cost <= 0 || p.BaseRate <= 0 ||
            p.PassiveIncome is { } income && (!p.IsBuilding || income.Amount <= 0 || income.IntervalTicks <= 0)))
        {
            throw new ArgumentException("A nonempty, positive definition catalog is required.");
        }

        Roles = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(roles ?? new Dictionary<string, int>()));
        if (Roles.Values.Any(id => !Products.ContainsKey(id)))
        {
            throw new ArgumentException("Every role must name a known product.");
        }

        TicksPerSecond = ticksPerSecond;
        StepsPerSecond = stepsPerSecond;
        ResourceScale = resourceScale;
        TankCapacity = tankCapacity;
        MaximumQueueCount = maximumQueueCount;
        Identity = identity;
        Rules = rules;
    }

    /// <summary>Finds the product named by a role or a definition identifier, or null when there is none.</summary>
    public EconomyProduct? Resolve(string name) =>
        (Roles.TryGetValue(name, out int id) || int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out id)) &&
        Products.TryGetValue(id, out var product) ? product : null;
}
