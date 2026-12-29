using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Registered deterministic tactical or ordinary-opening exercise.</summary>
internal sealed record CombatEpisode(string Kind, GameSpriteFaction Faction, int Seed, int MaximumTicks, int MapFamily);
