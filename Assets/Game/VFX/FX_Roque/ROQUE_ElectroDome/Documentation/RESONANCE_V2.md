# JYN — THUNDER GOD V2 / RESONANCE

## First look in Valcyr

1. Import **ROQUE_ElectroDome_V2_Resonance.unitypackage** over the existing ElectroDome V1 installation. Select the existing **Roque Electro Dome Emitter** on the playable Jyn. Choose **Use Resonance V2 + High**. The original profile field remains available for comparison. Keep the same contact callback and camera rig.
2. In **Camera and quality**, set **Gameplay camera** to the real Unity Camera that renders Valcyr. For Cinemachine this is usually the camera with the Brain. An empty field uses Camera.main. Check the displayed camera name in Play Mode.
3. Enter Play in your normal scene. Select the live Jyn instance. Click **PLAY FX IN GAME** or perform her existing punch. For a quick check press **Peak**, then drag **Membrane visibility** from 0 to 1. The original effect is available through **Compare V1** when a V1 profile is assigned.
4. Test **Cinematic Scene Darkness** at 0 and 1 while holding Peak. The signature starts at −1.4 EV. In linear working space its nominal background multiplier at full darkness is about 0.38. The final pixel value also depends on local illumination, tone mapping, transparency and artistic passes. Camera Bloom is left to the game.
5. **SAVE CURRENT SETTINGS TO PROFILE** explicitly writes the temporary art copy into the active source asset. The default source is shared by emitters using Resonance defaults. To make a character-specific look, duplicate the asset in the Project window outside Play Mode and assign it to **V2 profile override**. Placement, camera, quality and test controls belong to the scene component. Set those in Edit Mode to keep them across Play sessions.

## Directing the shot

| Action | Result |
|---|---|
| PLAY FX IN GAME / RESTART FX | Uses the emitter’s current contact, projection and facing. A dedicated test instance keeps a fixed seed and bypasses damage, attack IDs and animation events. |
| STOP / CLEAR FX | Releases the test instance. Real combat hits retain their own lifetimes. |
| Loop / Loop gap | Replays at the current character position after each complete tail. |
| Freeze / FX time / phase buttons | Hold and scrub just this effect. The player, enemies, camera and scene clock can continue moving. Uncheck Freeze to resume. |
| APPLY SETTINGS | Rebuild the test from its original contact and seek to the current time. Profile changes normally rebuild the visible test automatically. Use Restart after moving the contact. |
| Compare V1 | Uses V1 rendering and the emitter’s original art asset for the manual test. Uncheck to return to the temporary V2 look. The seed and normalized phase are shared. |
| Shape, particles and lighting | Tune field dimensions, complexity, stars, ionization, glow and local light. |
| Advanced settings | Visible layers controls coarse isolation. Within Resonance, switch ribbons, rays, atmosphere, stars, glitter, streaks, hotspots, micro-filaments and plasma fragments separately. Use the membrane and population groups for their individual toggles. |
| Capture and performance | Record eight real Game View PNGs, inspect the live test counts or record a CSV. The optional test key is off by default and appears with the legacy input backend. Check your own input bindings before enabling it. |

**Impact and attack settings** contains the original V1 source, the facing SpriteRenderer, local offset, floor mask, raycast distance, normal alignment, pool size and accessibility settings. The V2 profile carries artistic scale, power and speed. The scene component has additional multipliers for its specific owner. Setting FX speed to zero holds simulation time.

## Visual controls

- **Arcs** defines channel and branch counts, branching depth and reach, fractal displacement, thickness, HDR colors, pulse and breakup. **Resonance > Discharge** adds independent material noise, edge disturbance, motion coherence, turbulence, corona falloff, ignition and wave gain. The discharge map stores three bands of procedural noise. Actual paths form in world space.
- **Membrane** sets visibility, Fresnel, spatial noise scale, iridescence and optional refraction. **Resonance > Field** changes front and rear contribution, pulse, movement, activity around live sources, warp and fragmentation. Refraction requires Opaque Texture, camera support and a compatible quality profile. Soft intersections use camera depth when supplied.
- **Resonance > Ribbons** sets the travel, width, angular length, lifetime, speed, climb, distortion, trail length, taper, emission, tint and flecks. **Rays** controls the transient contact, crown and rupture fans. The long current on the floor shares the ground layer.
- **Resonance > Optics** sets stars, glints, streaks, plasma shards, glow, light scatter and translucency. **Atmosphere** controls density, opacity, color, speed, turbulence, scale and dissipation. Shell and channel geometry use mesh particles, sparks use stretched particles, and atmosphere and stars use spatially distributed billboards. The frame atlas uses four families with four samples each. The simulator uses CPU time steps with GPU shading. Particle counts include mesh carriers and secondary systems, so the total can exceed the budget of the ballistic particle pool.
- **Ground / Dust** controls the pressure radius, contour, terrain cache, thickness, swept interaction, impulses, drag and illumination. Enable Conform and assign walkable surfaces for uneven floors. Geometry depth occludes the field. The cache approximates floor height and does not model propagation around walls. Dedicated reactive dust coexists with the original impact dust.
- **Timing** retains six overlapping time windows, each with start and end in seconds. The six inspection buttons derive their times from those windows. **Direction / Shape** controls formation, expansion, silhouette, twist, vibration and directional release. **Lighting / Cinematic** provides exposure curves, recovery and compensation. **Response** includes hold after rupture, light travel, flicker, directional highlight, color preservation and brightness ceiling.

