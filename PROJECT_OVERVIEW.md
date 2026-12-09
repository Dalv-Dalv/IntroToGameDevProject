# PROJECT_OVERVIEW.md: Baseline before the "juice" pass

**Game:** *Lumens in a Dangerous Space*, a local co-op 2D game for 1–4 players who crew one spaceship (reference for feel:
*Lovers in a Dangerous Spacetime*).
**Snapshot:** 2026-12-09, branch `enemy/base-system` @ `9153a23`. Everything below was read from the code and asset
files. Nothing was play-tested for this document.
**Related docs:** `README.md` (controls, partly out of date), `GAME_API.md` (component and inspector reference, layers,
gotchas), `.plans/` (enemy-system plans, gitignored and local only).

---

## 1. Tech Stack & Project Structure

### Engine & core settings
| Item | Value |
|---|---|
| Engine | **Unity 6000.6.4f1** (Unity 6), C# (`Assembly-CSharp`, no asmdefs) |
| Render pipeline | **URP 17.6.0** with the **2D Renderer** (`Renderer2DData`), HDR on, SRP Batcher on |
| Physics | Built-in **Physics2D**, gravity (0, −24), fixed timestep 0.02 |
| Input | **Input System 1.20.0**, one `PlayerControls.inputactions` asset (map `Gameplay`: Move, Jump, Interact, Back; schemes Gamepad + KeyboardP1–P4) |
| UI | **UI Toolkit** for the main menu (`UIDocument`, UXML/USS/TSS). **IMGUI `OnGUI`** for all other on-screen text (`DebugText.Draw`). No uGUI canvases, no TextMesh Pro in use. |
| Play Mode | **Domain reload disabled** (Enter Play Mode Options = 1), so static fields survive between Play sessions |

### Packages relevant to juice
| Area | Installed? | Notes |
|---|---|---|
| Tweening (DOTween, LeanTween, PrimeTween…) | ❌ | None. All motion is hand-written (`SecondOrderDynamics`, `Lerp`/`SmoothStep`, `Mathf.Sin`). |
| Camera (Cinemachine) | ❌ | Custom `SecondOrderFollower` on the camera. |
| Particles | ✅ module (`com.unity.modules.particlesystem`) | **Not used anywhere**: 0 `ParticleSystem` components in scenes or prefabs. No VFX Graph. |
| 2D animation | ✅ via `com.unity.feature.2d` (2d.animation, aseprite, psdimporter, spriteshape, tilemap, pixel-perfect) | **Not used**: 0 `Animator`, 0 `.anim`, 0 `.controller` files. |
| Audio | ✅ module only | **Not used**: 0 `AudioSource`, 0 clips, 0 mixers. |
| Post-processing | ✅ URP Volumes | `SampleScene` has a Global Volume with **Bloom** (threshold 1.24, intensity 0.5, scatter 0.7) and **Tonemapping**. Post-processing is enabled only on the `SampleScene` camera. |
| 2D Lights (`Light2D`) | ✅ (URP 2D) | **None in any scene.** |
| Shaders / Shader Graph | ✅ (URP) | **No custom shaders or Shader Graphs.** Sprites use the default sprite material. |
| Haptics | ✅ (Input System `IDualMotorRumble`) | **Not used**: no rumble code. |
| Trails / LineRenderer | ✅ | **Not used.** |

