#!/usr/bin/env dotnet run
#:project ../GameAi.EconomyModel.Game/GameAi.EconomyModel.Game.csproj
#:package MonoGame.Framework.DesktopGL
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property Nullable=enable

// Usage (from the repository root):
// 1. Edit the quota constants below. Set a quota to 0 to exclude that step.
// 2. Run: dotnet run --file src/GameAi.BuildOrder/BuildOrderCountApp.cs -c Release -- STEPS [FACTION]
//    Replace STEPS with the maximum number of consecutive build-order steps.
//    FACTION is optional: Remnants (default), Ashborn, or Mechanoids.
// 3. Read Plans (valid orders), States (cached states), and Time (counting time).
// The start is one headquarters of the selected faction and no units. The
// technology limit and number of available oil sources are configured below.

using GameAi.EconomyModel.Game;
using System.Diagnostics;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameCoreLib.SpriteFiles;

// Each positive constant below is a quota for one distinct step token. Zero removes
// that token from the search. Copies of the same token are indistinguishable, while
// different token orders count as different plans. A step is permitted only when
// its producer and required levels exist in the initial state or earlier steps.
// The search stops at STEPS or when every quota has been consumed. It does not
// simulate resources, construction time, or unit losses.

// The counter reads prerequisites from the game catalog but uses these two
// fixed match settings when checking upgrades and oil-extractor placement.
const int TechnologyLimit = 5;
const int OilSources = 2;

// Building quotas count new buildings in addition to the starting headquarters.
const int Headquarters = 0;
const int PowerStations = 2;
const int VehicleFactories = 1;
const int InfantryFactories = 0;
const int ResearchBuildings = 1;
const int WeaponsBuildings = 1;
const int RepairBuildings = 0;
const int OilExtractors = 2;

// These are the two passive-income buildings of the selected faction. For
// Mechanoids they are the wind turbine (high yield) and windmill (low yield).
const int HighYieldBuildings = 0;
const int LowYieldBuildings = 0;

// Each tower has its own quota because each requires a different weapons level.
const int TowerLevel1Buildings = 0;
const int TowerLevel2Buildings = 0;
const int TowerLevel3Buildings = 0;
const int TowerLevel4Buildings = 0;

// An upgrade quota counts upgrades of the highest-level copy of that building
// type, not upgrades per copy. All seven upgradeable building types per faction
// have a quota here. The catalog enforces the scenario's technology limit.
const int HeadquartersUpgrades = 5;
const int PowerStationUpgrades = 5;
const int InfantryFactoryUpgrades = 1;
const int VehicleFactoryUpgrades = 5;
const int WeaponsBuildingUpgrades = 5;
const int RepairBuildingUpgrades = 0;
const int ResearchBuildingUpgrades = 0;

// Unit quotas count explicit production orders. Extractor vehicles can later
// be consumed by OilExtractor steps, which also need an unused oil source.
const int ExtractorVehicles = 2;

// A tanker step means an explicitly produced tanker. The free tanker granted by a
// power station is not another step; explicit production still needs a factory.
const int Tankers = 2;

GameSpriteFaction faction = GameSpriteFaction.Remnants;
if (args.Length is < 1 or > 2 || !int.TryParse(args[0], out int steps) || steps < 0 ||
    args.Length == 2 && (!Enum.TryParse(args[1], true, out faction) ||
        faction is not (GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids)))
{
    Console.Error.WriteLine("Usage: dotnet run --file src/GameAi.BuildOrder/BuildOrderCountApp.cs -- STEPS [Remnants|Ashborn|Mechanoids]");
    return 1;
}

// Capture the same product prerequisites and per-building limits used by the game.
// Only the quotas above are hand-written; game rules are read from the catalog.
var definitions = GameEconomyDefinitions.Capture(faction);
var catalog = BuildOrderEconomyPolicy.Catalog(definitions, TechnologyLimit);
var initial = new BuildOrderInitialState(
    [new BuildOrderBuilding(1, definitions.Roles[BuildOrderRoles.Headquarters], 0)],
    new Dictionary<int, int>());

