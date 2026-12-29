# Neon prototype

The ordinary `neon` factory loads the hash-pinned, embedded `bundle-adaptive.json`: neural strategy,
economy, composition, combat, exploration and placement. The lobby and arena display
**Neon (prototype)**. No external model files or configuration are required. Each player
has independent controllers; weights are shared read-only. Invalid models fail explicitly.

[neon.json](AiSettings/neon.json) controls the decision interval, command budget
and production factors for each difficulty level. `GameEconomyDefinitions.Capture(world)`
supplies the effective prices and durations. Models train at standard production
cost and duration. Check other difficulty levels and island maps separately.
See [current limitations](../../docs/neon/README.md).

The commander runs opening, demand, exploration, air missions, bunker visits, strategy,
economy, combat and gathering in that order. Opening and construction clearance reserve units first, then scouting,
then air/bunker missions and combat; gathering cannot overwrite these orders. Economic spending has one authority,
`GameEconomyAdapter`, which preserves accepted production when strategy changes. Explicit
external demand remains possible through `DemandManager.Publish` and `ResumeAutomaticStrategy`.

Placement ranks legal headquarters/source layouts, construction sites and rally points.
The shared placement helpers retain footprint, entrance, tanker-route and clearance checks.
Exploration uses permitted sightings and remembered contacts; its source choices supersede
the reference strategy's old 24-tile expansion radius. Existing source commitments survive
until completion, contradiction or the documented stall limit. No hidden world state or
reference-policy fallback supplies neural choices.

Rally selection additionally learns during each match. Accepted gathering movements supply
feedback after 20 seconds or expected travel time plus 10 seconds (up to 70 seconds): timely arrival is rewarded, while stalled movement,
damage and losses reduce the preference. Formation members are measured against their own
assigned destinations and averaged once per group, site and unit type. Path cost and public
movement speed determine expected arrival. Redirected, reserved and repairing units do not produce false failures.
The moving average uses a 0.25 learning rate, contributes at most +/-0.5 to a neural score,
and halves its influence every two minutes. Experiences are separated by site, unit type,
visible threat presence and congestion; at most 128 contexts and 128 pending/member results are retained.
Every 30 seconds the selector may try another legal, no-more-exposed site within 0.15 of the
best adjusted score. Waiting is never replaced by exploration. Infantry factory rally points
are reconsidered every 20 seconds. Combat may interrupt gathering for other actions, but
does not repeatedly replace active gathering trials with new formation commands.

Combat uses recent damage/losses, observed enemy composition, target value, contact age and
destination pressure. Target menus retain nearby opponents, home threats and economic opportunities.
New home threats or substantial losses can interrupt the four-second evaluation interval after
one second. Rally menus offer up to sixteen alternatives around the camp, with local strength,
front distance, approximate route exposure and path detour inputs.

Accepted attacks also collect bounded feedback in nonoverlapping twelve-second windows.
Visible enemy damage and own losses are valued using public replacement costs. Disappearance
of an enemy alone never counts as a kill. Comparable situations share feedback within the match;
confidence grows with evidence and old values decay. Economic learning only credits isolated,
completed tanker purchases after thirty seconds of income evidence. Concurrent investments,
infrastructure changes, source depletion and tanker losses cancel ambiguous feedback.

This is player-local outcome learning, with frozen neural weights. New matches start without experience.
`NeonPlayerAi.SetOnlineLearning(false)` disables rally, combat, economy, exploration
and air-mission learning for controlled comparisons;
individual controllers also expose their switches. Diagnostics expose scores, completed observations,
urgent evaluations and cancelled economic trials. Command legality remains authoritative.
Focused engine tests compare enabled/disabled learning after rally damage and cover accepted
movements, ownership changes, formation destinations and pending-feedback save/load.
These checks establish functional adaptation, not improved full-game win rates.

Host saves contain exact model identity and explicit controller state: production commitments,
strategy goals and deadlines, unit ownership, opening/construction reservations and permitted
memory. The current brain contract is `neon-state-6`, including rally, combat and economic experience,
pending feedback, recent damage, exploration timing, repair visits, postponed sources,
air missions, bunker reservations, selected counter products and target memory. Load recreates derived
navigation/catalog caches and requires the same bundle.
Simulation and AI state are captured at the same tick, including autosaves. CCS/CCE version
numbers are unchanged; previous save-container layouts are not supported.

Direct `NeonPlayerAi` construction and explicitly supplied partial bundles remain available
for teachers and isolated tests. The historical reference-policy tests select their own
fixture explicitly. `GameHeadlessApp --neon-models <manifest>` supports a frozen evaluation
bundle; it does not modify the embedded default.

See [evaluation and training lessons](../../docs/neon/README.md),
[air missions and reconnaissance](../../docs/neon/air-missions.md),
[model identities](Models/README.md), and [strategy contracts](Strategy/README.md).

Model loading validates formats, feature schemas, dimensions and finite bounded weights.
Catalog and compiled simulation fingerprints do not restrict inference. Validate gameplay
changes with functional tests and evaluation matches. Bundle file checksums and saved-player
model identity checks remain enabled.

## Economy and exploration

- Strategy observations read the remaining oil from an owned extractor. The covered patch still contains its original reserve and must not be used as the current amount.
- A source selection is retained for up to 60 seconds while production/deployment is arranged. Existing accepted-deployment commitments keep their own execution timeout.
- After 60 seconds of fruitless waiting, exploration re-ranks safe reachable source/scouting alternatives when income or enemy information is missing. It does not force expansion into observed danger.
- Exploration records bounded, decaying feedback for fruitless waits, reached destinations, stalled movement and lost scouts.
- After 60 seconds without orders or pending commitments, the economic spender re-ranks feasible productive alternatives if its network still chooses to wait. Existing affordability, placement, reservation and command checks remain authoritative.
- Stored resources can fund an army after oil exhaustion; losing the income chain no longer makes every military composition ineligible.

## Military recovery and composition

- Combat tracks progress for movement orders without a visible entity target as well as for attacks.
- A healthy, undamaged group that has made no progress for 60 seconds can reconsider safe movement. This does not force a weak group into a defended destination or penalize a necessary retreat.
- Stalled movement and unproductive waiting feed the existing per-player outcome memory. Corrections remain bounded and decay; shared model weights are immutable.
- The two vehicle packages can request a faction-supported counter against observed vehicles. Later funded packages can request a building counter. Selection uses public damage, firing rate, range, durability and cost, subject to the technology ceiling.
- The concrete vehicle product is retained with the composition commitment. Continuation, replenishment, costs, prerequisites and save/load use that product, rather than silently reverting to the basic vehicle.
- Air-defense and repair alternatives remain available. Nonmilitary unit goals survive composition updates.

## Bunkers and bounded choices

One technician can claim a nearby observed unopened bunker with a safe reachable
approach. Other reservations take priority; dangerous or stale assignments are
withdrawn with a retry delay. Production uses the same economic spender.

Neural policies rank bounded, partly heuristic menus: seven strategy packages,
limited composition quantities, one ordinary combat group, reachable scouting/source
shortlists and legal placement alternatives. Legality, prerequisite resolution,
ownership, command budgets, commitment timeouts and recovery rules remain classical
code. Networks do not author arbitrary build orders or learn unlimited tactics.
Individual-unit micro, multi-carrier coordination and modular design authoring
remain outside this implementation.