## Game integration

Use your current attack callback. The supported entry points are `PlayElectroDome()`, `TriggerImpact()`, `TriggerImpactAt(position, normal)` and `TriggerImpactWithId(position, normal, id)`. Use one route for each attack. Distinct IDs permit simultaneous hits. The last 16 IDs are cached. Parameterless events can only be correlated within the same frame. If custom code uses the lower-level Spawn API with an explicitly supplied art profile, pass `emitter.Working` to use the live V2 art. The special test instance is separate from combat pooling.

The saved SpriteLightingController version writes local light and rim parameters into a property block on each LateUpdate. V2 supplies real point lights for lit materials and retains the previous shader globals. With the player's sprite selected, compare the point-light response first. For sprites that need a separate directional edge, assign **Facing sprite** and choose **Add optional sprite highlights** in Edit Mode, or add **Resonance Receiver** directly to a SpriteRenderer. The receiver samples the current sprite, estimates edge direction from alpha and uses the nearest active V2 impact. It renders an additive child and preserves the game’s own property block. Its approximation targets ordinary single-sprite meshes. Custom vertex offsets, special billboard passes, sprite skin deformation, depth writes and sorting on the production shader require verification in the game. Use the receiver selectively to avoid doubled illumination.

The camera-specific darkness pass uses a single multiplicative draw after opaque scene rendering and before the luminous particles. It combines overlapping requests by strongest reduction. It works independently of post-exposure Volume evaluation. Screen Space Overlay UI is drawn later. Transparent environment objects, camera stacks, HUD layers and custom pixel or watercolor passes can composite in different orders. In Frame Debugger inspect **Scene exposure** before **Resonance channels**. The ambient and directional multiplier API remains available for the project’s lighting owner. Camera Bloom, original Volumes, directional lights and renderer assets are managed by the game.

## Actual Game View verification

Keep the same camera framing and the Game tab visible. In **Capture and performance**, choose **Capture 8 Game View frames** and an output folder. It records the normal scene, contact, wave, formation, peak, rupture, residual and recovery. The test trigger freezes the effect at selected instants. For a full punch including your animation, use the original attack callback during regular gameplay. The eight-frame capture does not lock camera motion or change global game time.

Use **Measure baseline, one hit and overlap** at 2560 × 1440 in the representative industrial interior. Leave other attacks idle while measuring. The CSV records four cycles per condition with stage labels, CPU/GPU timing when available, draw calls, GC, total Unity allocation, procedural mesh vertices, live particles and lights. Exclude warm-up cycle zero for steady-state comparisons. Inspect the frame containing each peak alongside the baseline. FrameTimingManager can lag by several frames. Missing counters return −1. Editor numbers include other work in the scene. Measure a player build with Unity Profiler for hardware acceptance. At 100 FPS the whole game has 10 ms per frame.

The delivered build was reviewed against the written brief, saved sprite controller and supplied visual targets. Its HLSL stages were checked externally using substitute Unity includes. Project-specific C# compilation, final shader import, Game View frames, live sprite behavior, exposure order and Apple Silicon performance remain unverified.

## Rollback

For immediate A/B testing use **Compare V1**. To run the original look in normal combat, turn **Resonance V2** off and select your original V1 quality and profile.

For a source rollback, exit Play Mode, remove any optional Resonance Receiver components you added, restore original quality and profile references, and close Unity. Move the new files listed in **Resonance_V2_Files.txt** and their .meta files outside Assets. Preserve any new profiles you authored. Reopen the project and import **ROQUE_ElectroDome_V1_Scripts_Backup.unitypackage**. It contains the original distributed V1 versions of the replaced scripts with the HotColor fix. If you customized those scripts before import, use your own revision history for that local version.
