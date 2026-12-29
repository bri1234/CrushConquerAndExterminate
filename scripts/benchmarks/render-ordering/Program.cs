/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;

namespace RenderOrderingBenchmark;

/// <summary>Measures entity ordering without a graphics device or changes to the renderer's API.</summary>
internal static class Program
{
    private static readonly Type Renderer = Assembly.Load("GameRenderLib")
        .GetType("GameCoreLib.Render.EntityRenderer", throwOnError: true)!;
    private static readonly Func<IEnumerable<GameEntity>, IReadOnlyList<GameEntity>> Order =
        Bind<Func<IEnumerable<GameEntity>, IReadOnlyList<GameEntity>>>(Renderer, "OrderEntities");
    private static readonly Func<GameEntity, bool> IsAirborne =
        Bind<Func<GameEntity, bool>>(Renderer, "IsDrawnAboveMap");
    private static readonly Func<IEnumerable<GameEntity>, IReadOnlySet<Guid>?, IReadOnlyList<GameEntity>> Prepare =
        Bind<Func<IEnumerable<GameEntity>, IReadOnlySet<Guid>?, IReadOnlyList<GameEntity>>>(Renderer, "PrepareEntities");
    private static readonly Action<GameEntity, Guid> RestoreId =
        Bind<Action<GameEntity, Guid>>(typeof(GameEntity), "RestorePersistentState");
    private static readonly Action<Vehicle, TankerState, Guid, FixedVector2> AssignTankerRoute =
        Bind<Action<Vehicle, TankerState, Guid, FixedVector2>>(typeof(Vehicle), "AssignTankerRoute");
    private static readonly Action<Aircraft, AircraftFlightState> EnterFlightState =
        Bind<Action<Aircraft, AircraftFlightState>>(typeof(Aircraft), "EnterFlightState");