// Every editable quota is mapped to exactly one token. Entries with quota zero
// are removed by the counter before it creates its compact state representation.
var quotas = new (string Token, int Count)[]
{
    (BuildOrderRoles.Headquarters, Headquarters),
    (BuildOrderRoles.PowerStation, PowerStations),
    (BuildOrderRoles.VehicleFactory, VehicleFactories),
    (BuildOrderRoles.InfantryFactory, InfantryFactories),
    (BuildOrderRoles.ResearchBuilding, ResearchBuildings),
    (BuildOrderRoles.WeaponsBuilding, WeaponsBuildings),
    (BuildOrderRoles.RepairBuilding, RepairBuildings),
    (BuildOrderRoles.OilExtractor, OilExtractors),
    (BuildOrderRoles.HighYieldBuilding, HighYieldBuildings),
    (BuildOrderRoles.LowYieldBuilding, LowYieldBuildings),
    (BuildOrderRoles.TowerLevel1, TowerLevel1Buildings),
    (BuildOrderRoles.TowerLevel2, TowerLevel2Buildings),
    (BuildOrderRoles.TowerLevel3, TowerLevel3Buildings),
    (BuildOrderRoles.TowerLevel4, TowerLevel4Buildings),

    ($"Upgrade:{BuildOrderRoles.Headquarters}", HeadquartersUpgrades),
    ($"Upgrade:{BuildOrderRoles.PowerStation}", PowerStationUpgrades),
    ($"Upgrade:{BuildOrderRoles.InfantryFactory}", InfantryFactoryUpgrades),
    ($"Upgrade:{BuildOrderRoles.VehicleFactory}", VehicleFactoryUpgrades),
    ($"Upgrade:{BuildOrderRoles.WeaponsBuilding}", WeaponsBuildingUpgrades),
    ($"Upgrade:{BuildOrderRoles.RepairBuilding}", RepairBuildingUpgrades),
    ($"Upgrade:{BuildOrderRoles.ResearchBuilding}", ResearchBuildingUpgrades),

    (BuildOrderRoles.ExtractorVehicle, ExtractorVehicles),
    (BuildOrderRoles.Tanker, Tankers),
};

// Time the counting phase separately from catalog loading and .NET compilation.
var watch = Stopwatch.StartNew();
var counter = new BuildOrderCountApp(catalog, initial, OilSources, quotas, steps);
long plans = counter.Count();
watch.Stop();

Console.WriteLine($"Plans: {plans}");
Console.WriteLine($"States: {counter.StateCount}");
Console.WriteLine($"Time: {watch.Elapsed}");
return 0;

/// <summary>
/// Counts legal build-order prefixes by taking one copy from a configured quota at
/// each recursion level. Paths with the same remaining quotas have the same possible
/// continuations, so their continuation count is calculated only once.
/// </summary>
/// <remarks>
/// The counter records products by definition ID and treats each token type as one
/// choice, regardless of how many identical copies remain. It therefore never
/// multiplies a branch by the number of available copies. Arithmetic is checked so
/// an exceeded <see cref="long"/> range fails instead of producing a false count.
/// </remarks>
internal sealed class BuildOrderCountApp
{
    // Per-token data are parallel arrays. A slot is the index of one configured
    // token, and the corresponding remaining amount changes during recursion.
    private readonly BuildOrderProduct[] _products;
    private readonly BuildStepKind[] _kinds;
    private readonly int[] _limits;
    private readonly int[] _remaining;
    private readonly ulong[] _stride;

    // These arrays are indexed by product definition ID. A slot lookup is -1 when
    // the product or its upgrade does not occur in the configured token set.
    private readonly int[] _initialCount;
    private readonly int[] _initialLevel;
    private readonly int[] _productSlot;
    private readonly int[] _upgradeSlot;
    private readonly int[] _deploymentVehicle;

    // The key is the mixed-radix encoding of all remaining quotas. It is unique
    // for every reachable state as long as the checked radix product fits in ulong.
    private readonly Dictionary<ulong, long> _cache = [];
    private readonly int _sourceCount;
    private readonly int _researchId;
    private readonly int _technologyLimit;
    private readonly int _steps;
    private readonly int _total;
    private readonly ulong _initialKey;

    /// <summary>
    /// Resolves the token quotas and prepares constant-time lookups for product
    /// counts, upgrade levels, and deployment vehicles.
    /// </summary>
    /// <param name="catalog">Game products, prerequisites, and technology limits.</param>
    /// <param name="initial">Buildings, levels, and units already present at the start.</param>
    /// <param name="sourceCount">Oil sources that can receive an extractor.</param>
    /// <param name="quotas">Maximum number of each token in the virtual plan.</param>
    /// <param name="steps">Maximum number of tokens in a counted plan.</param>
    public BuildOrderCountApp(BuildOrderCatalog catalog, BuildOrderInitialState initial, int sourceCount,
        IReadOnlyList<(string Token, int Count)> quotas, int steps)
    {
        _sourceCount = sourceCount;
        _researchId = catalog.ResearchBuilding()?.Id ?? -1;
        _technologyLimit = catalog.TechnologyLimit;
        _steps = steps;

        var chosen = quotas.Where(quota => quota.Count > 0).ToArray();
        if (quotas.Any(quota => quota.Count < 0)) throw new ArgumentException("Step counts must not be negative.");

        _products = new BuildOrderProduct[chosen.Length];
        _kinds = new BuildStepKind[chosen.Length];
        _limits = new int[chosen.Length];
        _remaining = new int[chosen.Length];
        _stride = new ulong[chosen.Length];
        _deploymentVehicle = new int[chosen.Length];

        int size = catalog.Products.Keys.Max() + 1;
        _initialCount = new int[size];
        _initialLevel = new int[size];
        _productSlot = new int[size];
        _upgradeSlot = new int[size];

        Array.Fill(_productSlot, -1);
        Array.Fill(_upgradeSlot, -1);

        foreach (var building in initial.Buildings)
        {
            _initialCount[building.DefinitionId]++;
            _initialLevel[building.DefinitionId] = Math.Max(_initialLevel[building.DefinitionId], building.Level);
        }

        foreach (var (id, count) in initial.Units) _initialCount[id] += count;

        // For quotas [2, 1, 2], a state [a, b, c] has key a + 3*b + 6*c.
        // Decrementing token i then only requires subtracting its fixed stride.
        ulong radix = 1;
        for (int i = 0; i < chosen.Length; i++)
        {
            var (token, limit) = chosen[i];
            BuildStep step = BuildOrderFormat.ParseToken(token, catalog);
            if (!step.IsStep) throw new ArgumentException($"Not a build step: {token}.");

            _products[i] = catalog.Products[step.Value];
            _kinds[i] = step.Kind;
            _deploymentVehicle[i] = _products[i].IsExtractor ? catalog.DeploymentVehicle(step.Value)?.Id ?? -1 : -1;
            _remaining[i] = _limits[i] = limit;
            _stride[i] = radix;
            _initialKey = checked(_initialKey + (ulong)limit * radix);
            radix = checked(radix * ((ulong)limit + 1));

            int[] slots = step.Kind == BuildStepKind.Upgrade ? _upgradeSlot : _productSlot;
            if (slots[step.Value] >= 0) throw new ArgumentException($"Duplicate step token: {token}.");

            slots[step.Value] = i;
            _total = checked(_total + limit);
        }
    }

