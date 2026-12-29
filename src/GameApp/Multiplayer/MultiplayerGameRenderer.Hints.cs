using GameApp.GameScreen;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>Shows local hints for the current selection without changing simulation state.</summary>
internal sealed partial class MultiplayerGameRenderer
{
    private float _previousZoom = 1;
    private long _zoomHintUntil;
    private string? _hint;
    private Guid? _researchId;
    private bool _canUnload;

    /// <summary>Gets the clickable area of the unload command in the last rendered frame.</summary>
    internal Rectangle UnloadButton { get; private set; }

    /// <summary>Chooses one useful action for the current command mode or selection.</summary>
    private void UpdateControlHint(MatchFrameView view)
    {
        UnloadButton = Rectangle.Empty;
        _hint = null;
        _researchId = null;
        _canUnload = false;
        if (!_settings.ShowControlHints || view.ShowDebugOverlay || view.Session.IsMatchPaused ||
            view.Session.State is not { } state || _sidebarRenderer.IsMessageInputOpen) return;

        if (view.Camera.UserZoom != _previousZoom)
        {
            _previousZoom = view.Camera.UserZoom;
            _zoomHintUntil = Environment.TickCount64 + 1500;
        }

        if (Environment.TickCount64 < _zoomHintUntil)
        {
            _hint = GameText.Format("Zoom {0}%   |   Middle click to reset", MathF.Round(_previousZoom * 100));
            return;
        }

        if (view.Session.IsObserver) return;
        if (view.PlacementPreview is not null || _sidebarRenderer.IsRecycleModeActive)
        {
            _hint = GameText.Get(_sidebarRenderer.IsRecycleModeActive
                ? "Select a building to recycle   |   Right click to cancel"
                : "Left click to place   |   Right click to cancel");
            return;
        }

        if (view.SelectedIds is null) return;
        bool units = false;
        bool factory = false;
        foreach (Guid id in view.SelectedIds)
        {
            if (!state.Map.TryGetEntity(id, out GameEntity? entity) ||
                entity?.OwnerId != view.Session.LocalPlayerId) continue;

            if (entity is Building { State: StructureState.Operational } building)
            {
                if (UpgradeEffectResolver.IsResearchBuilding(building.DefinitionId)) _researchId = id;
                factory |= building.ProducesMobileUnits;
            }

            if (view.SelectedIds.Count == 1 && entity is Vehicle vehicle &&
                BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(vehicle.DefinitionId, out var definition))
            {
                if (definition.RequiresOilPatch)
                {
                    _hint = GameText.Get("Click an oil patch to deploy the extractor");
                    return;
                }

                if (definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction))
                {
                    _hint = GameText.Get("Click the selected vehicle again to deploy headquarters on clear ground");
                    return;
                }
            }

            if (entity is MobileEntity unit)
            {
                units = true;
                if (TransportSystem.GetCapacity(unit) > 0 && TransportSystem.GetPassengers(state.Map, unit).Count > 0)
                {
                    _canUnload = true;
                }
            }
        }

        if (_researchId.HasValue)
        {
            _canUnload = false;
            _hint = GameText.Get("Click a highlighted building to upgrade   |   Click an active upgrade to pause");
        }
        else if (_canUnload)
        {
            _hint = GameText.Get("Unload [U]   |   Double click a selected transport");
        }
        else if (factory)
        {
            _hint = GameText.Get("Shift + left click to set rally point   |   Space to clear");
        }
        else if (units)
        {
            _hint = GameText.Get("Shift + left click to add waypoint   |   Space to stop");
        }
    }

    /// <summary>Uses the authoritative upgrade rules to mark only valid, visible targets.</summary>
    private void DrawUpgradeTargets(SpriteBatch batch, MatchFrameView view, MatchFrameGeometry geometry)
    {
        if (_researchId is not Guid research || view.Session.State is not { } state ||
            geometry.LocalProductionPlayer is not { } player) return;

        foreach (GameEntity entity in state.Map.Entities)
        {
            if (entity is not Building building || building.OwnerId != player.PlayerId ||
                geometry.VisibleEntityIds?.Contains(building.Id) == false) continue;

            Rectangle area = EntitySelectionHitTester.GetWorldBounds(building);
            if (!area.Intersects(geometry.VisibleWorldArea) ||
                !BuildingUpgradePolicy.Evaluate(state.Map, state.Production.Orders, player, research, building.Id).CanStart)
            {
                continue;
            }

            area.Offset(-geometry.VisibleWorldArea.X, -geometry.VisibleWorldArea.Y);
            IndustrialUiPrimitives.DrawBorder(batch, _pixel, area,
                Math.Max(1, (int)MathF.Ceiling(2 / view.Camera.UserZoom)), new Color(90, 225, 175));
        }
    }

    /// <summary>Places the contextual action near the bottom of the map, beneath sidebar overlays.</summary>
    private void DrawControlHint(SpriteBatch batch, SpriteFont font, MatchFrameView view)
    {
        if (_hint is null) return;

        UiMetrics metrics = view.Metrics;
        Rectangle map = GameSidebarRenderer.GetMapViewportBounds(metrics);
        int height = metrics.ScalePixels(34);
        int width = Math.Min(map.Width, (int)(font.MeasureString(_hint).X * 0.42f * metrics.Scale) + height);
        var bounds = new Rectangle(map.Center.X - width / 2, map.Bottom - height - metrics.ScalePixels(10), width, height);

        batch.Begin(samplerState: SamplerState.LinearClamp);
        if (_canUnload)
        {
            UnloadButton = bounds;
            ChoiceField.DrawPanel(batch, _pixel, bounds, bounds.Contains(view.PointerPosition));
        }
        else
        {
            batch.Draw(_pixel, bounds, new Color(5, 16, 22, 210));
        }

        ChoiceField.DrawText(batch, font, bounds, _hint, 0.42f * metrics.Scale, IndustrialPalette.TextPrimary);
        batch.End();
    }
}
