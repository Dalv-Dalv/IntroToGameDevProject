# MAP_AND_JUICE_AUDIT.md

Audit of `feat/map-graphics-and-juice` (`379a1f2`) = `feat/juice-and-shield` (`37ad8ca`) + `origin/map-and-graphics` (`b59d15d`), 2026-12-16.
Nothing was fixed or implemented.

How each claim was checked: **[R]** = seen running in Unity 6000.6.4f1, **[F]** = read from files, **[I]** = inferred from code, not seen running.

**Short version:** the merge is clean and compiles, but the game can't be played through yet.
1. The vision-cone mask runs in **every** scene and turns `MapScene` fully black.
2. `SampleScene` has an inactive `LevelManager`, and its cave is an art test with no link to the level layouts.
3. The rocks have colliders and cast shadows, but nothing draws them.

The juice systems themselves work on the new walls.

---

## 1. Merge Status

- **Clean, zero conflicts.** The two branches have **no changed file in common**, so no Unity YAML was auto-merged or overwritten.
- `map-and-graphics` changes 40 files (31 added, 9 modified). `juice-and-shield` changes 92. Both start from the current `main` (`be089ab`).
- Both source branches are untouched. The new branch is local only (not pushed).

| Shared area | Changed by `map-and-graphics` | Changed by `juice-and-shield` |
|---|---|---|
| Scenes | `SampleScene.unity`, its volume profile | `JuiceTestScene` (new) |
| Ship | `Spaceship.prefab` | `Spaceship_Juice.prefab` (variant of it) |
| ProjectSettings | Graphics, Quality, ProjectSettings | TagManager, Physics2D |
| Rendering | URP asset, 2D renderer, `Assets/Rendering/**` | – |
| Scripts | `Map/ParallaxLayer2D`, `Map/PolygonTextureClipper2D` | `Juice/**`, `Shield/**`, hooks in shared scripts |

**Compile [R]:** clean rebuild gives 0 errors and 0 C# warnings. The 3 new shaders compile. The two `*VisionMaskedLit` shaders give one harmless warning each (`ComputeNormalizedDeviceCoordinates`, implicit truncation).

---

## 2. What `origin/map-and-graphics` Built (Complete vs. WIP)

Two commits: "Tested radiance cascades" and "WIP". There is no radiance-cascade code in the final branch.

### Works
| System | What it does |
|---|---|
| `VisionConeMaskFeature` + `VisionConeScreenMask` **[R]** | Full-screen pass after transparents. Replaces everything the vision light can't see with a solid colour (black). |
| Light blend style 1, renamed `VisionMask` **[F]** | Holds the cone. Light textures now render at full resolution (scale 0.5 → 1). |
| `SpriteVisionMaskedLit` / `Custom_LightMasked` **[R]** | Lit sprite that goes to the shadow colour when unlit. Used by the ship and the cave background. |
| `ParticleVisionMaskedLit` **[F]** | Particle version. Used by 2 particle systems parented to the ship in `SampleScene`. |
| Ship lights in `Spaceship.prefab` **[R]** | `VisibilityCone` (style 1) and `Light` (style 0), both 360° with soft shadows. It is a circle of vision, not a cone. |
| `ParallaxLayer2D` **[F]** | On the cave `Background` (factor 0.5, wraps horizontally). |
| Default pipeline reference **[F]** | `GraphicsSettings` pointed at a pipeline asset that doesn't exist on `main`. This branch fixes it. |

### `SampleScene` right now [R]
Ship in the middle, a very dark rock background, 2 red point lights, and 8 shadow-casting walls (3 boxes, 5 rock polygons). It runs without console errors, but no level loads.

### Unfinished, half-wired or broken
**Blockers**
- **The mask has no off switch.** It runs for every camera except previews. Any scene without a style-1 light is blacked out:
  - `MapScene`: node map completely black, confirmed in the real Game view **[R]**.
  - `MainMenu`: camera output black **[R]**. Its UI Toolkit menu should still draw on top **[I]**.
  - `EnemyTestScene`: lit pixels drop from 99.8% to 22.9% **[R]**.
  - The Scene view is masked too, which makes editing harder **[I]**.
- **`LevelManager` is saved inactive** (already so on `main`), so there is no layout, goal, win/lose or HUD **[R]**.

