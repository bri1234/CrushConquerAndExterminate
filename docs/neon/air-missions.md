# Neon air missions

Neon's ordinary commander now runs one optional air mission manager whenever a combat model is present. It can operate one raid and one single-carrier transport at the same time. No new neural architecture, weights or game-core transport rules are introduced.

## Ownership and orders

The manager runs after exploration and before strategy, economy, combat and gathering. Active mission members are excluded from scouting, construction clearance, ordinary combat, repairs and rally feedback. Opening and existing construction/scout reservations take priority when a new mission selects units. Reservations persist through save/load and through the decision that releases a mission, preventing a second controller from overwriting its final command in that decision.

Air orders use the existing command budget and observe actual simulation progress. In particular, an accepted boarding order does not mean that loading has finished. Cancelling boarding uses a movement order: the engine's StopMovement command intentionally preserves entity-targeted actions.

## Raids

- Two to four healthy armed aircraft gather near home, follow a checked flight lane, attack one visible enemy building and return.
- The existing combat network ranks legal building attacks using its existing economic-value, distance, force and risk features. Bounded mission experience adjusts comparable target scores.
- Flight planning checks observed anti-air weapon domains and ranges along the complete segment. It tries a direct route and a bounded set of single-waypoint detours.
- A contradicted or stale target, a lost member, health below 50%, newly observed anti-air or a phase timeout triggers retreat. Gathering and travel allow 60 seconds per phase, attacking 90 seconds. A stalled return releases the remnants only after a return order is in place.
- Feedback uses witnessed target-health reduction and own health loss. A contact disappearing into fog is not credited as a kill. A completed raid has a 30-second retry cooldown.

## Transports

- A transport is useful when the selected ground unit has no complete known ground route, or its route costs substantially more than the direct flight. An observed safe distant landing site can also justify reconnaissance when the ground connection
  is unknown. Unknown terrain is not proof of a barrier; an exhausted search budget alone never justifies a flight.
- Check reachable firing positions around the actual target first. A cliff behind a target can separate the landing zone from the army even when troops can walk directly into firing range.
- Landing sites must be observable, legal, free of nearby armed ground defenders and outside observed anti-air coverage. Each selected passenger must reach a firing approach from the destination and a loading approach at the origin.
- One carrier takes at most six combat passengers, with total seat costs limited by its catalog capacity. Economic vehicles, aircraft, loaded units and repair visitors cannot become passengers.
- Phases are gathering, loading, flying, landing, unloading and returning. Dropped troops receive a legal attack order and rejoin ordinary combat while the carrier returns.
- After 60 seconds of loading, a carrier with at least half the assigned passengers aboard may depart. Cancel outstanding boarding orders and allow up to five more seconds to observe cancellation. Recheck the flight lane and retain only the boarded passengers in the mission.
- A contradicted or stale target, unsafe landing zone, damaged carrier or other 60-second outbound phase timeout cancels delivery. Pending boarding is cancelled, surviving loaded cargo is brought back and unloaded before the carrier is released. A blocked return searches for a nearby legal fallback landing site instead of abandoning loaded troops.
- Feedback reflects delivered passengers, carrier return and failed missions. Completed missions have a 30-second retry cooldown.

## Production, learning and persistence

Useful opportunities add absolute targets of two raid aircraft and one transport through the existing strategy/economy pipeline. Existing units and queues cover those targets; requests never add a new batch every decision. Producer, research and upgrade requirements are included and checked against the match technology limit. Spending respects the strategic reserve, existing commitments and a conservative 60-second income projection. Emergency strategy packages take precedence.

Mission outcomes use the existing bounded, decaying `ActionExperience` mechanism. `SetOnlineLearning(false)` also disables air-mission feedback. This adjusts future ranking scores within the current match; it does not update neural-network weights.

The AI brain schema is `neon-state-6`. It includes mission identities, phases, positions, timing, unit reservations, pending production choices, cooldowns and outcome memory. CCS/CCE format versions are unchanged. Older Neon brain states are rejected rather than migrated.

## Verification and scope

`AirMissionTests` uses the actual headless simulation, real faction aircraft and engine boarding/unloading. Coverage includes raids and barrier-crossing delivery for all three factions; open terrain; long ground detours; fog; flight lanes around anti-air; retreat; seat capacity; carrier loss; unsafe landing; loading timeout; target disappearance; production affordability and real transport construction through the normal economy.

Continuation tests compare uninterrupted execution with repeated controller restoration and with actual simulation snapshot reloads during active missions. They compare the resulting simulation hash and complete saved Neon state. The existing lobby manual-save/autosave tests also remain applicable.

These are functional regression scenarios, not evidence of competitive strength against Helium or Argon across regular maps. The planner deliberately has no global air-navigation search, escort scheduling, multi-carrier assault or coordinated allied air campaign. It plans from permitted threat information. Temporary fog does not cancel an active mission;
stale information and safety limits still do. Threats concealed by fog may surprise a mission.

## Reconnaissance and air missions

- Ground scouting can request one affordable nontransport aircraft when no enemy building is visible or remembered from the last minute and either no useful ground frontier remains or the match is at least two minutes old. It can also request one when an available ground scout has no known path to a remembered enemy building.
- The normal economic spender builds the aircraft and prerequisites. A scout needs no pre-existing visible attack target.
- A reserved scout occupies a separate production slot from the two free aircraft required for a raid. When they use the same product, the absolute target becomes three aircraft rather than counting the scout as an available raider.
- The exploration manager can reserve one available aircraft and use its normal spatial alternatives. Known anti-air corridors are excluded. Other air, combat and gathering managers respect the reservation.
- Missions start from permitted visible targets. An active mission remembers the building anchor separately from the approach/landing position and retains the last sighting tick.
- Losing visibility alone does not abort a mission. Witnessed destruction, a visibly empty former position, three-minute-old information, unsafe conditions and existing phase timeouts still end pursuit.
- Hidden targets receive movement/reconnaissance orders rather than illegal attack commands. Enemy disappearance never earns imaginary damage credit.
- A distant observed safe landing site may justify a transport when fog leaves the ground connection unknown. Unknown terrain is not treated as a proven barrier, and a path-search budget overrun does not justify a flight.
- Feedback records actual observed damage, aircraft losses, delivered passengers, aborts and return. Completed feedback windows are not synonymous with successful missions. Separate outcome events expose that distinction in recordings.


See [Neon evaluation](README.md) for full-map checks and remaining limitations.