### Folder map
```
Assets/
├─ Scripts/
│  ├─ Combat/      Damage core: Damageable, DamageInfo/Type, DamageFlash, ContactDamage, Projectile, ProjectileLauncher, LevelGate
│  ├─ Enemy/       EnemyBrain (Idle/Patrol/Engaged), EnemyMover, EnemyKnockback, HullAttacher, EnemySpawner
│  │  ├─ Behaviors/  ApproachBehavior, LatchBehavior (plug-ins for EnemyBrain)
│  │  └─ Debug/      Test-only stubs (DebugDamager, DebugShipDriver, DebugShooterBehavior, …), EnemyTestScene only
│  ├─ Pickups/     Pickup, DropOnDeath, IResourceReceiver, ResourceType
│  ├─ Spaceship/   SpaceshipModule (base), MovementModule, WeaponFire, SpaceshipController (console), PlayerAndSpaceshipSync
│  ├─ Player/      PlayerMovement, PlayerInteract, PlayerJoinManager, JoinScreenController, KeyboardBindingPreferences
│  ├─ Level/       LevelManager, LevelBootstrap, GoalZone, ShipCrashDetector, LevelConfig/Layout, LevelDebugKeys
│  ├─ Run/         RunManager (static), RunState, RunConfig, PlayerRoster, RunResultScreen, DevBootstrap, SceneNames
│  ├─ Map/         MapGenerator, MapView, MapNodeView, MapCursor, MapCamera, MapEdge, MapSprites, …
│  ├─ Utilities/   SecondOrderDynamics (V2/V3), DynamicsParams, SecondOrderFollower, SquashAndStretch, DebugText, DetachOnAwake
│  └─ Editor/      DynamicsParamsDrawer (step-response graph in the Inspector)
├─ UI/MainMenu/    MainMenuController.cs, SpaceBackdrop.cs, MainMenu.uxml/.uss/.tss, Fonts/RussoOne-Regular.ttf
├─ Prefabs/        Spaceship, ShipTurret, Bullet, Player, MapPlayer
│  ├─ Enemies/     Enemy_Basic (+ Samples/: Rammer, Shooter, Latcher; demo only)
│  ├─ Levels/      Layout_{OpenSpace, NarrowGap, Zigzag, Pillars, Gauntlet}, Obstacle, Goal
│  ├─ Pickups/     Pickup_Light
│  └─ Projectiles/ EnemyProjectile_Basic
├─ Data/           Levels/Level_*.asset (LevelConfig), Map/NodeTypeVisuals.asset
├─ Resources/      RunConfig.asset
├─ Scenes/         MainMenu → PlayerJoinScreen → MapScene ⇄ SampleScene (gameplay); EnemyTestScene (sandbox, not in build)
├─ Settings/       URP asset + 2D renderer, Windows build profile
├─ Sprites/        Ship.png, ShipTransparent.png, ShipHeight.png, Ladders.png
└─ (root)          PlayerControls.inputactions, Player.mat, Ground.mat, NoFriction.physicsMaterial2D, enemy.jpg, images.jpg, Tree_Textures/
```
Total gameplay code: about 4,100 lines across 76 C# files.

---

## 2. Implemented Gameplay Systems & Mechanics

Legend: 🟢 working and fairly complete · 🟡 working but barebones or placeholder · 🔴 stub, broken, or not wired into real gameplay.

### Game loop & flow
| System | State | Notes |
|---|---|---|
| Main menu (Play / Controls / Quit) | 🟢 | UI Toolkit, animated procedural backdrop, keyboard rebinding for 4 layouts (saved to PlayerPrefs). |
| Player join lobby | 🟡 | Drop-in join (gamepad Start, or one of 4 keyboard join keys), up to 4 players. The UI is **IMGUI text only**. |
| Roguelite run (branching map) | 🟡 | Seeded `MapGenerator` (7 rows, Level/Items/Discard/Boss nodes). Map view uses runtime-generated circle/square sprites. **Items and Discard nodes have no content** and are marked visited instantly. |
| Level loading | 🟢 | `LevelBootstrap` spawns the chosen layout prefab and places the ship. 4 levels + 1 boss layout ("The Gauntlet", which is only a harder layout with no boss). |
| Win / lose | 🟡 | Win: ship enters `GoalZone`. Lose: ship touches a solid Default-layer obstacle (`ShipCrashDetector`), or ship HP reaches 0 (only in EnemyTestScene). Result = ship frozen + IMGUI text "LEVEL COMPLETE" / "SHIP DESTROYED", then a hard scene cut after 2 s. A failed run immediately starts a new one. |
| HUD | 🔴 | **None.** No ship HP bar, no resource counter, no station indicators, no player labels. (Only the debug Light counter in EnemyTestScene.) |
| Pause menu | 🔴 | None. |