**Unfinished**
- **The rocks are invisible.** All 5 `Rocks*` have only `PolygonCollider2D` + `ShadowCaster2D`, so you see them only as black shapes **[R]**.
- **`PolygonTextureClipper2D` is never used.** It was clearly written to draw those rocks **[F]**.
- **`cliff_rocks_08` colour + normal textures (40 MB in LFS) are never used**, and the normal map is imported as a regular texture. All normal mapping is off **[F]**.
- `Square` has no renderer. `Square_001/_002` have a `MeshRenderer` with no mesh or material **[F]**.
- `Global Light 2D` is an empty object: its light component is gone **[F]**.
- **The cave isn't a level.** It has no goal, spawners, ceiling or `LevelLayout`, and it isn't connected to the 5 existing `Layout_*` prefabs **[R]**.
- **Some gaps are narrower than the ship** (19.3 units wide): `Rocks`–`Rocks_001` 18.0, `Rocks`–`Rocks_003` 12.8, `Rocks_003`–`Square` 11.3 **[R]**.
- Bloom, Tonemapping and the new SplitToning are all off. `Global Volume Profile 1` is empty and unused **[F]**.

**Settings to review [F]**
- **MSAA is 8x** (was off), on top of full-resolution light textures and soft shadows. GPU cost was not measured.
- The `Mobile` quality level points at a missing pipeline asset (already so on `main`). It falls back to the default one.
- `Resources/PerformanceTestRun*.json` are auto-generated test files that would ship in builds.
- `ParallaxLayer2D.Start` throws if the scene has no `MainCamera`-tagged camera. `MapScene`'s camera is untagged.

---

## 3. Compatibility & Clashes Between `map-and-graphics` and `juice-and-shield`

### Ship & Lights: inherits cleanly, with one trap
- `Spaceship_Juice` gets both lights and `Custom_LightMasked` on all 15 expected renderers **[R]**. Its only overrides are its name and root transform, plus the added shield, console, `Damageable`, `FailLevelOnDeath` and `DamageFlash` **[F]**.
- **Trap: the cave's look is stored on the ship instance in `SampleScene`, not in the prefab.** That is 13 light overrides (blue tint, volumetric haze, radii) and the 2 fog particle systems. Replacing the ship loses them: in my test swap the lights went back to plain white **[R]**.
- Small mismatch: the shield console and the ladders still use `Sprite-Lit-Default` **[R]**.

### Cave Walls vs. Wall Bounce & Shield Cushion: works
All cave walls are solid and on layer **0 (Default)**, which `crashLayers`, the shield's `wallLayers` and the collision matrix all include. Tested with `Spaceship_Juice` swapped in at runtime, launched at speed 12 **[R]**:

| Wall | Hit with | Result |
|---|---|---|
| `Rocks_001` (polygon) | hull | bounced, −18.8 HP |
| `Rocks_002` (polygon) | hull | bounced, −23.4 HP |
| `Rocks_002` (polygon) | shield | bounced, 0 HP lost |

- The plain `Spaceship` currently in the scene has no `Damageable`, so any wall touch would **instantly fail the level** once `LevelManager` is on **[F]**.
- **A wedged ship dies quickly.** Placed between two rocks closer together than its width, it ping-ponged at 7–9 speed, taking damage every 0.5 s until it died **[R]**. I forced that position, and the ship shouldn't be able to fly into such a gap, but keep passages well over 20 units wide.
- The box walls were queued for the same test, but the level ended first. They use the same layer and code path.

### Vision Cone vs. Juice VFX & Bloom: `MERGE_GUIDE.md` is wrong here
`MERGE_GUIDE.md` §6 says unlit juice VFX "stay visible outside the vision cone". **They don't.** The mask covers the finished image, so the material makes no difference. Same explosion, brightness in open view and behind a wall **[R]**:

| | Open view | Behind a wall |
|---|---|---|
| Mask on | 0.455 | **0.000** |
| Mask off | 0.468 | 0.339 |

| Juice element | With the mask |
|---|---|
| HUD | Not affected, it draws on top **[R]**. Screen fades use the same UI system **[I]**. |
| Shield, explosions, turret glow in open view | Fine, nearly full brightness **[R]** |
| Bolts, explosions, enemies behind walls | Hidden **[R]** for explosions, **[I]** for the rest |
| **Damage vignette** | **Mostly lost:** left edge 0.330 → 0.008, top edge 0.801 → 0.404 **[R]** |
| Threat pings | Sit 10.8 from the ship, so visible in open water. Hidden when that spot is inside a wall **[I]** |
| Turret aim sight | Cut off at walls, which suits the mechanic **[I]** |

