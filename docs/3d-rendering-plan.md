# 3D rendering in MonoGame

The game and map editor render calibrated 3D models above 2D terrain. Ground
models share a depth buffer below the foreground. Airborne units and falling
wrecks are drawn above it. Missing model files produce a magenta marker.

## Using the renderer

Construction and recycling share a reversible timeline. Placement previews
show the finished, stationary LOD0 model with 55% opacity. Green indicates
a valid site and red indicates blocked placement. Destruction follows the
existing simulation clocks. Modular vehicles use procedural assemblies with
independent aiming. Salvo rockets and bombs have 3D bodies. Smaller shots,
surface marks and particles use procedural masks.

Buildings, towers and walls use LOD0 at every zoom when available. Mobile units
select LOD2 below 48 screen pixels, LOD1 from 48 to under 108 pixels and LOD0
at 108 pixels or more.

The camera uses a 35.264° elevation. Each definition shares one uniform scale
and one anchor offset across all zoom levels and directions. These values live
in `assets/models.json`. The scale stays fixed while a unit turns.
The renderer loads meshes on first use and releases them with the level.
The first appearance of a model or detail level can take longer than a warm frame.

## Graphics quality

The applied `graphicsQuality` preference is local to the player. It stays
independent of zoom, model size calibration, and LOD.

| Preset | Material and lighting | Extra passes |
|---|---|---|
| Low | Base color, team paint, two vertex lights | None |
| Medium (default) | Tangent-space normals, roughness, metallic, GGX direct lighting, studio sky reflections and ACES filmic fit | None |
| High | Medium plus dynamic self-shadowing and screen-space ambient occlusion for ground models | Light depth and camera depth |

Team paint replaces the hue of pigmented areas while preserving underlying value
changes and neutral scratches. Medium and High convert sRGB base colors to
linear light. Normal and material maps contain linear data. The supplied ORM
textures have a constant red channel on the painted surfaces. High estimates
additional occlusion from nearby depth samples. Reflections approximate broad
studio light sources and the sky. They do not mirror other units.

High prepares depth from visible ground entities before the terrain. The map
must be the first layer of the frame on targets that discard contents. Aircraft
above the foreground retain Medium shading and their own shadow and depth layer.
The 2D terrain keeps contact shadows on all presets. Switching to or from Low
reloads visible meshes on demand, so the first frame after Apply may take longer.

## Movement and combat animation

Each rendered mobile entity owns a presentation clock shared across mesh detail
levels. Ground travel is unprojected and divided by the calibrated model scale
and cycle length. The per-model values in `ModelAnimationController` approximate
one stride, wheel revolution or full belt loop. They do not enforce foot contact
with inverse kinematics. Wheels and belts stop at the current phase. Walkers
blend to rest over 150 ms. Aircraft keep time-based rotor and wing motion.

The pose sampler blends local translations, scales and rotations before applying
the parent transform. Aiming takes 100 ms and recovery takes 150 ms. Definitions
6 through 20 have a Shoot or Throw pose at each detail level. An idle attack pose
raises the weapon without firing. A change to the simulation's shot counter
triggers recoil for 180 ms and a 75 ms depth-tested flash on applicable weapons.
The flash follows the animated mesh tip. Projectiles still use the simulation's
world-space offsets, so their starting positions may differ slightly.
Multiple shots between two rendered frames share one visual impulse.
When the renderer first sees a unit or after a gap of at least half a second,
it takes the current counter as a baseline to avoid replaying old shots.

The repository includes the baked GLBs. To reproduce the nine extra poses and
the twelve split vehicle barrels from the source meshes, run the
following commands from the repository root. Blender is only used for baking.

```sh
blender --background --factory-startup --python-exit-code 1 --python scripts/bake-infantry-poses.py -- ../CrushConquerAndExterminateAssets
python scripts/split-model-barrels.py ../CrushConquerAndExterminateAssets
```

## Verification

Check movement, construction, target alignment and model visibility at each
quality level. Run the optional model replay tests on a graphical desktop with
`CCE_RENDER_TEST_INSTALLATION` set to the local test installation.

```sh
dotnet test tests/GameApp.Tests -c Release --filter ModelReplayTests --logger "console;verbosity=detailed"
```

## Updating the shader

The DesktopGL shader is embedded so all platforms can build without a local
effect compiler. After changing `Models.fx`, regenerate its companion file
with MonoGame 3.8.5 on Windows and commit both files.

```powershell
dotnet tool install dotnet-mgfxc --version 3.8.5 --tool-path artifacts/3d-tools
artifacts/3d-tools/mgfxc.exe src/GameRenderLib/Render/Models/Models.fx src/GameRenderLib/Render/Models/Models.mgfxo /Profile:OpenGL
```
