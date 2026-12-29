# Terrain rendering

The renderer draws 3D units and buildings on a 2D landscape. Simulation cells
remain 32 × 32 world pixels at every quality and zoom level.

## Terrain styles

Choose **Settings → Terrain Style** and apply the choice. **Map artwork** is the default. Each of the five styles is the default for six [bundled arenas](playing.md#maps). Local layouts in `maps/layouts` use Green Delta. Custom maps keep their own tiles. Each player can independently choose any of the five replacements. The preference also applies to the lobby, minimap and test arena. The editor offers **View → Terrain Style** for local inspection. Saving retains the authored tiles.

| Style | Ground | Landmarks |
| --- | --- | --- |
| Ochre Desert | Rust-coloured hardpan, pale dirt tracks and ochre water | Forked cacti, prickly pears and a mine headframe |
| Olive Grassland | Olive turf, red earth tracks and dark teal rivers | Conifers, craggy banks and volcanic vents |
| Ruined City | Fractured paving, worn asphalt and stagnant green canals | Brick tenements, street lamps, debris and quays |
| Green Delta | Grass, leaf litter and river water | Deciduous trees, mossy rocks and a water tower |
| Dry River | Golden dunes, dry earth and turquoise water | Palms, sandstone bluffs and a ruined cistern |

Ochre Desert, Olive Grassland and Ruined City use separate [material sheets](terrain-materials.md) and Blender scenery. The classic shader joins cliff faces across cell boundaries and omits lane markings. In Ruined City, no-build cells use the road surface and enclosed strips of blocked cells resemble non-navigable drains. These visual inferences also apply to the overview. Movement and construction always use the map's actual attributes. Green Delta and Dry River retain their separate material, road and scenery treatments.

## Renderer and limits

The simulation, network fingerprints and file formats remain unchanged. The renderer reads terrain attributes when the map or style changes. Two RGBA texels per tile encode the surface mix, water depth, directional lighting, bridge candidates and ground markings. The DesktopGL shader blends them in map space. Ground, roads and water use overlapping texture samples on a triangular lattice. Each vertex selects a stable offset inside the material swatch. Blending around the average material colour preserves grain, and continuous texture gradients keep the mip level stable across patch edges. The renderer draws the ground with one quad and does not allocate a full-resolution image of the whole map. Only one style is resident per renderer. The two art textures including mipmaps take about 20 MiB on Medium and High, or 5 MiB on Low. High adds moving water, wear and small scenery. Terrain props and models share the same ground depth order. Aircraft follow the scenery.

Cliff attributes point downhill. The camera looks north, so a southward drop exposes the rock face. The opposite bank shows a narrow rim above the lower ground. The shader samples across the slope to place the rim and contact shadow, interpolating the eight directions at bends. The feature texel stores cliff coverage in green and the downhill vector in red and blue. On roads, blue still marks the bridge axis. Green Delta and Dry River only add full-height rock sprites on camera-facing sections.

At load time, each material mip stores its luminance difference from the four neighbouring texels in the unused alpha channel. The shader favours textured samples through overlaps and applies a bounded unsharp mask. Sharpening and the finer mip preference fade out as the camera zooms out. Scenery keeps its original transparency. There is no full-screen sharpening pass.

The renderer uses terrain attributes to place scenery deterministically. Large structures need fully blocked footprints. Crossings are inferred from nearby water. The 30 bundled maps use their own terrain contours, routes and starting positions from [the map builder](../scripts/maps/). Landscape variation is baked into the CCE archives, so every client uses the same terrain regardless of the local graphics settings.

## Review and reproduction

Run `dotnet run --project src/GameApp -c Debug -- --terrain-preview`. This small comparison scene has scripted vehicle motion and fixed landmark positions. It uses the same terrain shader and depth ordering as matches and runs with bundled assets.

Press **T** to cycle styles and **1**, **2** or **3** to compare graphics presets. **Space** pauses movement. Hold **Tab** to hide scenery. **Z** toggles 2× and 4×. Use the arrow keys to pan and **Esc** to exit.

Each subdirectory of `assets/graphics/terrain` contains a four-quadrant material sheet and nine transparent Blender renders. The quadrants hold base ground, secondary soil, pavement and water in reading order. Run `blender -b --factory-startup --python-exit-code 1 --python scripts/graphics/render-terrain.py` with Blender 5.3 to rebuild the scenery. Append `-- ochre-desert olive-grassland ruined-city` to regenerate only those styles. The source sheets stay unchanged.

Rebuild the embedded shader with `mgfxc src/GameRenderLib/Render/Terrain/Terrain.fx src/GameRenderLib/Render/Terrain/Terrain.mgfxo /Profile:OpenGL`.

Set `CCE_RENDER_OUTPUT` to an absolute output directory on a machine with DesktopGL and run `dotnet test tests/GameApp.Tests -c Debug --filter FullyQualifiedName~ExportDryRiver`. Use `FullyQualifiedName~OpenDesertHasNoVisibleSwatchGrid` to check for repeated brightness bands at the old mirror pitch. The preview export captures all five styles and checks moving vehicle occlusion. Set `CCE_RENDER_TEST_INSTALLATION` to an installation directory and use the filter `FullyQualifiedName~RenderStyledMaps` to render the local layouts with their derived scenery and test the overview passes.