**Bloom** works with the mask. Switched on in Play Mode, the shield and explosion glow properly and the hidden explosion stays hidden **[R]**. It runs after the mask, so glow near an edge can bleed slightly into the dark **[I]**.

### Backgrounds & Sorting
- **Our plankton/bubbles can't be seen in `SampleScene`.** They sort at −98 to −96, behind the opaque cave `Background` at −81. Turning them on or off changes nothing in the image **[R]**.
- There is no conflict otherwise: the teal abyss backdrop only appears in `JuiceTestScene`.
- Possible jitter: `ParallaxLayer2D` and the camera follower have no fixed order, so the background may pick up the previous frame's camera shake **[I]**.

### Scene Setup: exact wiring to make `SampleScene` playable
I did steps 2–4 in Play Mode without saving. The layout, HUD and HP loaded with no errors **[R]**.
1. **First**, apply the ship instance's 13 light overrides and 2 particle systems to `Spaceship.prefab`, so the juice variant inherits them.
2. Replace `Spaceship` with `Prefabs/Juice/Spaceship_Juice`.
3. Re-link the only two references to the old ship: `LevelManager.ship` and the camera's `SecondOrderFollower.target`.
4. Set `LevelManager` active.
5. **Resolve cave vs. layouts.** `LevelBootstrap` loads a random `Layout_*` on top of the hand-placed cave and moves the ship to its start. In `Layout_Pillars`, an obstacle overlaps the cave's `Square` wall, and the goal is at y = 40, far above the cave.
6. Layout obstacles have no `ShadowCaster2D` and use flat placeholder sprites, so they don't block vision or match the cave.
7. Turn on Bloom in `SampleScene/Global Volume Profile` (its saved values already match the juice settings: threshold 1.24, intensity 0.5).

**Not tested:** steering, boosting and shooting with real player input, enemies in the cave, the full MainMenu → Map → Level loop, standalone builds, and frame rate.

---

## 4. Recommended Plan to Finish `map-and-graphics` + Integration

### Phase 1: Make it playable (blockers)
- Make `VisionConeMaskFeature` skip cameras/scenes that have no vision-cone light, and the Scene view.
- Do wiring steps 1–4 above.
- Correct `MERGE_GUIDE.md` §6.
- **Done when:** MainMenu → Map → Level → Map works, with the map visible and a level that can be won and lost.

### Phase 2: Turn the cave into real levels
- Draw the rocks: add `PolygonTextureClipper2D` + a lit material with `cliff_rocks_08` (fix the normal map import, or drop it).
- Move the cave out of `SampleScene` into a `LevelLayout` prefab with a start, goal and closed walls. Build the other layouts the same way.
- Give every obstacle a `ShadowCaster2D`. Keep passages clearly wider than 20 units.
- Remove leftovers: empty `Global Light 2D`, empty mesh objects, `Volume Profile 1`, the performance JSON files.

### Phase 3: Tune light, Bloom and juice together
- Turn on Bloom, then decide on Tonemapping and SplitToning with the cone on.
- Keep the damage vignette visible: move it to UI, or draw it after the mask.
- Ambient particles: either sort them above −81 or turn them off for caves.
- Match the shield console and ladder materials. Check parallax during camera shake.
- Measure frame time, then choose MSAA (suggest starting at 2x or 4x) and light texture scale.

### Phase 4: Final smoke test
- Run the `MERGE_GUIDE.md` §10 checklist through the full loop with 2+ players and enemies, in the editor **and** a Windows build.
- Re-check `JuiceTestScene` and `EnemyTestScene`, which now have the vision mask too.

### Decisions to make with the teammate first
1. **Should hits and explosions behind walls stay hidden?** Suggested: yes, it fits the darkness mechanic. Only the vignette needs rescuing.
2. **Is the cave one hand-made level or the style for all layouts?** Suggested: the style for all layouts, since the run map already picks from `Layout_*`.
3. **Who owns `SampleScene` during Phase 1?** Only one person should edit it at a time.
