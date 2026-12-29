# Helium

Helium is a rule-based computer player that implements CCE's `IPlayerAi` contract.
Its observations and spatial queries ignore fog of war. Take this into account
when comparing Helium with bots that rely on scouting.

## Architecture and execution

[HeliumBrain](HeliumBrain.cs) prepares the camp and runs the decision cycle.
The implementation is split into `Knowledge/` (regions, effectiveness and combat
balance), `Economy/` (camp, supply and home defense), `Orders/` (requests, priorities
and unit choice), and `Military/` (squads, repairs, bunkers, aircraft and transports).
Opening, camp layout and oil placement are shared through `GameAi.BuildingPlacement`.

Each player owns its decision state and seeded tie-breaking. Use simulation
ticks for timers so changing the decision interval preserves elapsed game time.

## Difficulty and configuration

[AiSettings/helium.json](AiSettings/helium.json) sets the decision interval,
command budget, production cost and production time for each difficulty.
[HeliumPlayerAi](HeliumPlayerAi.cs) loads the selected profile when the player
is created. The simulation applies the production factors. Helium ranks products
by relative prices and uses fixed resource thresholds.

## Limitations and verification

- Coarse regions limit amphibious movement and landing choices.
- Dense bases can obstruct tanker routes and interrupt income.
- Helium can run out of accessible oil sites and struggle to reach aircraft
  and transport technology. It does not design modular vehicles.

Focused tests live in `tests/GameAi.AiBotHelium.Tests`, including attack, retreat,
transport and repair scenarios.
