/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Inspects one real arena building without issuing gameplay commands or restricting its owner.</summary>
internal sealed class TestArenaSelectionController
{
    private GameMap? _map;
    private IReadOnlyDictionary<int, PlayerProductionState> _players = new Dictionary<int, PlayerProductionState>();

    /// <summary>Gets the inspected building identity, or null when nothing is selected.</summary>
    internal Guid? SelectedEntityId
    {
        get; private set;
    }

    /// <summary>Attaches the displayed map and live player technology, clearing any previous selection.</summary>
    internal void Attach(GameMap map, IReadOnlyDictionary<int, PlayerProductionState> players)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        _map = map;
        _players = players;
        SelectedEntityId = null;
    }

    /// <summary>Selects the topmost living building under a map click, accounting for camera pan and zoom.</summary>
    internal void SelectAt(Point screenPosition, Rectangle viewport, Rectangle visibleWorldArea, float zoom)
    {
        if (_map is null || !viewport.Contains(screenPosition))
        {
            return;
        }

        if (!float.IsFinite(zoom) || zoom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        var worldPosition = new Point(
            visibleWorldArea.X + (int)((screenPosition.X - viewport.X) / zoom),
            visibleWorldArea.Y + (int)((screenPosition.Y - viewport.Y) / zoom));
        SelectedEntityId = EntitySelectionHitTester.FindTopmost(
            _map.Entities.Where(IsInspectable).ToArray(), worldPosition)?.Id;
    }

    /// <summary>Reads current health and technology even when the arena is paused, discarding vanished buildings.</summary>
    internal EntitySelectionStatus? GetStatus()
    {
        if (SelectedEntityId is not Guid id || _map is null)
        {
            return null;
        }

        GameEntity? selected = _map.Entities.FirstOrDefault(entity => entity.Id == id && IsInspectable(entity));
        if (selected is null)
        {
            SelectedEntityId = null;
            return null;
        }
        return EntitySelectionStatusResolver.Resolve(selected, _players, map: _map);
    }

    /// <summary>Includes construction sites and neutral bunkers while excluding dead structures and mobile units.</summary>
    private static bool IsInspectable(GameEntity entity) =>
        entity is StructureEntity { IsDestroyed: false } or TechBunker;

    /// <summary>Releases the displayed world and selection when leaving the arena.</summary>
    internal void Reset()
    {
        _map = null;
        _players = new Dictionary<int, PlayerProductionState>();
        SelectedEntityId = null;
    }
}
