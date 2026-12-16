# MAP_AND_INTEGRATION_PLAN.md

Master plan to finish `map-and-graphics`, unify it with `juice-and-shield`, and reach a playable vertical slice on `feat/map-graphics-and-juice`.
Written 2026-12-16 from `MAP_AND_JUICE_AUDIT.md`, plus a read-only check of the code, prefabs, and teammates' branches. Nothing has been implemented.

**Target loop:** MainMenu → Join → Map → dark cavern level (combat, shield, boost, juice) → win/lose → Map.

**Rules for every phase**
- One phase per session, then report and stop. Commit only after you approve.
- No new packages, no new frameworks, no Light storage, and no code that names a specific enemy type.
- Work on this branch only. Teammates' branches are never edited, only merged in.

---

## 1. Gap Summary (Now → Close-to-Finished Demo)

### From the audit
1. The vision mask blacks out `MapScene`, `MainMenu`'s camera and the Scene view. It has no off switch.
2. `LevelManager` is inactive, so no level, goal, HUD or win/lose ever starts.
3. `SampleScene` uses the plain `Spaceship`, where any wall touch is an instant loss. The cave's lighting lives on that one scene instance, so swapping the ship loses it.
4. The rocks are invisible, and the cave isn't connected to the levels the map loads.
5. Bloom is off, the red damage vignette is hidden by the mask, and the plankton sits behind the cave background.

### New findings from this check (not in the audit)
1. **A teammate already built the level enemies.** `origin/feat/better-enemies` (Bogdan, pushed today) adds `Enemy_Chaser` and puts enemies or spawners in all 5 `Layout_*` prefabs. It edits the same prefabs we need to restyle, so **we merge it first**. A trial merge has one conflict, `SampleScene.unity`.
2. **Four of the 5 layouts have gaps the ship can't fit through.** It is 19.3 units wide. Today you just fly around the outside, but closed cave walls would remove that option:

   | Layout | Tightest gap between obstacles | Problem once cave walls close the sides |
   |---|---|---|
   | `OpenSpace` | 11.7 | Fine if the outer lanes are ≥ 25 wide |
   | `NarrowGap` | 26.0 | Fine, just above the limit |
   | `Zigzag` | **15.6** | **Impossible to finish** if the bars join the walls: the S-turn is too tight |
   | `Pillars` | **11.2** | Dead-end pocket in the middle |
   | `Gauntlet` | **12.0** (pillars before the goal) | Dead-end pocket before the goal |

3. **`PolygonTextureClipper2D` has a bug that would draw every rock in the wrong place.** Unity's `CreateMesh` returns world positions for colliders without a Rigidbody, and the script uses them as local ones. Tested: a collider at (100, 50) gives a mesh centred on (100, 50), which its transform would then offset again.
4. **The darkness would vanish in a Windows build.** The mask shader is only found by name (`Shader.Find`) and nothing references it, so Unity leaves it out of builds. The editor hides this problem.
5. **`cliff_rocks_08` is imported with wrap mode Clamp**, so it would smear instead of tiling. Mipmaps are also off, so it would shimmer.
6. **The default lit sprite material adds the white vision light on top of the blue ship light.** That is why the shield console and ladders don't match the hull. It also makes enemies stand out, which helps, so we leave enemy materials alone.

---

## 2. Open Decisions (Recommended Defaults in Bold)

