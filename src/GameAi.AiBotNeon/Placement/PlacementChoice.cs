using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Placement;

/// <summary>The bounded spatial decisions supported by NN6.</summary>
public enum PlacementKind { Opening, Building, Rally, Recovery }

/// <summary>A detached legal site, or an explicit wait, with permitted observation features.</summary>
public sealed record PlacementChoice(PlacementKind Kind, Point? Anchor, double[] Features, Guid? Source = null, Point? Extractor = null);