    /// <summary>
    /// Number of nonterminal quota states evaluated. This is useful for checking
    /// how much work memoization saved compared with enumerating every plan.
    /// </summary>
    public int StateCount => _cache.Count;

    /// <summary>
    /// Returns the number of legal plans with the requested number of steps, or
    /// with all configured quotas consumed when fewer steps are available.
    /// </summary>
    public long Count() => CountFrom(_initialKey, 0);

    /// <summary>
    /// Counts all continuations from a quota state. The depth is implied by the
    /// quota vector because every transition consumes exactly one token; the
    /// compact state key is therefore sufficient for cache lookup.
    /// </summary>
    private long CountFrom(ulong key, int depth)
    {
        if (depth == _steps || depth == _total) return 1;
        if (_cache.TryGetValue(key, out long cached)) return cached;

        long result = 0;
        for (int i = 0; i < _remaining.Length; i++)
        {
            if (_remaining[i] == 0 || !Allowed(i)) continue;
            // The arrays are changed in place and restored after the branch.
            // One transition represents a token type, not a particular copy.
            _remaining[i]--;
            result = checked(result + CountFrom(key - _stride[i], depth + 1));
            _remaining[i]++;
        }

        // A zero result means that every remaining token is currently blocked.
        _cache.Add(key, result);
        return result;
    }

    /// <summary>
    /// Checks whether one copy can be added now. Regular products need an
    /// existing producer at the required level and any weapons prerequisite.
    /// Upgrades need their target and a research building. Extractors consume an
    /// already built deployment vehicle and an unused oil source.
    /// </summary>
    private bool Allowed(int slot)
    {
        BuildOrderProduct product = _products[slot];
        if (_kinds[slot] == BuildStepKind.Upgrade)
            return product.Upgradeable && CountOf(product.Id) > 0 &&
                _researchId >= 0 && CountOf(_researchId) > 0 &&
                LevelOf(product.Id) < _technologyLimit;

        if (CountOf(product.Id) >= product.MaximumCount) return false;

        if (product.IsExtractor)
        {
            int vehicle = _deploymentVehicle[slot];

            // Each earlier extractor used one vehicle. Subtract only extractors
            // built during this plan; initial extractors used their own vehicles.
            return vehicle >= 0 && CountOf(product.Id) < _sourceCount &&
                CountOf(vehicle) - (CountOf(product.Id) - _initialCount[product.Id]) > 0;
        }

        if (product.ProducerId == 0 || CountOf(product.ProducerId) == 0 ||
            LevelOf(product.ProducerId) < product.RequiredLevel) return false;

        return product.RequiredWeaponsDefinitionId == 0 ||
            CountOf(product.RequiredWeaponsDefinitionId) > 0 &&
            LevelOf(product.RequiredWeaponsDefinitionId) >= product.RequiredWeaponsLevel;
    }

    /// <summary>
    /// Returns initial copies plus the copies represented by consumed quotas.
    /// Automatically granted units are deliberately excluded: only explicit
    /// production steps advance a unit's count in this search.
    /// </summary>
    private int CountOf(int id)
    {
        int slot = _productSlot[id];
        return _initialCount[id] + (slot < 0 ? 0 : _limits[slot] - _remaining[slot]);
    }

    /// <summary>
    /// Returns the highest initial level plus the number of upgrade tokens used
    /// for this building type. The interpreter upgrades the highest-level copy.
    /// </summary>
    private int LevelOf(int id)
    {
        int slot = _upgradeSlot[id];
        return _initialLevel[id] + (slot < 0 ? 0 : _limits[slot] - _remaining[slot]);
    }
}