    /// <summary>Reports median CPU time and thread allocations for deterministic synthetic scenes.</summary>
    private static void Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}");
        Console.WriteLine($"Architecture: {RuntimeInformation.ProcessArchitecture}; CPUs: {Environment.ProcessorCount}");
        if (args.Contains("--docking", StringComparer.Ordinal))
        {
            DockingLookupBenchmark.Run();
            return;
        }
        Console.WriteLine("Five rounds; 1,000 warm-up calls per variant; elapsed time excludes scene setup.");
        Console.WriteLine("Scene,Entities,Visible,Airborne,Variant,Median_us,Bytes_per_call");
        foreach (int count in new[] { 100, 1000, 5000 })
        {
            foreach (string scenario in new[] { "ground", "mixed", "docking" })
            {
                GameEntity[] entities = CreateScene(count, scenario == "docking", scenario != "ground");
                foreach (bool fog in new[] { false, true })
                {
                    HashSet<Guid>? visibleIds = fog
                        ? entities.Where((_, index) => index % 3 != 0).Select(entity => entity.Id).ToHashSet()
                        : null;
                    /// <summary>Repeats the renderer's visibility filtering for each pass.</summary>
                    IEnumerable<GameEntity> Visible()
                    {
                        IEnumerable<GameEntity> visible = entities
                            .Where(entity => entity is not MobileEntity { IsLoaded: true });
                        return visibleIds is null
                            ? visible
                            : visible.Where(entity => visibleIds.Contains(entity.Id));
                    }

                    // Both paths retain exactly the same visible entities and airborne order.
                    IReadOnlyList<GameEntity> ground = Order(Visible());
                    IReadOnlyList<GameEntity> air = Order(Visible().Where(IsAirborne));
                    IReadOnlyList<GameEntity> prepared = Prepare(entities, visibleIds);
                    if (!ground.SequenceEqual(prepared) || !air.SequenceEqual(prepared.Where(IsAirborne)))
                    {
                        throw new InvalidOperationException("Sharing the sort changed the airborne order.");
                    }

                    Action baseline = () =>
                    {
                        GC.KeepAlive(Order(Visible()));
                        foreach (GameEntity entity in Order(Visible().Where(IsAirborne)))
                        {
                            GC.KeepAlive(entity);
                        }
                    };
                    Action shared = () =>
                    {
                        IReadOnlyList<GameEntity> ordered = Prepare(entities, visibleIds);
                        GC.KeepAlive(ordered);
                        foreach (GameEntity entity in ordered.Where(IsAirborne))
                        {
                            GC.KeepAlive(entity);
                        }
                    };
                    for (int iteration = 0; iteration < 1000; iteration++)
                    {
                        baseline();
                        shared();
                    }

                    int iterations = Math.Max(200, 200_000 / count);
                    var baselineSamples = new (double Microseconds, long Bytes)[5];
                    var sharedSamples = new (double Microseconds, long Bytes)[5];
                    for (int round = 0; round < 5; round++)
                    {
                        // Alternate order to reduce bias from warm-up and changes in CPU frequency.
                        if (round % 2 == 0)
                        {
                            baselineSamples[round] = Measure(baseline, iterations);
                            sharedSamples[round] = Measure(shared, iterations);
                        }
                        else
                        {
                            sharedSamples[round] = Measure(shared, iterations);
                            baselineSamples[round] = Measure(baseline, iterations);
                        }
                    }

                    string scene = $"{scenario}-{(fog ? "fog" : "all")}";
                    Print(scene, count, ground.Count, air.Count, "previous-two-passes", baselineSamples);
                    Print(scene, count, ground.Count, air.Count, "shared-production", sharedSamples);
                }
            }
        }
    }

    /// <summary>Binds internal methods once; no reflective invocation is included in measured loops.</summary>
    internal static T Bind<T>(Type type, string name) where T : Delegate =>
        (type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)
            ?? throw new MissingMethodException(type.FullName, name)).CreateDelegate<T>();

    /// <summary>Measures one batch with scene construction and forced collection outside its timer.</summary>
    internal static (double Microseconds, long Bytes) Measure(Action action, int iterations)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            action();
        }

        double microseconds = Stopwatch.GetElapsedTime(started).TotalMicroseconds / iterations;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return (microseconds, allocated / iterations);
    }

    /// <summary>Writes independent medians of time and allocations in CSV format.</summary>
    private static void Print(string scene, int count, int visible, int airborne, string variant,
        (double Microseconds, long Bytes)[] samples)
    {
        double time = samples.Select(sample => sample.Microseconds).Order().ElementAt(2);
        long bytes = samples.Select(sample => sample.Bytes).Order().ElementAt(2);
        Console.WriteLine($"{scene},{count},{visible},{airborne},{variant},{time:F2},{bytes}");
    }

    /// <summary>Creates structures, optional aircraft and tankers, and ground units with depth ties.</summary>
    internal static GameEntity[] CreateScene(int count, bool docking, bool airborne)
    {
        var entities = new GameEntity[count];
        var random = new Random(42);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(87);
        Building? target = null;
        for (int index = 0; index < count; index++)
        {
            var position = FixedVector2.FromPixels(random.Next(100) * 32, random.Next(100) * 32);
            GameEntity entity;
            if (index % 10 == 0)
            {
                target = new Building(position, buildingDefinition.MaximumHitPoints, 1,
                    buildingDefinition.Id, buildingDefinition.SpriteId);
                entity = target;
            }
            else if (airborne && index % 10 <= 2)
            {
                var aircraft = new Aircraft(position, 100, 1, 124, 241);
                EnterFlightState(aircraft, AircraftFlightState.Flying);
                entity = aircraft;
            }
            else if (docking && index % 10 == 3)
            {
                var tanker = new Vehicle(position, 100, 1, 48, 237);
                AssignTankerRoute(tanker, TankerState.BackingIntoOilExtractor, target!.Id, position);
                entity = tanker;
            }
            else
            {
                entity = new Infantry(position, 100, 1, 6, 212);
            }

            RestoreId(entity, new Guid(index + 1, 0, 0, new byte[8]));
            entities[index] = entity;
        }

        random.Shuffle(entities);
        return entities;
    }
}
