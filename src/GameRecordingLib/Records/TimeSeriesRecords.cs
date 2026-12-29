/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameRecordingLib.Records;

/// <summary>One line of <c>timeseries.jsonl</c>: the situation of every player at one tick.</summary>
/// <param name="Tick">The sampled tick.</param>
/// <param name="StateHash">The state hash at this tick, for determinism checks.</param>
/// <param name="Players">The economy, army, and orders of every player.</param>
/// <param name="Ai">The published internal state of every computer player that describes it.</param>
public sealed record TimeSeriesSample(int Tick, ulong StateHash, IReadOnlyList<PlayerSample> Players,
    IReadOnlyList<AiStateSample> Ai);

/// <summary>The situation of one player at one tick.</summary>
/// <param name="EarnedResources">The income since the start of the match.</param>
/// <param name="Extractors">The own oil extractors.</param>
/// <param name="PowerStations">The own structures that accept oil deliveries.</param>
/// <param name="BlockedUnits">The own units whose movement is currently blocked.</param>
public sealed record PlayerSample(
    int PlayerId,
    GameSpriteFaction Faction,
    bool IsEliminated,
    int Resources,
    long EarnedResources,
    int Kills,
    int Losses,
    IReadOnlyList<UnitCountSample> Units,
    IReadOnlyList<StructureCountSample> Structures,
    IReadOnlyList<OrderSample> Orders,
    IReadOnlyList<TankerSample> Tankers,
    IReadOnlyList<OilBuildingSample> Extractors,
    IReadOnlyList<OilBuildingSample> PowerStations,
    IReadOnlyList<ProducerSample> Producers,
    IReadOnlyList<BlockedUnitSample> BlockedUnits);

/// <summary>One oil extractor or power station.</summary>
/// <param name="OilContent">The oil left in an extractor; zero for a power station.</param>
/// <param name="OilUnlimited">Whether the extractor never runs dry.</param>
public sealed record OilBuildingSample(Guid Id, int DefinitionId, Point Tile, StructureState State, int OilContent,
    bool OilUnlimited);

/// <summary>One unit whose movement is currently blocked.</summary>
/// <param name="BlockedTicks">How long the unit has been blocked.</param>
public sealed record BlockedUnitSample(Guid Id, int DefinitionId, Point Tile, int BlockedTicks);

/// <summary>The number of living own units of one type.</summary>
public sealed record UnitCountSample(int DefinitionId, string? Name, int Count);

/// <summary>The number of own structures of one type in one lifecycle state.</summary>
public sealed record StructureCountSample(int DefinitionId, string? Name, StructureState State, int Count);

/// <summary>One running production, construction, or upgrade order.</summary>
public sealed record OrderSample(Guid Id, Guid ProducerId, ProductionOrderKind Kind, int DefinitionId,
    string? Name, int Remaining, int Completed, int RemainingCost, int TotalCost, bool Paused);

/// <summary>The delivery state of one tanker.</summary>
public sealed record TankerSample(Guid Id, TankerState State, int Content, Guid? ExtractorId, Guid? StationId,
    Guid? TargetId, TankerControlMode Mode, Point Tile);

/// <summary>An operational structure that can produce, and whether an active order keeps it busy.</summary>
public sealed record ProducerSample(Guid Id, int DefinitionId, string? Name, bool Busy);

/// <summary>The published internal state of one computer player.</summary>
public sealed record AiStateSample(int PlayerId, IReadOnlyList<AiStateEntry> Entries);
