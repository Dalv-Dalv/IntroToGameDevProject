# PROJECT_OVERVIEW.md: what's in the game right now

**Game:** *Lumens in a Dangerous Space*, a local co-op 2D game for 1–4 players who crew one ship (reference for feel:
*Lovers in a Dangerous Spacetime*). Art direction: deep sea, bioluminescent neon, dark caves.
**Snapshot:** 2026-12-16, branch `feat/map-graphics-and-juice` @ `379a1f2` (`juice-and-shield` + `map-and-graphics`, not yet in `main`).
Read from code and assets; the few runtime claims come from `MAP_AND_JUICE_AUDIT.md`.
The pre-juice baseline of this file (2026-12-09) is in git history.

**Related docs:** `GAME_API.md` (components, layers, hooks, gotchas) · `MAP_AND_INTEGRATION_PLAN.md` (what's next) ·
`MAP_AND_JUICE_AUDIT.md` (merge audit) · `MERGE_GUIDE.md` · `README.md` (controls, partly out of date).

---

## 1. Tech Stack & Project Structure

| Item | Value |
|---|---|
| Engine | **Unity 6000.6.4f1**, C#, no asmdefs. 97 scripts, about 11,500 lines |
| Rendering | **URP 17.6.0, 2D Renderer**, HDR on. `VisionConeMaskFeature` blacks out what the ship's vision light can't see. MSAA 8x, full-resolution light textures |
| Lighting | `Light2D`: 2 on the ship (vision mask + light), 2 red ones in `SampleScene`. Walls cast shadows through `ShadowCaster2D` |
| Post-processing | Bloom and Tonemapping on in `JuiceTestScene`. In `SampleScene`, Bloom, Tonemapping and SplitToning are set up but **off** |
| Physics | Physics2D, gravity (0, −24), fixed timestep 0.02. Custom layers 6–17 |
| Input | Input System 1.20.0, `PlayerControls.inputactions` (gamepads + 4 keyboard layouts) |
| UI | UI Toolkit for the menu, combat HUD and scene fade. IMGUI text for the lobby, level name and run result |
| Audio | Generated in code at startup (`JuiceSynth`, 27 sounds). Real files can be dropped into `Resources/Juice/Sfx/`. No mixer |
| Particles / VFX | Particle Systems and pooled sprites built in code. No VFX Graph, no `Animator` |
| Third-party packages | None: no tweening, no Cinemachine |
| Play Mode | Domain reload disabled, so statics must be reset by hand |

```
Assets/
├─ Scripts/
│  ├─ Combat/  Enemy/  Pickups/  Player/  Level/  Run/  Utilities/  Editor/
│  ├─ Spaceship/   movement + boost, turrets, consoles, Shield/ShieldModule
│  ├─ Map/         run map, plus ParallaxLayer2D and PolygonTextureClipper2D (level graphics)
│  └─ Juice/       JuiceCoordinator + audio, VFX, camera, time, rumble, HUD, pings; Sandbox/
├─ Rendering/      vision mask feature, 3 shaders, 2 materials, cliff rock textures
├─ Prefabs/        Spaceship, ShipTurret, Bullet, Player; Enemies/ Levels/ Pickups/ Projectiles/
│  └─ Juice/       Spaceship_Juice (variant), ShipShield, ShieldConsole
├─ Resources/      RunConfig; Juice/JuiceRoot + Sfx/
├─ UI/             MainMenu/, Juice/ (HUD)
├─ Art/Juice/      glow + particle materials
├─ Scenes/         MainMenu → PlayerJoinScreen → MapScene ⇄ SampleScene; sandboxes: JuiceTestScene, EnemyTestScene
└─ Settings/  Data/  Sprites/
```

---

## 2. Implemented Systems

🟢 works · 🟡 works but basic or unfinished · 🔴 missing or broken

| System | State | Notes |
|---|---|---|
| **Game flow** | | |
| Main menu, keyboard rebinding | 🟢 | Animated backdrop |
| Join lobby | 🟡 | Up to 4 players; text-only UI |
| Run map | 🔴 | Map generation and travel work, but the vision mask currently **renders `MapScene` black**. Items and Discard nodes have no content |
| Level loading, win / lose | 🔴 | `LevelBootstrap` and `LevelManager` work, but `LevelManager` is **saved inactive in `SampleScene`**, so levels don't start |
| Pause menu | 🔴 | None |
| **Crew** | | |
| Platforming, ladders, moving-ship interior | 🟢 | Physics run in a hidden static copy of the interior |
| Consoles | 🟢 | Steering + 4 turrets; `Spaceship_Juice` adds a shield console |
| **Ship** | | |
| Steering + Hydro-Boost | 🟢 | Interact at the helm: speed burst, 2.5 s cooldown |
| Turrets ×4 | 🟢 | `Bullet` is a real projectile: 10 damage, hits enemies, ignores the hull |
| Rotating shield | 🟢 | Blocks shots, bumps enemies, scrapes off latchers, cushions walls. Hydro-Pulse reflects shots and blasts enemies |
| Ship HP + wall bounce | 🟢 | `Spaceship_Juice` only: 100 HP, 15–25 damage per wall hit. The plain `Spaceship`, still used in `SampleScene`, fails on touch |
| Light resource | 🔴 | Orbs drop, but nothing on the ship collects them yet |
| **Enemies** | | |
| Damage, AI, knockback, latching, spawners, drops | 🟢 | Modular components. Enemy shots have a 0.35 s wind-up |
| Enemies in real levels | 🔴 | No layout has any on this branch. Only sample enemies exist |
| **Levels & darkness** | | |
| Layouts | 🟡 | 5 `Layout_*` prefabs (one is the "boss"), made of red boxes |
| Vision cone and shadows | 🟡 | Works around the ship, but the mask also blacks out scenes without a ship |
| Cave art in `SampleScene` | 🟡 | Background and parallax work. The 5 rocks have colliders and shadows but **aren't drawn**, and it isn't a playable level |
| **Feedback** | | |
| Combat HUD | 🟢 | Hull HP, interact prompts, win/lose banners |
| Juice | 🟢 | Explosions, muzzle flash, trails, thrusters, shake, hitstop, slow-mo, rumble, threat pings, crew colours, ambience, scene fade. One toggle per feature on `JuiceRoot` |
| Goal guidance | 🔴 | Nothing points to the goal, which matters now that levels are dark |

**The shortest path to playable** is Phase 1 of `MAP_AND_INTEGRATION_PLAN.md`: mask off switch, juice ship in `SampleScene`, `LevelManager` on.

**Teammate work not on this branch yet:** `feat/better-enemies` (chaser enemy, enemies in all 5 layouts) ·
`art/blender-enemies` (Lantern Jelly) · `feat/gamepad-rebind` (gamepad rebinding, another rumble system).

---

## 3. Architecture in Short
- **Composition:** small components on prefabs. `Damageable` is the one health script for enemies, ship and props.
- **Events:** instance events for things on the same object, static `Any…` events for everything else (list in `GAME_API.md` §6).
- **Juice is one-way:** gameplay scripts raise events and `JuiceCoordinator` turns them into effects. Gameplay never calls juice.
  It spawns itself and adds its components at runtime, so scenes and prefabs stay clean.
- **Ship variant:** `Spaceship_Juice` inherits from `Spaceship.prefab`, so changes to the base ship flow in.
- **Run state** is static (`RunManager`, `PlayerRoster`) and survives scene loads.
- **No** event bus, dependency injection or object pooling for gameplay. Only VFX and audio voices are pooled.

---

## 4. Assets Inventory

| Asset | Where | Used? |
|---|---|---|
| `ShipTransparent`, `Ladders` | `Sprites/` | Yes, on `Spaceship.prefab`. `Ship` and `ShipHeight` are unused |
| `cliff_rocks_07` (colour) | `Rendering/Textures/` | Yes, cave background |
| `cliff_rocks_08` (colour + normal, 40 MB) | `Rendering/Textures/` | **No**, meant for the rocks |
| Shaders: screen mask, masked sprite, masked particle | `Rendering/Shaders/` | Yes |
| `Glow_Additive`, `Particle_Alpha` | `Art/Juice/` | Yes, juice VFX |
| VFX textures, shield arc, screen-edge glow, menu art | Built in code | Yes |
| Sounds | Built in code (`JuiceSynth`) | Yes. No audio files in the project |
| Font `RussoOne` (OFL) | `UI/MainMenu/Fonts/` | Yes |
| Enemies, players, pickups, obstacles, goal, map nodes | Unity circles and squares | Placeholders |
| `enemy.jpg`, `images.jpg`, `Tree_Textures/` | `Assets/` | No, leftovers |

---

## 5. Main Constraints
Details and fixes are in `GAME_API.md` §5.
1. The vision mask covers every camera and all world-space effects. Only UI is drawn on top of it.
2. The mask shader is found only by name, so it's likely missing from builds (not tested).
3. The ship is 19.3 units wide. Keep passages at 25 or more.
4. The cave's lighting is stored on the ship instance in `SampleScene`, not in the prefab.
5. Only one person should edit `SampleScene` at a time.
6. Performance with the vision cone, MSAA 8x and Bloom has not been measured.
