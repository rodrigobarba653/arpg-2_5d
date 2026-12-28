ROQUE  /  EARTHBORN
Breakable steel wall   •   Unity 6 URP

PLAY IN YOUR SCENE

1. Drag ROQUE_BreakableWall.prefab into the level. The pivot sits on the
   floor at the middle of the threshold. Point local +Z through the wall
   in the direction of the strike. Keep the object dynamic.
2. Enter Play Mode. Select the scene instance and press Test Hit once
   per strike. Reset Wall also works during a strike.
3. Check that the camera sees layer 9 and that your player's physics layer
   collides with it. The source prefab used layer 9. The package leaves
   project layers, camera, renderer, mixer and physics settings untouched.
4. For contact fading use Depth Texture on the URP asset or camera.
   The effect can run without depth, with harder intersections. The shake
   control defaults to zero and uses the camera tagged MainCamera.

FIT

The supplied wall was a cube measuring 2.10 x 0.12 x 1.27 with its broad
face in XZ. The prefab stands it upright about X and doubles the dimensions
to 4.20 wide, 2.54 high and 0.24 deep. Its intact child retains the cube
and original surface settings. The original images are copied byte for byte.
All new assets have separate GUIDs.

The collision opening is 2.60 wide by 2.14 high at root scale 1. No sill.
Uniform root scale 0.5 gives the source dimensions upright, with only 1.07
of headroom. Use uniform scale and allow room for your controller's skin
width. Remove any overlapping solid wall from the passage in the level.
For AI traversal, the level's navigation data must allow a route through
the threshold. This prefab does not change baked navigation or scene data.

GAMEPLAY

Use the namespace Roque.Earthborn. Send one call per confirmed attack.

    var wall = hit.collider.GetComponentInParent<ROQUE_BreakableWall>();
    if (wall != null) wall.Hit(hit.point, attackDirection);

Both arguments are in world space. Pass the direction of travel into the
wall. Hit() uses the authored contact and Inspector direction instead.
The first hit selects the deformation side. A short compression follows
the contact point. The main dent and tear pattern stays centered so the
opening and colliders remain aligned. Strike effects follow the supplied
position. For a persistent overlap, also deduplicate per attack in the
attacker. The wall ignores hits during movement and its minimum interval.

Stage is the number of accepted hits. CanHit includes the cooldown.
IsOpen turns true at the release point of the third hit. ResetWall()
restores the source mesh and blocker, stops sounds, clears particles and
returns fragments to the pool. The scene instance retains its damage
while disabled. New instances start intact.

TIMING AND EFFECTS

At speed 1 the hits take 105, 120 and 145 ms. Each crosses its authored
intermediate pose at 48 percent. The later two release the matching steel
at this point. Final Dust Dissipation Time starts at the third release.
It bounds the dust lifetime. The cloud becomes translucent before the last
particles expire. Intensity changes particle count. The scene lighting,
camera distance and exposure determine the visible reveal.

The runtime reads seven authored poses from Art/Pressings.bytes and
shares the pose tables and fragment meshes between walls facing the same
way. The moving surface, seven Particle Systems, audio voices and pooled
fragment renderers are created in Play Mode. SteelFragment is an internal
template that receives its mesh when launched. Only place the main prefab.

Large debris sweeps against static scene colliders, using gravity, angular
motion, bounce and contact sounds. It cannot block or shove the player.
Debris Quantity 1 releases all authored panels. Higher values add hardware.
Use a static floor collider for settling. The small particle slivers expire
without physics. Eleven synthesized mono PCM clips run at 48 kHz.

CHECKS

C# offline compilation used Unity 6000.0.75 runtime reference assemblies
and separate editor API references. The effects shader was checked with
DXC against Unity 6.0 URP headers. An isolated controller harness exercised
30 sequences with engine services simulated. Archive references, audio,
texture identity, vertex tracks and final geometry clearance were checked.
Unity import, Play Mode, your project's render settings and performance
on the target hardware were not tested here.
