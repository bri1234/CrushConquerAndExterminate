using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.Game;

/// <summary>Reproducible full-game economic exercise, independent of installation assets and model simulation.</summary>
public sealed record EconomyHeadlessEpisode(string Name, GameSpriteFaction Faction, int Seed, int Resources,
    int UnitTarget, int MaximumTicks = 12000, int DecisionIntervalTicks = 40, int SourceDistance = 8,
    bool Obstacles = false, bool ReverseStart = false, HeadlessStartingForce StartingForce = HeadlessStartingForce.DeployedBase)
{
    /// <summary>Gets optional scripted strategy phases; absent phases preserve a single opening request.</summary>
    public IReadOnlyList<EconomyHeadlessDemandPhase> DemandPhases { get; init; } = [];

    /// <summary>Gets scheduled losses used to exercise recovery through ordinary game mechanics.</summary>
    public IReadOnlyList<EconomyHeadlessDisruption> Disruptions { get; init; } = [];

    /// <summary>Gets a finite stock for the first source on each side; other sources retain the lobby setting.</summary>
    public int? InitialPrimaryOil { get; init; }

    /// <summary>Resolves first-source identities without revealing later interventions to the actor.</summary>
    public IReadOnlyDictionary<Guid, int> InitialOilContents() => InitialPrimaryOil is int stock
        ? Enumerable.Range(0, 2).ToDictionary(side => new Guid(Seed, (short)side, 0, 0, 0, 0, 0, 0, 0, 0, 1), _ => stock)
        : new Dictionary<Guid, int>();

    /// <summary>Gets the configured map family, kept disjoint between training, validation and final tests.</summary>
    public int MapFamily { get; init; }

    /// <summary>Gets the lobby's authoritative oil-stock setting.</summary>
    public MultiplayerOilDeposits OilDeposits { get; init; } = MultiplayerOilDeposits.Normal;

    /// <summary>Gets the visibility rules used by both demonstrations and neural rollouts.</summary>
    public MultiplayerFogOfWarMode FogOfWar { get; init; } = MultiplayerFogOfWarMode.Off;

    /// <summary>Gets a descriptive curriculum category for reporting, never encoded for the network.</summary>
    public string Category { get; init; } = "opening";

    /// <summary>Publishes only the current complete demand, without future goals or the episode horizon.</summary>
    public EconomyHeadlessDemandPhase PhaseAt(int tick) => DemandPhases.Count == 0
        ? new(0, [new("InfantryType1", UnitTarget)])
        : DemandPhases.Last(phase => phase.Tick <= tick);

    /// <summary>Creates a detached clear-space map with variable routes and optional construction/movement obstacles.</summary>
    public GameLevel CreateLevel()
    {
        var map = new GameMap(80, 56);
        var level = new GameLevel(map);
        level.AddStartPosition(new StartPosition { PosX = 16 * 32, PosY = 16 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 64 * 32, PosY = 16 * 32 });
        for (int side = 0; side < 2; side++)
        {
            int home = side == 0 ? 16 : 64;
            int direction = side == 0 ? 1 : -1;
            for (int source = 0; source < 2; source++)
            {
                int x = home + direction * SourceDistance;
                int y = source == 0 ? 16 : 32;
                map.AddEntity(new OilPatch(FixedVector2.FromPixels(x * 32, y * 32), 0, 16,
                    new Guid(Seed, (short)side, (short)source, 0, 0, 0, 0, 0, 0, 0, 1)));
            }
            if (Obstacles)
            {
                for (int y = 23; y <= 25; y++)
                {
                    for (int x = home - 2; x <= home + 2; x++)
                    {
                        map.Tiles[x, y].Terrain = TerrainAttribute.Impassable;
                    }
                }
            }
            // Each partition has different lane geometry, in addition to independent seeds and schedules.
            if (MapFamily > 0)
            {
                for (int y = 21; y <= 29; y++)
                {
                    if (y != 23 + MapFamily)
                    {
                        map.Tiles[home + direction * (4 + MapFamily), y].Terrain = TerrainAttribute.Impassable;
                    }
                }
            }
        }
        return level;
    }

    /// <summary>Rejects invalid cases before registering bot configurations or executing any ticks.</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Resources < 0 || UnitTarget < 1 || MaximumTicks < 1 ||
            DecisionIntervalTicks < 1 || SourceDistance is < 6 or > 12 ||
            Faction is not (GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids) ||
            !Enum.IsDefined(StartingForce) || !Enum.IsDefined(OilDeposits) || !Enum.IsDefined(FogOfWar) ||
            MapFamily is < 0 or > 2 || InitialPrimaryOil is < 0 or > OilPatch.MaximumOilContent ||
            string.IsNullOrWhiteSpace(Category) || DemandPhases is null || Disruptions is null)
        {
            throw new ArgumentException("Invalid headless economy episode.");
        }
        int previous = -1;
        foreach (var phase in DemandPhases)
        {
            if (phase is null)
            {
                throw new ArgumentException("Demand phases must not contain null entries.");
            }
            phase.Validate(MaximumTicks);
            if (phase.Tick <= previous || previous == -1 && phase.Tick != 0)
            {
                throw new ArgumentException("Demand phases must start at zero and have strictly increasing activation ticks.");
            }
            previous = phase.Tick;
        }
        if (Disruptions.Any(loss => loss is null || loss.Tick < 1 || loss.Tick >= MaximumTicks ||
            string.IsNullOrWhiteSpace(loss.Role) || loss.Count < 1))
        {
            throw new ArgumentException("Invalid headless disruption.");
        }
    }
}
