# PROJECT_OVERVIEW.md: what's in the game right now

**Game:** *Lumens in a Dangerous Space*, a local co-op 2D game for 1–4 players who crew one ship (reference for feel:
*Lovers in a Dangerous Spacetime*). Art direction: deep sea, bioluminescent neon, dark caves.
**Snapshot:** 2026-12-17, `feat/map-graphics-and-juice` (`juice-and-shield` + `map-and-graphics` + `better-enemies`, plus the cave levels built on them).
The full loop is playable: main menu → lobby → map → cave levels → boss.

**Related docs:** `FEATURES_README.md` (every feature with a screenshot) · `GAME_API.md` (components, layers, hooks, gotchas, merge notes) ·
`README.md` (how to play, controls).

---

## 1. Tech Stack & Project Structure

| Item | Value |
|---|---|
| Engine | **Unity 6000.6.4f1**, C#, no asmdefs. 115 scripts, about 16,000 lines |
| Rendering | **URP 17.6.0, 2D Renderer**, HDR on. `VisionConeMaskFeature` blacks out what the ship's vision light can't see. MSAA 2x |
| Lighting | `Light2D`: 4 on the ship (vision mask, light, cabin, searchlight), a beacon on each goal. Rocks cast shadows through `ShadowCaster2D` |
| Post-processing | Bloom on in `SampleScene` and `JuiceTestScene`. Tonemapping only in `JuiceTestScene` |
| Physics | Physics2D, gravity (0, −24), fixed timestep 0.02. Custom layers 6–17 |
| Input | Input System 1.20.0, `PlayerControls.inputactions` (gamepads + 4 keyboard layouts) |
| UI | UI Toolkit for the menu, lobby cards, combat HUD, pause menu and scene fade. IMGUI text for the level name and run result |
| Audio | Generated in code (`JuiceSynth`): 30 sounds and two music loops. Real files can be dropped into `Resources/Juice/Sfx/` and `Music/`. No mixer; a limiter prevents clipping |
| Particles / VFX | Particle Systems and pooled sprites built in code. No VFX Graph, no `Animator` |
| Third-party packages | None: no tweening, no Cinemachine |
| Play Mode | Domain reload disabled, so statics must be reset by hand |

```
Assets/
├─ Scripts/
│  ├─ Combat/  Enemy/  Pickups/  Player/  Run/  Utilities/  Editor/
│  ├─ Spaceship/   movement + boost, turrets, consoles, Shield/ShieldModule
│  ├─ Level/       levels, goal, wall bounce, CaveDressing, CaveBiome
│  ├─ Map/         run map, plus ParallaxLayer2D and PolygonTextureClipper2D (level graphics)
│  └─ Juice/       JuiceCoordinator + audio, VFX, camera, time, rumble, HUD, pings, menus, music; Sandbox/
├─ Rendering/      vision mask feature, shaders, materials, cliff rock textures
├─ Prefabs/        Spaceship, ShipTurret, Bullet, Player; Enemies/ Levels/ Pickups/ Projectiles/
│  └─ Juice/       Spaceship_Juice (variant), ShipShield, ShieldConsole, MenuStage, LobbyStage
├─ Resources/      RunConfig; Juice/JuiceRoot + Sfx/ + Music/
├─ UI/             MainMenu/, Juice/ (HUD, lobby, pause menu)
├─ Art/            Juice/ (glow + particle materials), Ship/ (hull overlays), Levels/ (goal beacon)
├─ Data/           Levels/  Biomes/  Map/
├─ Scenes/         MainMenu → PlayerJoinScreen → MapScene ⇄ SampleScene; sandboxes: JuiceTestScene, EnemyTestScene
└─ Settings/  Sprites/
```

---

## 2. Implemented Systems

🟢 works · 🟡 works but basic or unfinished · 🔴 missing or broken