| # | Decision | Options |
|---|---|---|
| 1 | **Rock look** | **Lightweight lit rock: the `cliff_rocks_08` colour texture on the map teammate's existing `SpriteVisionMaskedLit` shader, no normal map.** · Or use Unity's `Mesh2D-Lit-Default` with the normal map: more depth, but more GPU cost, and it mismatches the hull (finding 6). Can be tried after the slice. |
| 2 | **Finding the goal in the dark** | **Both: a HUD arrow around the ship pointing to the `GoalZone` (hidden once the goal is on screen), and a glowing beacon on `Goal.prefab` that shines through the darkness.** · Or the beacon only (harder; players can get lost, since it only shows within about one screen). |
| 3 | **Which levels become caves** | **All 5 `Layout_*` get rock obstacles and closed cave walls, and the hand-made cave becomes a 6th, `Layout_Cavern`.** · Or only `Layout_Cavern` plus one or two others, for a smaller demo. |
| 4 | **Enemies and teammate branches** | **Merge `feat/better-enemies` at the start of Phase 1 and keep its spawners. Merge your `art/blender-enemies` (Lantern Jelly) at the end of Phase 2 as one extra spawner entry.** · Or place placeholder sample enemies ourselves (duplicates Bogdan's work). |
| 5 | **Rendering targets** | **Bloom on (1.24 / 0.5 / 0.7), Tonemapping and SplitToning off, MSAA 2x, light textures at full resolution, 60 FPS at 1080p.** If it misses 60, light textures drop to 0.5 first. The saved Tonemapping mode is ACES, which would darken an already dark game. |
| 6 | **`JuiceTestScene`** | **Keep it bright: no vision cone there, one plain Global Light 2D.** It stays a clear place to tune juice. Darkness is tested in `SampleScene`. · Or leave the cone on there too. |

**Please agree these with the team before Phase 1:**
- **Map teammate (Dalv):** we edit `SampleScene`, `Spaceship.prefab` (lights and fog) and the mask feature. Nobody else edits `SampleScene` during Phases 1–2.
- **Bogdan:** we merge `feat/better-enemies`, then move obstacles and spawners in his `Layout_*` prefabs.

---

## 3. Phases

### Phase 1: Unblock the full loop

**Goal:** MainMenu → Join → Map → Level → Map works from start to finish, with a visible map, the juice ship, and a level you can win and lose. Levels still look like placeholders.

**Files**

| File | Change |
|---|---|
| (merge) `origin/feat/better-enemies` | Merge first. For the `SampleScene` conflict, keep our version: its only two changes there (activate `LevelManager`, delete an old `Square`) are covered by this plan. |
| `Assets/Rendering/VisionConeSource.cs` (new, ~10 lines) | Goes on the ship's `VisibilityCone`. Keeps a static count of active cones via `OnEnable`/`OnDisable`. |
| `Assets/Rendering/VisionConeMaskFeature.cs` | Runs only for Game cameras, and only if the cone count is above 0. Gets a serialized reference to the mask shader. |
| `Assets/Settings/…_Renderer.asset` | Assign that shader reference. |
| `Assets/Prefabs/Spaceship.prefab` | Apply the 13 light overrides and the 2 fog particle systems from `SampleScene`, then add `VisionConeSource`. |
| `Assets/Scenes/SampleScene.unity` | Swap in `Spaceship_Juice`, re-link `LevelManager.ship` and the camera's `SecondOrderFollower.target`, activate `LevelManager`. Disable the loose cave group (Phase 2 converts it). |
| `LevelBootstrap`, `GoalZone`, `LevelDebugKeys`, `ParallaxLayer2D` | Small null guards: no active run, no `LevelManager`, no main camera. |
| `JuiceTestScene.unity` | Decision 6: disable the cone and ship light on its ship instance, add one Global Light 2D. |
| `MERGE_GUIDE.md` | Correct §6: juice VFX are **not** visible outside the vision cone. |
| Cleanup | Delete `Global Volume Profile 1`, the empty `Global Light 2D`, and `Resources/PerformanceTestRun*.json` (add to `.gitignore`). Point the `Mobile` quality level at the existing pipeline asset. |

**Technical gotchas**
- **Order matters:** apply the light overrides to `Spaceship.prefab` **before** deleting the scene ship. Apply only the two lights and the two particle systems, not the ship's name or position.
- One of the two fog systems is saved inactive. Keep it inactive.
- Still set `_GlobalShadowColor` when the mask is skipped, because the hull shader reads it too.
- Play Mode has domain reload off, so the cone count needs a reset on start, like our other statics.
- The lights must stay on the ship root. Anything under `Interior` is cloned into the hidden physics room.
- `EnemyTestScene` uses the same ship, so it gets the cone too. We check it still works but don't edit it.

**Verify with Unity MCP**
- [ ] Zero compile errors and a clean console in every scene.
- [ ] Screenshots: `MapScene` and `MainMenu` visible, Scene view unmasked, `SampleScene` still dark around the ship.
- [ ] `Spaceship_Juice` lights match the old `SampleScene` values (blue tint, outer radius 48.5 on the cone).
- [ ] No per-frame `FindObjectsByType` in the mask code.
- [ ] `LevelManager`, ship and camera references are all set; 0 missing scripts.

**Manual playtest**
- [ ] MainMenu → Join → Map: the node map is visible and you can pick a node.
- [ ] Level starts, HUD shows, enemies chase you, shooting and shield work.
- [ ] Hit a wall: bounce and HP loss, not an instant loss.
- [ ] F9 (win) returns to the map, F10 (lose) starts a new run.
- [ ] `JuiceTestScene`: bright, and the F11 showcase still plays.

---

### Phase 2: Real rocky cavern levels

**Goal:** Every level the map can load is a closed, dark cave with visible rock, safe passages, enemies, and a goal that players can find.

**Files**

| File | Change |
|---|---|
| `Assets/Scripts/Map/PolygonTextureClipper2D.cs` | Fix the double offset: UVs from the world positions, then convert vertices to local. Don't save the generated mesh into scenes or prefabs. |
| `cliff_rocks_08_baseColor_2k.png.meta` | Wrap mode Repeat, mipmaps on. |
| `Assets/Rendering/Shaders/CaveRock.mat` (new) | `SpriteVisionMaskedLit` + rock texture, with a dark tint. |
| `Assets/Prefabs/Levels/CaveRock.prefab` (new) | `PolygonCollider2D` + `ShadowCaster2D` + mesh + clipper, layer 0. The one building block for walls and obstacles. |
| `Assets/Prefabs/Levels/Obstacle.prefab` | Add `ShadowCaster2D`, so any leftover box also blocks sight. |
| `Assets/Prefabs/Levels/Layout_*.prefab` (all 5) | Replace the red boxes with `CaveRock` shapes, add closed outer walls, re-space (below), and move spawners clear of rock. |
| `Layout_Cavern.prefab`, `Level_Cavern.asset` (new), `RunConfig.asset` | Build from the 5 rock shapes and 2 red lights in `SampleScene`, with a start, goal and spawners. Add to the level list. |
| `Assets/Prefabs/Levels/Goal.prefab` | Beacon: one light on the vision style (opens the dark around it) and one coloured glow. Replace the flat green square with a glow that fits the palette. |
| `ShipHud.cs` / `.uxml` / `.uss`, `JuiceCoordinator.cs` | Goal arrow around the ship, with one on/off checkbox like the other features. |
| `SampleScene.unity` | Delete the old cave group and empty `Square*` objects. Keep `Background`. |
| (merge) `art/blender-enemies` | At the end: add `Enemy_LanternJelly` as a spawner entry in 1–2 layouts. |

**Layout rules**
- Every passage is **≥ 25 units**, and main routes aim for about 30. With a shield arc up, the ship needs about 21.4.
- Levels flow mostly **bottom to top**, and no route doubles back for more than about one screen. The goal arrow points in a straight line, so a maze would make it misleading.
- Starting numbers: `Zigzag` second bar up by about 12 units or more; `Pillars` centre pillar up by about 18; `Gauntlet` side pillars out to about x = ±32. Move each goal up to match. Outer walls leave ≥ 25 beside every obstacle.
- Avoid deep U-shaped pockets: the chaser steers around walls but has no pathfinding and can get stuck.

**Technical gotchas**
- **Don't scale rocks, reshape their points.** Rocks must not have a `Rigidbody2D`.
- Keep the shadow caster on **Cast Shadow** without self-shadow, or the rock faces turn black.
- The beacon's vision light needs red in its colour (use white), because the mask reads only the red channel. Keep its shadows off.
- The texture slot on `SpriteVisionMaskedLit` is greyed out in the Inspector, so the rock texture is assigned by script.
- Start with about 0.06 for UV scale. The current 0.25 repeats every 4 units, which looks like wallpaper on a 55-unit-tall view.
- **Enemies stay swappable:** layouts reference enemies only as prefabs in `EnemySpawner` entries. Lantern Jelly needs spawner `clearance` 2 instead of 0.8.
- `art/blender-enemies` has one small conflict, in `JuiceSandbox.cs`.
- Enemies drop Light orbs that nobody can collect until Teammate 4's system lands. They expire on their own, so we leave them.

**Verify with Unity MCP**
- [ ] **Passage check on all 6 layouts:** a throwaway script walks a 25-unit-wide circle from start to goal. Every layout must have a route.
- [ ] Rock mesh bounds match their colliders, and screenshots show lit rock with no tiling seams.
- [ ] Every solid obstacle has a `ShadowCaster2D`, and spawners don't overlap rock.
- [ ] Each layout loads, spawns enemies and can be completed, with a clean console.
- [ ] The goal arrow points correctly and hides when the goal is visible.

**Manual playtest**
- [ ] Play each layout once. Did you ever get stuck or wedged?
- [ ] Give someone new the controls: can they find the goal without help?
- [ ] Do enemies come out of the dark in a fair way (threat pings help, no instant hits)?
- [ ] Can you tell rock from open water at a glance?

---

### Phase 3: Unify light, Bloom and juice

**Goal:** The cave and the juice look like one game, and it runs smoothly.

**Files**

| File | Change |
|---|---|
| `SampleScene/Global Volume Profile.asset` | Bloom on. Tonemapping and SplitToning stay off. |
| `JuiceCamera.cs`, `ShipHud.cs` / `.uxml` / `.uss` | Draw the red vignette as a full-screen HUD element under the HP bar. `JuiceCamera.Vignette(...)` keeps working, so no callers change. |
| `JuiceAbyss.cs` | In real levels, ambient particles sort from −80 to −76 (above the background at −81, behind rocks and ship). `JuiceTestScene` keeps its current order. |
| `Spaceship.prefab` (Ladders), `ShieldConsole.prefab` | Use `Custom_LightMasked` like the rest of the hull. |
| `ParallaxLayer2D.cs` | Run after `JuiceCamera` (order 1000), so the background uses this frame's shaken camera position. |
| `New Universal Render Pipeline Asset.asset` (and renderer) | MSAA 8x → 2x. Light texture scale only if FPS needs it. |
| `Spaceship.prefab` lights, `CaveRock.mat`, background tint | Final brightness pass with Bloom on. |

**Technical gotchas**
- The HUD draws after Bloom, so the vignette loses its glow. Give it slightly more opacity to compensate.
- The vignette pulse must work during hitstop and slow-mo (unscaled time), as it does now.
- The mask runs before Bloom, so bright effects near a wall may bleed slightly into the dark. Judge it by eye and lower scatter if it distracts.
- The pipeline asset controls MSAA. The value in Quality settings has no effect with URP.
- Bogdan's `DeathPop` circle and our explosion both play when an enemy dies. If it looks doubled, agree with him on turning `DeathPop` off on the prefab.
- Hits and explosions behind walls stay hidden, as the audit recommends.

**Verify with Unity MCP**
- [ ] Screenshots with the vignette at full strength: all four screen edges are red with the mask on.
- [ ] Plankton visible in open water, and not drawn over rocks.
- [ ] Shield console and ladders match the hull brightness.
- [ ] No background jitter during a strong camera shake.
- [ ] Frame times for MSAA 2x/4x and light scale 1/0.5, in the busiest layout with effects running.

**Manual playtest**
- [ ] Get hit: the red edges are clear, and you still see the cave.
- [ ] Shoot, pulse and boost: effects glow without washing out the screen.
- [ ] Is it dark enough to be tense, but light enough to fly?
- [ ] Does the interior stay readable for crew on foot?

---

### Phase 4: End-to-end verification & polish

**Goal:** A build we can hand to someone and play together. Fixes only, no new features.

**Files:** bug fixes found by testing · `MERGE_GUIDE.md` and `GAME_API.md` (cave rocks, vision cone, goal arrow, how to add a level) · Windows build into an untracked folder.

**Technical gotchas**
- **Check the darkness in the build first** (finding 4). Also check that all sounds and glow materials are present.
- A full run is 6 map rows plus the boss. Use F9 in a Development Build to skip through, then play at least 2 levels properly.
- If Bogdan's `feat/gamepad-rebind` has reached `main`, merge it here, not earlier. It conflicts in `ShipCrashDetector` (keep our bounce version) and adds a second rumble system next to our `JuiceRumble`. Agree on one, or they will fight over the motors.
- Merge the latest `main` before the final test, so we test what we'll actually merge.

**Verify with Unity MCP**
- [ ] Automated run: MainMenu → Join → Map → Level → win → Map, then lose → new run. No errors, one `AudioListener`, `Time.timeScale` back to 1.
- [ ] All 6 layouts load once each. Beating the boss ends the run and starts a new one.
- [ ] `JuiceTestScene` (F11 showcase) and `EnemyTestScene` run clean.
- [ ] The Windows build succeeds with no missing shader warnings.

**Manual playtest**
- [ ] In the **build**: full loop with 2+ players, at least one on a gamepad.
- [ ] Win one level, lose one, and beat or skip to the boss.
- [ ] 60 FPS at 1080p in `Gauntlet` with full enemies, on the weakest laptop in the team.
- [ ] Write down the 3 most annoying things. They feed section 4.

---

### Report format after every phase
1. **What was done:** files created or edited, and the key behavior.
2. **What I verified via Unity MCP:** compile, console, screenshots and runtime results, including anything that failed or was skipped.
3. **What you should verify in Play Mode:** 3–5 quick hand tests.

---

## 4. Post-Slice "What Could Be Better Next?" Checklist
Decide after we've played the slice together.

**Cave & darkness**
- [ ] Darkness balance: vision radius, falloff, rock brightness.
- [ ] Glowing plants or crystals that mark the route (could replace the HUD arrow).
- [ ] Hazards: vents, falling rocks, currents, mines.
- [ ] Normal-mapped rock (decision 1), if performance allows. Otherwise delete the unused 18 MB normal map.

**Gameplay**
- [ ] Light as a resource that affects vision radius, once Teammate 4's system is in.
- [ ] Enemy mix and difficulty per map row.
- [ ] A real boss for `The Gauntlet`, which is only a harder layout today.
- [ ] Content for Items and Discard map nodes, which currently do nothing.

**Feel & presentation**
- [ ] Real audio files in `Resources/Juice/Sfx/`, cave ambience, music.
- [ ] Map scene and join screen art that match the deep-sea style.
- [ ] Pause menu, and a short controls hint in the first level.
- [ ] Final enemy art for every enemy type.
