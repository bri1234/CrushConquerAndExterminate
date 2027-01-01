# Player guide

[Quick start](../README.md) · [Controls](#controls) · [Upgrades](#upgrades) · [Prototypes](#prototypes) · [Alliances](#alliances-and-messages)

## Maps

Every build includes 30 maps with eight start positions each. **Settings > Terrain Style > Map artwork**
uses the landscapes below for bundled maps and the artwork embedded in local maps.
A style override changes only the display.

| Default terrain | Maps |
| --- | --- |
| Green Delta | Tidal Reach, Braided Ford, Mangrove Keys, Floodgate, Reed Sound, Split Current |
| Ochre Desert | Sunder Ridge, Scarab Pass, Broken Crown, Red Fault, Copper Shelf, Needle Gap |
| Ruined City | Iron Orbit, Switchyard, Lock Nine, Black Site, East Wharf, Old Foundry |
| Olive Grassland | Pine Hollow, Twin Lakes, High Meadow, Thorn Maze, Fern Vale, Moorland |
| Dry River | Salt Flats, Dust Devil, Lost Oasis, Long March, Wadi Run, Amber Basin |

Each map has its own starting layout. Bases are at least 32 tiles apart, with a well ten tiles from each start.
Additional reserves lie along contested routes. **Long March** and **Switchyard** offer broad fronts.
**Mangrove Keys** and **Braided Ford** concentrate traffic on bridges. **High Meadow** and **Scarab Pass**
reward control of the gaps between ridges.

Local maps live beside the game settings under the following paths.

| Platform | Map directory |
| --- | --- |
| Windows | `%LOCALAPPDATA%\CrushConquerAndExterminate\maps` |
| Linux | `$XDG_CONFIG_HOME/crush-conquer-and-exterminate/maps` (defaults to `~/.config/crush-conquer-and-exterminate/maps`) |
| macOS | `~/Library/Application Support/CrushConquerAndExterminate/maps` |

Put your own `.cce` maps in the `custom/` subdirectory and restart the game. Bundled maps take precedence
over local files with the same name. Saved games require the corresponding map. Multiplayer checks
map names and fingerprints locally.

## Playing

**Start Single Player** opens a skirmish against computer players on the multiplayer maps. The lobby starts with one
computer opponent. Use the arrows on a field or left click its value to advance and right click to step back.
**Add AI** fills an empty slot. **Watch game** hands your slot to a computer until you choose **Play myself**.
Choose **Custom** start positions to edit individual numbers. Assigning an occupied position swaps the two slots.
Open **Map selection** to preview a map with the pointer and click to select it. Esc cancels the selection.
The match runs only on your machine and opens no network port, and a saved skirmish continues the same way.

**Start Multi Player** hosts a game or joins one over UDP. Each of the two lobbies remembers its own last configuration.

In **Settings > Language**, choose **Deutsch** or **English** (default), then
select **Apply**. The setting controls both the interface and spoken lines,
including unit responses and alerts. It is local to your computer.

On first launch, CCE tests Low, Medium and High in a moving scene for about
15 seconds. **Automatic** uses the highest preset that averages at least
57 FPS with at most 5% of frames above 20 ms, targeting a steady 60 FPS.
If none qualifies, CCE uses Low. Existing manual presets are preserved.

To retest at your usual window size, open **Settings** from the main menu,
select **Test graphics** and confirm the recommendation with **Apply**.
Cancel with **Esc**. You can also choose a manual preset under **Graphics Quality**.
Low uses simple lighting and the least texture memory. Medium adds detailed
materials and reflections. High adds dynamic shadows and ambient occlusion for
ground models. Changes apply to matches and the test arena without a restart.

**Render Scale** sets the width and height of the rendered world to 50%,
66.7%, 75%, 85% or 100% of the window size. The default is 100%. The settings
dialog shows the resulting pixel dimensions as you resize the window. The game
upscales the scene to fill the window and draws the interface at full resolution.
For example, 50% in a 3840 × 2160 window renders the world at 1920 × 1080.

**Frame Rate Limit** offers 30, 45, 60 (default) or unlimited FPS. Lower limits
can reduce power use. Select **Apply** to save both choices. **Test graphics**
uses the selected render scale and temporarily targets 60 FPS for comparison.

If a match stays below 40 FPS for 15 seconds and game updates account for
little of the delay, CCE offers to lower quality by one step. **Yes** applies
and saves the lower manual preset. **No** dismisses the notice for this match.
**Do not ask again** disables future notices. The 30 FPS limit suppresses
this notice automatically.

## Controls

Open **Controls** from the main menu or pause menu for a quick reference. **Settings > Control hints** toggles the
contextual tips and upgrade highlights. Hover over a production tile for one second to see its mouse shortcuts.

### Mouse, inside the map view

| Input | Effect |
|---|---|
| Left click on an entity | Selects it |
| Click the selected mobile headquarters again | Deploys the headquarters on clear ground |
| Left drag | Selects everything inside the box |
| `Shift` + left click on an entity | Adds it to the selection, or removes it again |
| `Shift` + left drag | Widens the selection instead of starting a new one |
| Left click on a valid target | Orders the selected units: attack, repair, board a transport, deploy an oil extractor, send a tanker, enter a repair bay |
| Left click on free ground | Moves the selected units there |
| `Alt` + left click | Forces an attack, including on friendly units and on bare ground |
| `Shift` + left click on ground, with a producing building selected | Sets the gathering point of that building |
| `Shift` + left click on ground, with units selected | Adds a stop to their route; the units drive the stops in order and halt on the last one |
| Double click on an already selected transporter | Puts its passengers back on the map; an air transport lands first |
| Right button held | Pans the map; the settings decide whether the viewport or the landscape follows the mouse |
| Right click without moving | Clears the selection |
| Mouse wheel | Zooms in and out |
| Middle click | Resets the zoom |
| Left click on a product in the sidebar | Queues one more copy, or picks a building for placement |
| `Ctrl` + left click on a unit in the sidebar | Produces it continuously, shown as `∞`, until the order is reduced or cancelled |
| `Alt` + left click on a product in the sidebar | Centers the map on the building that makes it, without ordering anything |
| Right click on a unit in the sidebar | Removes one queued copy; on continuous production it leaves 10 copies |
| `Ctrl` + right click on a unit in the sidebar | Cancels the whole order at once and refunds the copy in progress |

### Keyboard, during a match

| Key | Effect |
|---|---|
| `Space` | Stops selected units and clears rally points on selected production buildings. Selected towers cancel manual attacks and resume automatic defence. |
| `U` | Unloads every selected transporter; an air transport lands first |
| `I` `V` `C` `P` `B` `T` `W` | Opens the build category: infantry, vehicles, prototypes, aircraft, buildings, towers, walls |
| `A` / `M` / `R` | Same as the alliance, message and recycle buttons |
| `Tab` | Shows and hides the minimap, once your weapons building has reached level 1 |
| `Insert` | Selects your research building, ready for the next upgrade |
| `0`–`9`, also on the numeric keypad | Selects the numbered group |
| `Ctrl` + `0`–`9` | Stores the selected units as the numbered group |
| `Esc` | Opens the in-game menu, and steps back out of dialogs and the message line |
| `Ctrl` + `+` / `-` (also numeric keypad) | Increases / decreases simulation speed; host only |
| `Ctrl` + `Home` | Restores normal simulation speed; host only |

## Upgrades

A new building starts at level 0 and can be raised to level 5, as far as the match's technology limit allows. Select
your research building (`Insert`) and left click the building to upgrade: the cursor shows whether it can be upgraded,
and clicking the same building again cancels the upgrade. Only one upgrade runs at a time, and it costs less and
finishes sooner the higher the research building's own level is.

| Upgraded building | What its level unlocks |
|---|---|
| Headquarters | Further buildings, walls and energy plants |
| Barracks | Further infantry |
| Vehicle factory | Further vehicles, aircraft and mobile buildings, per factory; prototype chassis and support modules |
| Weapons building | Towers, prototype weapons, the minimap (level 1) with enemy contacts (level 2), and armor for newly built vehicles and aircraft, for your whole faction |
| Repair building | A higher repair rate |
| Energy plant | More oil from every delivery |
| Research building | Cheaper and faster upgrades |

The building names differ per faction; the factions' vehicle factories, for example, are the Machine Shop, the Beast
Enclosure and the Macrounit Factory. A category button appears as soon as there is something to build in it.

At weapons level 4, every faction can build its heavy tower and fit artillery to a large prototype chassis.
Level 5 unlocks the EMP Generator, Sonic Boom and LTA for the Remnants, Frenzy for the Ashborn, and the Shield
Generator for the Mechanoids. The armor bonus for newly built vehicles and aircraft rises from about 24% to 30%.

## Prototypes

Prototypes are vehicles you assemble yourself. Their button stays dimmed until a vehicle factory and your weapons
building have both reached level 1; resting the pointer on it names the buildings of your faction. Press `C` or click
the button to open one column per vehicle factory:

1. Click the column's top tile to open the configurator for that factory.
2. Click a chassis and a weapon. Support modules toggle on and off and use up the remaining load capacity. The small
   window shows the capacity left and the price, and modules that no longer fit are dimmed.
3. Click one of the seven save tiles beside the configurator to store the design.
4. The design now sits in the factory's column. Order it like any other unit, including continuous production. Small
   icons along the top of its tile show the mounted support modules, and resting the pointer on it spells them out.

Designs belong to their factory and are lost with it. Losing the weapons building keeps the designs buildable, but no
new ones can be assembled until it is rebuilt and upgraded again.

## Alliances and messages

The **alliance** button in the sidebar opens one tile per other player. Click a tile to offer an alliance; it holds
once the other player clicks your tile too, and `<-` marks an incoming offer while `->` marks your own.
Allies hold their fire and share their sight. Either side ends an alliance by clicking the tile again, and a forced
attack on an ally ends it as well. Computer players accept an offer when the alliance can last and they keep at least
one enemy; they never offer or end one themselves, but an alliance with one, offered or from a shared lobby team, can be
ended. In a death match the last survivors cannot ally, because only one of them can win; under the ally-win
rule an alliance of all survivors wins the match.

The **message** button opens a line for writing to the other human player: `Enter` sends and `Esc` closes it. The button
stays locked while no second human takes part in the match.

## Game speed

The in-game menu's **Speed** row cycles through **0.5x, 1x, 2x, and 4x**. The current
speed is also displayed in the match HUD. Only the host changes multiplayer pacing; clients
receive the selected value and continue executing the authoritative tick stream. Speed can
be changed from the menu while paused and is retained when play resumes and when saving/loading.
A fresh match starts at 1x.

Game rules remain at 20 ticks per simulated second. Speed changes only how quickly those ticks
are scheduled in real time, so movement, production, combat, and bot timers scale together.
Camera movement, menus, audio playback, and network timeouts keep their real-time timing.
Tick work per update is bounded: if the hardware cannot sustain the selected speed, effective
pacing is lower; the game never skips simulation tick numbers to catch up. The headless runner
continues to run without real-time pacing.
