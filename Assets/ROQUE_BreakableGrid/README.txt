ROQUE  /  EARTHBORN
Breakable ventilation grille    •    Unity 6 URP

IN YOUR LEVEL

Import the complete package. Drag ROQUE_BreakableGrid.prefab from
Assets/ROQUE_BreakableGrid into your scene. The wall package is optional.
A replacement should occupy the original instance's transform. Remove or
disable any old grille or solid wall still spanning the opening.

Enter Play Mode, select the root scene instance and press Test Hit three
times. Use Reset Grid at any point. No setup window or test scene is needed.

Placement matches BreakableGRID. The root keeps layer 0, 45 degrees of yaw
and uniform scale 2.78. The original pivot is inside the grille. At the
default scale set the pivot about 1.029 units above your floor if you are
placing it from scratch. Its visible face points toward local +X. The test
strike travels along local -X. Rotate or uniformly scale the root only.
Leave static batching off.

Dimensions at the original scale
  Outer size        3.303 wide, 2.361 high, 0.399 deep
  Walkable opening  2.12 wide, 2.08 high
  Bottom edge       1.029 below the pivot

The source had no collider. The new full blocker stays solid through both
initial hits. On hit three the sill releases and only two side colliders and
a header remain. Use a floor with a static physics collider for bouncing
parts. The prefab does not modify the level's navigation data.

ATTACK CONNECTION

    using Roque.Earthborn;

    // In your existing confirmed hit handler, with a RaycastHit named hit
    var grid = hit.collider.GetComponentInParent<ROQUE_BreakableGrid>();
    if (grid != null) grid.Hit(hit.point, attackDirection);

Both arguments are world-space. Pass the direction of travel into the vent.
Hit() uses the Inspector direction and an authored contact point. The first
impact chooses the deformation side. A brief compression follows the contact
while the permanent tears stay aligned with the louver mounts. Send one
event per attack. CanHit checks the cooldown. Stage counts accepted hits.
IsOpen reports passage clearance. ResetGrid() also clears transient effects.

WHAT BREAKS

1   Eight angled louvers bow and twist against the backing. Air jets carry
    dust through the slits. The edges and mounting hardware rattle.
2   Four sheared blade sections and the center liner kick free, exposing
    the inside of the duct. Surviving blade tips curl at the cuts.
3   The remaining center pieces and split sill release. The torn side tabs,
    header and pivot stubs stay clear of the opening. The moving pieces
    start on their last attached pose. Hardware has one-way scene contacts
    so it cannot push or trap a character.

Default movements take 95, 115 and 138 ms. Final Dust Dissipation Time is
measured from the final rupture. The cloud fades progressively. Set Debris
Quantity to 1 for all matching pieces. Higher values add small hardware.
Enable Depth Texture on the URP camera or pipeline for soft contact fading.
Shake is off by default and targets the camera tagged MainCamera.

ART AND COMPATIBILITY

The original Air_Grid_01 FBX provides the placement preview. The Play Mode
surface uses that model's frame, eight paired vanes, backing and UV layout,
subdivided for bending and detailed with hems, fasteners and supports.
Seven authored poses and the fragment meshes are in Art/Louvers.bytes.
Runtime builds the particle systems and pooled debris on the instance.
VaneFragment is a helper prefab whose mesh is assigned at launch.

The source shader was absent from the supplied package. URP Lit uses the
original base image and cool tint. Metallic and roughness were repacked
as metallic and smoothness. Lighting and reflections can differ from the
original shader. No separate shader import, wall system or GLB importer
is needed. The original files and their GUIDs remain untouched.

Offline checks covered C# compilation alongside the wall, DXC compilation
against Unity 6 URP headers, archive references, pose geometry, passage
clearance and 30 simulated controller sequences. The tests used stand-ins
for Unity scene services. Live Play Mode, audio mix and target performance
remain unverified.