| System | State | Notes |
|---|---|---|
| **Game flow** | | |
| Main menu, keyboard rebinding | 🟢 | The real submarine in a cave behind the title |
| Join lobby | 🟢 | Up to 4 players run around the real ship; one card per diver with their keys |
| Run map | 🟡 | Generation and travel work, fully visible. Items and Discard nodes have no content |
| Level loading, win / lose | 🟢 | The picked map node's layout loads in `SampleScene`; the result goes back to the map |
| Pause menu | 🟢 | Esc / Start: volume, shake, flashes and rumble sliders, Abandon Run, Quit |
| **Crew** | | |
| Platforming, ladders, moving-ship interior | 🟢 | Physics run in a hidden static copy of the interior |
| Consoles | 🟢 | Steering, 4 turrets and a shield station, with icons and cooldown rings |
| **Ship** | | |
| Steering + Hydro-Boost | 🟢 | Interact at the helm: speed burst, 2.5 s cooldown |
| Turrets ×4 | 🟢 | `Bullet` is a real projectile: 10 damage, hits enemies, ignores the hull |
| Rotating shield | 🟢 | Blocks shots, bumps enemies, scrapes off latchers, cushions walls. Hydro-Pulse reflects shots and blasts enemies |
| Ship HP + wall bounce | 🟢 | `Spaceship_Juice` only: 100 HP, 15–25 damage per wall hit. Used in `SampleScene`. The plain `Spaceship` still fails on touch |
| Light resource | 🔴 | Orbs drop, but nothing on the ship collects them yet |
| **Enemies** | | |
| Damage, AI, knockback, latching, spawners, drops | 🟢 | Modular components. Enemy shots have a 0.35 s wind-up |
| Enemies in real levels | 🟡 | `Enemy_Chaser` in all 6 layouts. Shooters, latchers and rammers are only samples in the test scenes |
| **Levels & darkness** | | |
| Layouts | 🟢 | 6 closed caves built from `CaveRock`; the boss level is The Gauntlet (no boss enemy yet) |
| Vision cone and shadows | 🟢 | Only runs while a ship with a `VisionConeSource` is in the scene |
| Cave look | 🟢 | Water backdrop, plants and bubbles; three depth biomes by map row (looks only) |
| **Feedback** | | |
| Combat HUD | 🟢 | Hull HP, interact prompts, win/lose banners |
| Juice | 🟢 | Music, explosions, muzzle flash, trails, thrusters, shake, hitstop, slow-mo, rumble, threat pings, crew colours, ambience, scene fade. One toggle per feature on `JuiceRoot` |
| Beacon objectives | 🟢 | All 6 caves: the exit stays locked until enough beacons are lit |
| Goal guidance | 🟢 | A gold arrow points to the nearest unlit beacon, then a mint one to the open exit |
| Controls hint | 🟢 | Everyone's keys in the first level of a run |

**Still missing:** Light storage on the ship · content for Items and Discard nodes · a boss enemy · hull HP that carries over between levels.

**Already brought over by hand, don't merge:** `feat/gamepad-rebind` (gamepad rebinding) · `feat/level-objectives` (beacons, locked exit).
Both conflict with this work: see the merge notes in `GAME_API.md` §5.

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
| `cliff_rocks_08` (colour) | `Rendering/Textures/` | Yes, cave rocks. Its normal map is unused |
| Hull overlays and cracks, goal beacon | `Art/Ship/`, `Art/Levels/` | Yes |
| Shaders: screen mask, masked sprite, masked particle, cave edge, cave flora | `Rendering/Shaders/` | Yes |
| `Glow_Additive`, `Particle_Alpha` | `Art/Juice/` | Yes, juice VFX |
| VFX textures, shield arc, screen-edge glow, menu art | Built in code | Yes |
| Sounds | Built in code (`JuiceSynth`) | Yes. No audio files in the project |
| Font `RussoOne` (OFL) | `UI/MainMenu/Fonts/` | Yes |
| Enemies and map nodes | Unity circles and squares | Placeholders. Divers, stations, turrets and Light orbs are drawn in code in Play Mode |
| `enemy.jpg`, `images.jpg`, `Tree_Textures/` | `Assets/` | No, leftovers |

---

## 5. Main Constraints
Details and fixes are in `GAME_API.md` §5.
1. The vision mask covers every camera and all world-space effects. Only UI is drawn on top of it.
2. The mask shader must stay assigned on `VisionConeMaskFeature`, or builds lose the darkness.
3. The ship is 19.3 units wide. Keep passages at 25 or more.
4. The cave's lighting lives on `Spaceship.prefab`. Tune it there, not on a scene instance.
5. Only one person should edit `SampleScene` at a time.
6. Performance in the editor at 1080p on one PC: about 150 FPS in a quiet level, 87 in a fight with 8 enemies and 4 turrets firing.
