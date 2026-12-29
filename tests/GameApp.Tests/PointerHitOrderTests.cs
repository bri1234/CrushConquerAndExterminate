/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.GameScreen;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies consistent overlap priorities for selection and action targets.</summary>
public sealed class PointerHitOrderTests
{
    /// <summary>Uses vertical position before identifier, regardless of enumeration order.</summary>
    [Theory]
    [InlineData(100, 104, 2, 1, 1)]
    [InlineData(104, 100, 1, 2, 0)]
    [InlineData(100, 100, 2, 1, 0)]
    [InlineData(100, 100, 1, 2, 1)]
    public void OverlappingUnitsUsePositionThenIdentifier(
        int firstY, int secondY, int firstId, int secondId, int expectedIndex)
    {
        Vehicle first = CreateVehicle(firstY, firstId);
        Vehicle second = CreateVehicle(secondY, secondId);
        GameEntity expected = expectedIndex == 0 ? first : second;
        Point pointer = new(100, 100);

        Assert.Same(expected, EntitySelectionHitTester.FindTopmost([first, second], pointer));
        Assert.Same(expected, EntitySelectionHitTester.FindTopmost([second, first], pointer));
        Assert.Same(expected, EntityActionTargetHitTester.FindTopmost([first, second], pointer));
        Assert.Same(expected, EntityActionTargetHitTester.FindTopmost([second, first], pointer));
    }

    /// <summary>Keeps the last matching entity when all drawing keys are equal.</summary>
    [Fact]
    public void EqualDrawingKeysKeepTheLastHit()
    {
        Vehicle first = CreateVehicle(100, 1);
        Vehicle second = CreateVehicle(100, 1);
        Point pointer = new(100, 100);

        Assert.Same(second, EntitySelectionHitTester.FindTopmost([first, second], pointer));
        Assert.Same(first, EntitySelectionHitTester.FindTopmost([second, first], pointer));
        Assert.Same(second, EntityActionTargetHitTester.FindTopmost([first, second], pointer));
        Assert.Same(first, EntityActionTargetHitTester.FindTopmost([second, first], pointer));
    }

    /// <summary>Ignores a higher drawing layer when it does not cover the pointer.</summary>
    [Fact]
    public void AircraftOutsidePointerDoesNotHideGroundHit()
    {
        Vehicle vehicle = CreateVehicle(100, 1);
        var aircraft = new Aircraft(FixedVector2.FromPixels(400, 400), 100, 1, 0, 42);
        Point pointer = new(100, 100);

        Assert.Same(vehicle, EntitySelectionHitTester.FindTopmost([vehicle, aircraft], pointer));
        Assert.Same(vehicle, EntityActionTargetHitTester.FindTopmost([vehicle, aircraft], pointer));
    }

    /// <summary>Creates a ground unit with a fixed identifier and a centered hit area.</summary>
    private static Vehicle CreateVehicle(int y, int id)
    {
        var vehicle = new Vehicle(FixedVector2.FromPixels(100, y), 100, 1, 0, 21);
        vehicle.RestorePersistentState(new Guid(id, 0, 0, new byte[8]));
        return vehicle;
    }
}
