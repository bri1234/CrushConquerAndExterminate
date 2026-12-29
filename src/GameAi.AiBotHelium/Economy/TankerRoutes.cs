/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;

namespace GameAi.AiBotHelium.Economy;

/// <summary>Keeps tanker assignments and applies both shuttle endpoints through simulation commands.</summary>
internal sealed class TankerRoutes
{
    private readonly Dictionary<Guid, Guid> _extractorIds = [];

    /// <summary>Updates membership without forgetting a temporarily empty shuttle endpoint.</summary>
    /// <param name="tankers">The current own tankers.</param>
    /// <param name="records">The standing extractor records.</param>
    public void Update(IReadOnlyList<AiMobileObservation> tankers, IReadOnlyList<ExtractorRecord> records)
    {
        HashSet<Guid> tankerIds = tankers.Select(tanker => tanker.Id).ToHashSet();
        HashSet<Guid> extractorIds = records.Where(record => !record.IsDormant)
            .Select(record => record.ExtractorId).ToHashSet();
        foreach (Guid tankerId in _extractorIds.Where(pair => !tankerIds.Contains(pair.Key) ||
            !extractorIds.Contains(pair.Value)).Select(pair => pair.Key).ToArray())
        {
            _extractorIds.Remove(tankerId);
        }

        foreach (AiMobileObservation tanker in tankers)
        {
            if (!_extractorIds.ContainsKey(tanker.Id) && tanker.TankerOilExtractorId is Guid extractorId &&
                extractorIds.Contains(extractorId))
            {
                _extractorIds.Add(tanker.Id, extractorId);
            }
        }
    }

    /// <summary>Gets the extractor whose inventory contains a tanker.</summary>
    /// <param name="tanker">The observed tanker.</param>
    /// <returns>The assigned extractor, or null for a free tanker.</returns>
    public Guid? GetExtractorId(AiMobileObservation tanker) =>
        _extractorIds.TryGetValue(tanker.Id, out Guid extractorId) ? extractorId : null;

    /// <summary>Repairs a shuttle or assigns a spare tanker, completing partial commands in later decisions.</summary>
    /// <param name="commands">The validated command issuer.</param>
    /// <param name="tanker">The observed tanker.</param>
    /// <param name="record">The extractor and its paired power station.</param>
    /// <param name="hasOil">Whether the extractor currently has oil to collect.</param>
    public void Assign(AiCommandIssuer commands, AiMobileObservation tanker, ExtractorRecord record, bool hasOil)
    {
        if (record.PowerStationId is not Guid stationId || tanker.TankerState is
            TankerState.BackingIntoOilExtractor or TankerState.Loading or TankerState.LeavingOilExtractor or
            TankerState.BackingIntoPowerStation or TankerState.Unloading or TankerState.LeavingPowerStation)
        {
            return;
        }

        bool needsExtractor = tanker.TankerOilExtractorId != record.ExtractorId &&
            (hasOil || tanker.TankerOilExtractorId is not null);
        bool needsStation = tanker.TankerPowerStationId != stationId;
        bool needsExplicitRoute = tanker.TankerControlMode != TankerControlMode.ExplicitRoute;
        if (!needsExtractor && !needsStation && !needsExplicitRoute)
        {
            return;
        }

        // Endpoint commands also replace the current activity, so wait until docking and oil
        // transfer have finished. The last command delivers carried oil or sends an empty tanker to collect.
        bool deliver = tanker.TankContent > 0 || !hasOil;
        Guid first = deliver ? record.ExtractorId : stationId;
        Guid last = deliver ? stationId : record.ExtractorId;
        bool needsFirst = deliver ? needsExtractor : needsStation;
        if (needsFirst && !TryAssign(commands, tanker.Id, first, record.ExtractorId))
        {
            return;
        }

        if (commands.RemainingBudget > 0)
        {
            TryAssign(commands, tanker.Id, last, record.ExtractorId);
        }
    }

    /// <summary>Remembers a new inventory assignment only after CCE accepts an endpoint command.</summary>
    /// <param name="commands">The validated command issuer.</param>
    /// <param name="tankerId">The owned tanker.</param>
    /// <param name="targetId">The compatible endpoint.</param>
    /// <param name="extractorId">The extractor owning the intended shuttle.</param>
    /// <returns>Whether the command was accepted.</returns>
    private bool TryAssign(AiCommandIssuer commands, Guid tankerId, Guid targetId, Guid extractorId)
    {
        if (commands.AssignTanker(tankerId, targetId, explicitRoute: true).Status != AiCommandStatus.Accepted)
        {
            return false;
        }

        _extractorIds[tankerId] = extractorId;
        return true;
    }
}