### Crew (on-foot) mechanics
| System | State | Notes |
|---|---|---|
| Platforming inside the ship | 🟢 | `PlayerMovement`: second-order velocity smoothing, coyote time, jump buffer, ladders (snap to center), one-way platforms with drop-through. |
| Moving-ship interior physics | 🟢 | `PlayerAndSpaceshipSync`: players simulate in a hidden static copy of the interior (Y = −500·n). A Kinematic visual player is parented to the moving ship and synced in `LateUpdate`. |
| Stations / consoles | 🟢 | `PlayerInteract` + `SpaceshipController`: Interact occupies the nearest free console, Back releases it, walking away auto-releases. 5 consoles on the ship: 1 steering + 4 turrets. |
| Visual squash & stretch | 🟡 | `SquashAndStretch` on the player `Visuals` child, driven by velocity deltas. |

### Ship mechanics
| System | State | Notes |
|---|---|---|
| Steering | 🟡 | `MovementModule`: 8-directional force on the ship `Rigidbody2D` (rotation frozen). No boost, no rotation, no thrust visuals. |
| Turrets ×4 | 🔴/🟡 | `WeaponFire`: aims within a clamped arc and fires `Bullet.prefab` while Interact is held (cooldown 0.1 s). **`Bullet.prefab` has no script**: it deals no damage, has no lifetime (bullets are never destroyed), and is a solid Dynamic body on the **Default (crash) layer** spawned inside the hull, so it may crash the ship or push it. Not play-tested (see `GAME_API.md` §5 #1–2). |
| Shields | 🔴 | Not implemented. |
| Ship health | 🔴 | `Spaceship.prefab` has **no `Damageable`**. Enemy damage only works on the EnemyTestScene ship, through scene-only overrides. |
| Light resource | 🔴 | `Pickup_Light` drops exist, but the ship has no `IResourceReceiver`, so pickups can't be collected in real levels (only by the debug receiver in EnemyTestScene). |

### Enemies & combat (newest, most modular code)
| System | State | Notes |
|---|---|---|
| Universal damage (`Damageable`, `DamageInfo`, `DamageType` flags) | 🟢 | Typed filtering, invulnerability frames, heal/kill, C# events. |
| Enemy AI (`EnemyBrain` + `EnemyMover` + `EnemyBehavior` plug-ins) | 🟢 | Idle → Patrol → Engaged with line of sight. Behaviors: Approach, Latch, and the debug Shooter. |
| Contact damage, projectiles, hull latching | 🟢 | `ContactDamage`, `Projectile` + `ProjectileLauncher`, `HullAttacher` (stacks around the hull, optional shake-off). |
| Knockback | 🟢 | `EnemyKnockback`: impulse away from the hit source + steering pause. |
| Drops & magnet pickups | 🟢 | `DropOnDeath` scatter, `Pickup` drift → magnet → collect, blinks before expiring. |
| Spawning | 🟢 | `EnemySpawner` (area or ring around the ship, weighted entries, max alive). |
| Enemies in real levels | 🔴 | **No level layout contains enemies or spawners yet.** All enemy content lives in `EnemyTestScene`. Sample enemies are demo prefabs, not final enemy types. |

### Hazards & levels
| System | State | Notes |
|---|---|---|
| Obstacles | 🟡 | Red placeholder squares (solid, Default layer); touching one fails the level instantly. |
| Goal | 🟡 | Green trigger square. |

---

## 3. Current Feedback & "Juice" Audit

### What already exists
| Feedback | Where | Details |
|---|---|---|
| **Hit flash** | `Combat/DamageFlash.cs` | Tints all child sprites white for 0.1 s on `OnDamaged`, light blue on `OnDamageBlocked`. Used on `Enemy_Basic` (and variants) and the EnemyTestScene ship. |
| **Enemy knockback** | `Enemy/EnemyKnockback.cs` | Impulse 7 + 0.3 s steering pause on each hit. |
| **Player squash & stretch** | `Utilities/SquashAndStretch.cs` | Velocity-delta deformation with springy second-order settle (on `Player.prefab` → `Visuals`). |
| **Smooth, springy camera follow** | `Utilities/SecondOrderFollower.cs` | Main camera follows the ship with second-order dynamics (f 3, z 0.6). Slight lag and settle, no overshoot. |
| **Smoothed player movement** | `Player/PlayerMovement.cs` | Second-order velocity smoothing gives acceleration and deceleration feel. |
| **Pickup blink + magnet pull** | `Pickups/Pickup.cs` | Blinks during its last 3 s, accelerates toward the hull. |
| **Drop scatter** | `Pickups/DropOnDeath.cs` | Orbs burst outward from a dead enemy. |
| **Map node pulse** | `Map/MapNodeView.cs` | Available nodes breathe (±6 %), the selected node pulses (×1.3 ±5 %). |
| **Map token move** | `Map/MapView.cs:62` | SmoothStep lerp of the ship token to the chosen node (0.5 s). |
| **Map camera** | `Map/MapCamera.cs` | SmoothDamp vertical pan. |
| **Menu micro-interactions** | `UI/MainMenu/MainMenu.uss` | 0.12 s transitions on focus (10 px slide, color, border). |
| **Animated menu backdrop** | `UI/MainMenu/SpaceBackdrop.cs` | Parallax drifting and twinkling stars, planet, bobbing ship with flickering exhaust (procedural `Painter2D`, unscaled time). |
| **Bloom** | `Scenes/SampleScene/Global Volume Profile.asset` | Bloom + tonemapping on the gameplay camera. Threshold 1.24, so only HDR-bright colors bloom, and no sprite currently uses HDR colors. **The bloom is effectively unused.** |
| **Result / level-name text** | `LevelManager`, `LevelBootstrap`, `RunResultScreen` | Static IMGUI text, no animation. |

### What does not exist
- **Audio:** no SFX, no music, no AudioSources, no clips, no mixer. `AudioListener` exists only in `SampleScene` and `EnemyTestScene`.
- **Particles / VFX:** none.
- **Camera shake / zoom / punch:** none. The gameplay ortho size is fixed at 27.49.
- **Hitstop / slow-motion:** none; `Time.timeScale` is never touched.
- **Controller rumble:** none.
- **Sprite animation:** none (no Animators). Everything is a static sprite plus code-driven scale or color.
- **Screen transitions:** every scene change is a hard `SceneManager.LoadScene` cut.
- **In-game UI animation, HUD, damage numbers, indicators:** none.

### Key actions and events with no or minimal feedback
| Event | Current feedback | Rating |
|---|---|---|
| Turret fires (`WeaponFire`) | A plain white circle spawns. No muzzle flash, recoil, sound, or turret kick. | ❌ None |
| Ship bullet hits something | Nothing (Bullet has no logic). | ❌ None |
| Enemy projectile fired / hits ship | Pink circle appears, disappears on impact. Ship flashes only in EnemyTestScene. | ❌ Minimal |
| Enemy takes damage | White flash 0.1 s + knockback. | 🟡 Basic |
| Enemy dies | Instantly destroyed; orbs scatter. No explosion, flash, sound, or shake. | ❌ Minimal |
| Ship takes damage | Red tint flash (test scene only). No shake, sound, sparks, or HP UI. | ❌ Minimal |
| Ship crashes / level failed | Ship freezes in place + "SHIP DESTROYED" text. No explosion. | ❌ Minimal |
| Level complete (goal reached) | Ship freezes + "LEVEL COMPLETE" text. | ❌ Minimal |
| Ship thrusting / steering | Camera lag only. No exhaust, engine sound, or tilt. | ❌ None |
| Player occupies / leaves a console | Player X snaps to the stand point. No highlight, prompt, sound, or console light. | ❌ None |
| Console in range (can interact) | Nothing. No prompt or outline. | ❌ None |
| Player jumps / lands / climbs | Squash & stretch from velocity deltas only. No dust, sound, or landing impact. | 🟡 Basic |
| Enemy spawns | Pops into existence. | ❌ None |
| Enemy detects ship (→ Engaged) | Nothing (an `OnStateChanged` event exists). | ❌ None |
| Enemy wind-up before shooting or ramming | Nothing (no telegraph). | ❌ None |
| Enemy latches onto / detaches from the hull | Nothing (`OnAttached`/`OnDetached` events exist). | ❌ None |
| Pickup collected | Orb vanishes. No sparkle, sound, or counter pop. | ❌ None |
| Player joins | IMGUI text line added. | ❌ Minimal |
| Map node pick | Node pulse + token lerp. | 🟡 Basic |
| Menu navigation | USS transitions. | 🟡 Basic |
| Low health / danger state | Doesn't exist. | ❌ None |

---

## 4. Code Architecture & "Juice Hooks"

### How systems communicate today
- **Plain C# events on components** (`public event Action<…>`). This is the convention in the Combat/Enemy/Pickups code
  (`Damageable`, `ContactDamage`, `Projectile`, `ProjectileLauncher`, `EnemyBrain`, `HullAttacher`, `EnemySpawner`).
  Listeners subscribe in `OnEnable` and unsubscribe in `OnDisable` (see `DamageFlash`, `EnemyKnockback`, `DropOnDeath`).
- **Singletons / statics:** `LevelManager.Instance`, static `RunManager` (with `event Action StateChanged`), static
  `PlayerRoster`, static `LevelGate` helper (`IsPlaying`, `Ship`).
- **Direct method calls:** ship and player code (`PlayerInteract` → `SpaceshipController` → `SpaceshipModule.SetMoveInput/SetInteractInput`,
  `GoalZone`/`ShipCrashDetector` → `LevelManager.Complete()/Fail()`). **These scripts expose no events.**
- **Polling:** many systems check `LevelGate.IsPlaying` every FixedUpdate instead of reacting to a level-end event.
- **One public delegate field:** `PlayerJoinManager.OnPlayerJoined` (an `Action` field, not an `event`).
- **No event bus.** `.plans/AGENT.md` explicitly bans event buses, DI, `EnemyManager` singletons, and pooling **for the enemy workstream**.

### Hook map: where each gameplay moment happens
| Moment | File:line | Existing event to subscribe to | Notes |
|---|---|---|---|
| **Any damage taken** (enemy, ship, destructible) | `Combat/Damageable.cs:38` `DealDamage` | ✅ `OnDamaged(DamageInfo)`, `OnHealthChanged(cur,max)` | `DamageInfo` carries `amount`, `type`, `sourcePos`, `source`, which is enough for directional sparks, shake strength, and damage numbers. Best single hook in the project. |
| **Hit blocked** (immune / i-frames) | `Combat/Damageable.cs:38` | ✅ `OnDamageBlocked(DamageInfo)` | "Tink" / shield-spark moment. |
| **Death** (enemy, ship) | `Combat/Damageable.cs:68` `Die` | ✅ `OnDied` | GameObject is `Destroy`ed **right after** the event (if `destroyOnDeath`). VFX must be spawned as separate objects. |
| **Contact hit** (rammer, latcher) | `Combat/ContactDamage.cs:47` `TryHit` → `:59` | ✅ `OnHit(IDamageable, DamageInfo)` | |
| **Projectile fired** (enemy / generic) | `Combat/ProjectileLauncher.cs:33` `TryFire` | ✅ `OnFired(Projectile)` | Muzzle flash, recoil, and shot SFX go here. |
| **Projectile impact** | `Combat/Projectile.cs:86` `Impact` | ✅ `OnImpact(Projectile, Collider2D)` | Not raised on lifetime expiry. |
| **Ship turret fires** | `Spaceship/WeaponFire.cs:27` (inside `Update`) | ❌ none | Raw `Instantiate` + `AddForce`. Needs an event, or a switch to `ProjectileLauncher`. |
| **Ship thrust / steering input** | `Spaceship/MovementModule.cs:14` `FixedUpdate` | ❌ none | `currentMoveInput` (protected) is the thrust vector. Exhaust, engine audio, and camera lean would read it. |
| **Console occupied / released** | `Spaceship/SpaceshipController.cs:43` `TryOccupy`, `:60` `Release` | ⚠️ `protected virtual OnOperatorEntered/Exited` | Override points, but no public events. Also `Player/PlayerInteract.cs:66` and `:96`. |
| **Module input received** | `Spaceship/SpaceshipModule.cs` `SetMoveInput` / `SetInteractInput` | ❌ none | |
| **Player jump** | `Player/PlayerMovement.cs:189` `ExecuteJump` | ❌ none | |
| **Player land** | `Player/PlayerMovement.cs:70` (`isGrounded` computed in `FixedUpdate`) | ❌ none | No landing transition is detected. Would need a grounded-edge check. |
| **Ladder grab / drop-through** | `Player/PlayerMovement.cs:171`, `:159` | ❌ none | |
| **Player joined** | `Player/PlayerJoinManager.cs:48` | ⚠️ `OnPlayerJoined` (field) | |
| **Level start** | `Level/LevelBootstrap.cs` `Awake` / `Level/LevelManager.cs` `Awake` | ❌ none | Intro slam / camera zoom-in. |
| **Level won / lost** | `Level/LevelManager.cs:36` `End` (via `Complete():28`, `Fail():32`) | ❌ none (poll `State`) | Ship is frozen (`simulated = false`). The scene changes after `resultDelay` (realtime). A `OnStateChanged` event would be the natural addition. |
| **Ship crash** | `Level/ShipCrashDetector.cs:7` `OnCollisionEnter2D` | ❌ none | Has the `Collision2D` (contact point, impulse) for an impact effect. |
| **Goal reached** | `Level/GoalZone.cs:9` | ❌ none | |
| **Enemy spawned** | `Enemy/EnemySpawner.cs:94–97` | ✅ `OnSpawned(GameObject)` | Spawn portal / warp-in. |
| **Enemy aggro change** | `Enemy/EnemyBrain.cs:125` | ✅ `OnStateChanged(from, to)` | "!" alert, sound sting. |
| **Enemy latched / detached** | `Enemy/HullAttacher.cs:79`, `:99` | ✅ `OnAttached`, `OnDetached` | Clang + small ship shake. |
| **Drops spawned** | `Pickups/DropOnDeath.cs:43` `SpawnDrops` | ❌ (rides on `Damageable.OnDied`) | |
| **Pickup collected** | `Pickups/Pickup.cs:94` `TryCollect` | ❌ none | Destroys itself on full collect. Needs an event (or the future `IResourceReceiver` can emit one). |
| **Map cursor move / confirm** | `Map/MapCursor.cs:22`, `:29`, `Map/MapView.cs:62` | ❌ (only `RunManager.StateChanged`) | |
| **Scene transitions** | `Run/RunManager.cs:32,49,64`, `UI/MainMenu/MainMenuController.cs:115` | ❌ | All direct `SceneManager.LoadScene`. One choke point (`RunManager`) for a fade / wipe. |

### Architecture traits that help juice work
- `Damageable` is universal, so one feedback component (like `DamageFlash`) works on enemies, the ship, and props.
- Composition-first enemies: juice can be added as **separate listener components** on prefabs without editing core AI.
- Second-order dynamics (`V2/V3SecondOrderDynamics` + `DynamicsParams` with an Inspector graph) is a ready-made spring
  library for wobble, recoil, UI pops, and camera kick.
- Gameplay timing mostly uses scaled time, and `LevelManager` uses `WaitForSecondsRealtime`, so time-scale effects are
  feasible (with the caveats below).

---

## 5. Existing Assets Inventory

### Visual
| Asset | Path | Used? |
|---|---|---|
| Ship interior art (1920×1920 PNG) | `Sprites/Ship.png`, `Sprites/ShipTransparent.png`, `Sprites/ShipHeight.png` | `ShipTransparent` + one other sprite used on `Spaceship.prefab` |
| Ladders (1920×1920 PNG) | `Sprites/Ladders.png` | Used on `Spaceship.prefab` |
| `images.jpg` (414×740) | `Assets/images.jpg` | Referenced by one sprite in `SampleScene` |
| `enemy.jpg` (2048×2078) | `Assets/enemy.jpg` | **Unused** (likely concept or reference art) |
| Tree textures (64×1024, diffuse/normal/shadow/translucency) | `Assets/Tree_Textures/` | **Unused** (looks like leftover import) |
| Unity default 2D shapes (Circle, Square) | package sprites | Used for **player, enemies, bullets, enemy projectiles, pickups, obstacles, goal, turrets**. Most of the game is tinted placeholder shapes. |
| Runtime-generated sprites | `Map/MapSprites.cs` | Map nodes, edges, and token (circle and square textures made in code) |
| Procedural menu art | `UI/MainMenu/SpaceBackdrop.cs` | Stars, planet, and ship drawn with `Painter2D` |
| Materials | `Player.mat`, `Ground.mat`, `NoFriction.physicsMaterial2D` | Basic, no custom shaders |
| Font | `UI/MainMenu/Fonts/RussoOne-Regular.ttf` (OFL) | Main menu only. In-game text uses the IMGUI default font. |
| Node icons / tints | `Data/Map/NodeTypeVisuals.asset` | Map |
| Post-processing | `Scenes/SampleScene/Global Volume Profile.asset` (Bloom + Tonemapping), `DefaultVolumeProfile.asset` | Gameplay scene only |
| Animations / Animator controllers | none | — |
| Shaders / Shader Graphs / VFX | none | — |

**Color language currently used:** enemies are tinted variants of a circle (Rammer red, etc.), enemy projectiles pink
`(1, 0.3, 0.75)`, Light orbs yellow `(1, 0.92, 0.4)`, obstacles red, goal green, hit flash white, blocked-hit flash light blue.
The menu palette is purple/indigo with gold accents (`#ffcf5a`).

### Audio
**None.** No `.wav/.mp3/.ogg` files, no AudioMixer, no music.

---

## 6. Technical Constraints & Prep Needed

| # | Bottleneck | Why it matters for juice | Suggested prep |
|---|---|---|---|
| 1 | **No audio infrastructure at all** (no sources, clips, mixer, or manager; `AudioListener` only in 2 of 5 scenes) | Every SFX and music hook has nothing to call. Menu, map, and join scenes can't play sound without a listener. | Add a persistent audio service (survives scene loads, owns the listener and mixer groups, has one-shot + pitch/volume variation, and resets statics for disabled domain reload). |
| 2 | **Camera position is written directly by `SecondOrderFollower`** on the Main Camera every `LateUpdate` | Shake or kick offsets written to the same transform get overwritten. | Split it into a follow rig (parent) + a shake/offset child that holds the Camera, or add an additive offset stage after the follow. |
| 3 | **`SecondOrderFollower` divides by `Time.deltaTime`** (`(targetPos − prev) / Time.deltaTime`) | With `Time.timeScale = 0` (hard hitstop), `deltaTime = 0` gives 0/0 = **NaN**, which propagates into the camera position. | Guard `dt <= 0`, or run the camera on unscaled time. |
| 4 | **No global time controller**; `Time.timeScale` is never used | Hitstop, slow-mo on death or win, and pause all need one owner, or competing scripts will fight over `timeScale`. | A small time service (stacked requests, restores after, uses unscaled timers). Decide per system: `DamageFlash` uses `Time.time` (its flash will hold during hitstop), `Pickup` blink uses `age` (freezes), the menu backdrop uses unscaled time. |
| 5 | **Fixed camera size** (ortho 27.49 in gameplay, set in the scene) | Zoom punch or dynamic framing needs a component that owns `orthographicSize`. | Part of the camera rig from #2. |
| 6 | **No pooling**: everything uses `Instantiate`/`Destroy` (enemy shots, drops, spawns, turret bullets). `.plans/AGENT.md` explicitly **forbids pooling** in the enemy workstream. | Particle bursts on every hit, death, and shot at 4 turrets × 10 shots/s will churn GC. | Agree with the team on a pooling exception for **VFX/SFX only** (or use `ParticleSystem` instances that stay alive and are re-`Emit`ted). |
| 7 | **`Bullet.prefab` is broken as a weapon** (no script, never destroyed, solid on the crash layer, spawns inside the hull) | Ship shooting, the core "feel" verb, has no hit moment to juice and may crash or push the ship. | Rebuild ship shots on `Projectile` + `ProjectileLauncher` (layer 15 ShipProjectile, `hitLayers` = Enemy). This gives `OnFired`/`OnImpact` for free. |
| 8 | **Ship has no `Damageable` in real levels**, and no Light receiver | Ship-hit shake, sparks, alarms, low-HP state, and pickup-collect feedback can't fire outside the test scene. | Add `Damageable` + `FailLevelOnDeath` + `DamageFlash` + an `IResourceReceiver` to `Spaceship.prefab` (teammate-owned, so coordinate). |
| 9 | **Ship, player, and level scripts expose no events** (`WeaponFire`, `MovementModule`, `SpaceshipController`, `PlayerMovement`, `PlayerInteract`, `LevelManager`, `GoalZone`, `ShipCrashDetector`, `Pickup`) | Juice components would need to poll, or edits would be needed in many files. | Add small `event Action` hooks (matching the Combat code convention): `OnFired`, `OnThrust`, `OnOccupied/OnReleased`, `OnJump/OnLand`, `LevelManager.OnStateChanged`, `OnCrash(Collision2D)`, `Pickup.OnCollected`. |
| 10 | **Objects die instantly** (`Damageable.Die` → `Destroy` same frame; `Pickup` destroys on collect; `Projectile` on impact) | Death and collect effects can't play on the object itself. | Spawn detached VFX at the position in the event handler, or add an optional "death delay / dissolve" step. |
| 11 | **Two-world player setup** (physics proxies at Y = −500·n, visual players on the ship) | Any player VFX or sound attached to the **proxy** is invisible, far off-screen, and outside the audio range. Spatial audio positions must use the visual player. | Attach player juice to the visual player (or its `Visuals` child), never to the proxy. `PlayerMovement` runs on the proxy, so events from it must be re-emitted at the visual position. |
| 12 | **Level end freezes the ship** (`simulated = false`, `LevelGate.IsPlaying` false) and everything halts | Win/lose sequences (explosion, slow-mo, camera push) must not depend on physics or `IsPlaying`-gated scripts. | Drive end sequences from unscaled time and a `LevelManager` event. |
| 13 | **In-game UI is IMGUI `OnGUI`** (`DebugText`) | IMGUI can't tween, has no fonts or styling, and redraws every frame. A juicy HUD (HP bars, pops, combo text) needs a real UI layer. | Pick one: extend UI Toolkit (already used and styled in the menu) or add a uGUI canvas. |
| 14 | **No tweening library**, and "no new packages" is a rule in `.plans/AGENT.md` (enemy workstream) | Hand-rolled tweens for every pop or bounce are slow to write. | Either approve a tween package for the juice pass, or build a tiny tween/spring helper on top of the existing `SecondOrderDynamics`. |
| 15 | **No rumble code**, though devices are known (`PlayerRoster` stores each player's device) | Per-player haptics are possible, but nothing routes events to the right gamepad. | A haptics helper that maps the event to the station's operator → `Gamepad.SetMotorSpeeds` with timed reset (and resets on scene change / quit). |
| 16 | **Domain reload disabled** | Any static juice manager (audio, time, shake) keeps state between Play sessions. | Reset statics with `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`. |
| 17 | **Bloom is configured but never visible** (threshold 1.24, no HDR-intensity sprites, no 2D lights) | Glows (bullets, Light orbs, thrusters) need HDR colors or emissive materials. | Use HDR sprite colors or a simple additive/unlit glow material. Consider 2D lights for muzzle and explosion flashes. |
| 18 | **Hard scene cuts** via `SceneManager.LoadScene` in `RunManager` and `MainMenuController` | No fade or wipe between menu → join → map → level. | Route all loads through one transition helper (`RunManager` is already the choke point for run scenes). |
| 19 | **Team ownership rules** (`.plans/AGENT.md`): `Spaceship/`, `Level/`, `Run/`, `Player/` scripts, `Spaceship.prefab`, `Bullet.prefab`, and all scenes except `EnemyTestScene` are marked teammate-owned for the enemy workstream | Most juice hooks (#7–9, #13, #18) live in those files. | Confirm who owns the juice pass and which files it may edit before implementation starts. |
| 20 | **Placeholder art** (circles/squares for nearly everything) | Juice will read as "effects on shapes" until real sprites exist. Squash, flash, and particles still work well on simple shapes. | Not a blocker. Keep effects sprite-agnostic (operate on `SpriteRenderer`s / transforms). |

### Quick summary
- **Strong foundation:** universal `Damageable` with rich events, composable enemy components, a spring-dynamics library,
  solid platforming feel, and a styled UI Toolkit menu.
- **Biggest gaps:** zero audio, zero particles/VFX, no camera shake or time control, no HUD, broken ship weapon, and no
  ship HP in real levels.
- **Prep before juicing:** (1) camera rig with offset layer + NaN-safe time, (2) audio service, (3) time/hitstop service,
  (4) events on ship, player, and level scripts, (5) fix ship weapons using `Projectile`, (6) ship `Damageable`,
  (7) a HUD layer, (8) a team decision on VFX pooling, packages, and file ownership.
