# JUICE_AND_SHIELD_PLAN.md: Lean Juice + Rotating Hull Shield (4 phases)

**Branch:** `feat/juice-and-shield` (from `main` @ `be089ab`).
**Reference feel:** *Lovers in a Dangerous Spacetime* meets *Subnautica*: a **deep-sea, bioluminescent neon** world. It's readable,
everything reacts, and it sounds lush and underwater. All glow comes from HDR colors, layered additive sprites and particles,
and URP Bloom. **Never `Light2D`** (that is Teammate 4's system).
**Baseline:** `PROJECT_OVERVIEW.md` (what exists) and `GAME_API.md` (layers, components, gotchas).
**Status:** All 4 phases implemented (see the Progress Log).

## How to use this plan
- Do **one phase per session, in order**. Re-read this file and the relevant `GAME_API.md` section first.
- Each phase ends **playable in `JuiceTestScene`** and must pass its "Done when" list before the next one starts.
- After each phase, run the verification workflow in §6, report in the 3-section format, then **stop**.
- Paths are relative to `Assets/` unless they start with `ProjectSettings/` or the repo root.
- Numbers are starting values to tune in the Inspector, not final balance.

---

## 0. Ground Rules

### 0.1 Merge safety (other teammates are working in parallel)
| Rule | Paths |
|---|---|
| ⛔ **Never edit** | `Scenes/MapScene.unity`, `MainMenu.unity`, `PlayerJoinScreen.unity`, `EnemyTestScene.unity`, `SampleScene.unity` (+ `SampleScene/` profile) · `Scripts/Map/` · `UI/MainMenu/` · `Prefabs/Levels/*` · `Prefabs/Enemies/*` · `Scripts/Enemy/Behaviors/` · `Scripts/Pickups/` · `Prefabs/Pickups/*` · `Spaceship.prefab` · `ShipTurret.prefab` · `Player.prefab` · `ProjectSettings/EditorBuildSettings.asset` |
| ⛔ **Never build** | Light storage, Light HUD/counter, `Light2D` setups (Teammate 4) |
| ✅ **Ours, create freely** | `Scripts/Juice/**` · `Scripts/Spaceship/Shield/**` · `Prefabs/Juice/**` · `Resources/Juice/**` · `Art/Juice/**` · `UI/Juice/**` · `Scenes/JuiceTestScene.unity` + `Scenes/JuiceTestScene/` · repo-root `MERGE_GUIDE.md` |
| ⚠️ **Shared, additive edits only** | The hook files in Phase 1 (`Damageable`, `Projectile`, `ProjectileLauncher`, `WeaponFire`, `MovementModule`, `SpaceshipController`, `PlayerMovement`, `PlayerInteract`, `EnemyBrain`, `EnemySpawner`, `HullAttacher`, `LevelManager`, `ShipCrashDetector`, `SecondOrderFollower`) · `Prefabs/Bullet.prefab` · `ProjectSettings/TagManager.asset` + `Physics2DSettings.asset` (layer 17 only) |

Rules for the ⚠️ files:
- **Append only:** add new members at the end of the class, plus one-line `?.Invoke` calls. Don't rename, reorder,
  reformat, or change existing serialized fields, so a teammate's edits to the same file merge cleanly.
- All hook edits land **in Phase 1, in one commit** ("Add juice hooks"), so they are easy to review and to cherry-pick.
- Teammate 3 may also touch `EnemyBrain.cs` / `HullAttacher.cs`. Tell them about the new members before merging.
- Claim **layer 17 `ShipShield`** in the team chat before editing `TagManager.asset`.
- **`Bullet.prefab` is edited in place.** `ShipTurret`/`Spaceship` already reference it, so turrets get fixed with no
  diff in the ship prefab.
- **The ship is tested on a prefab variant** (`Prefabs/Juice/Spaceship_Juice.prefab`). `Spaceship.prefab` itself is never touched,
  so Teammate 4's Light storage changes to it flow into our variant automatically.

### 0.2 "Auto-juice" architecture (zero prefab edits for enemies)
- **Static "Any…" events** on shared components. The pattern is identical everywhere:
  ```csharp
  public static event Action<Damageable, DamageInfo> AnyDamaged;          // appended member
  [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
  static void ResetJuiceHooks() { AnyDamaged = null; /* … */ }            // domain reload is off
  ```
- **One runtime root:** `Resources/Juice/JuiceRoot.prefab` is spawned once by `JuiceCoordinator`
  (`[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` + `DontDestroyOnLoad`). It holds `JuiceAudio`, `JuiceTime`, `JuiceVfx`,
  `JuiceRumble`, and `JuiceCoordinator`, plus the Inspector slots (clip overrides, glow material, circle/square sprites, HUD UXML).
- **`JuiceCoordinator` is the only place that maps "game event → feedback".** It subscribes to the static events. On every
  `sceneLoaded`, it adds `JuiceCamera` to `Camera.main`, adds `ShipJuice` to `LevelManager.Instance.Ship`, adds
  `TurretJuice` to each `WeaponFire`, hooks `PlayerJoinManager.OnPlayerJoined`, and spawns the HUD.
  All of this is runtime `AddComponent`, so no scene or prefab diffs are needed.
- **Enemy or ship?** Decided by **layer** (13 Enemy, 8 Spaceship, 14/15 projectiles), not by tags or components. Any enemy
  Teammate 3 adds on layer 13 with a `Damageable` gets sparks, squash, explosion, hitstop, and SFX automatically.
- `JuiceCoordinator.Enabled` (static bool) is the kill switch.

### 0.3 Keep it lean
- **No:** ScriptableObject libraries/databases, `AudioMixer`, settings/accessibility UI, Shader Graph, texture bakers,
  external packages, event bus, DI, or rewrites of the lobby, map, or menu.
- **Static facades** that do nothing if the service is missing: `JuiceAudio.Play(Sfx.Hit, pos)`, `JuiceCamera.Shake(0.4f)`,
  `JuiceTime.Hitstop(0.05f)`, `JuiceVfx.Burst(…)`, `JuiceRumble.All(…)`.
- **Domain reload is off:** null every static in `SubsystemRegistration`. Reset `Time.timeScale = 1` and
  `InputSystem.ResetHaptics()` on `sceneLoaded`, `OnDisable`, and `Application.quitting`.
- **Two-world rule:** crew juice uses the **visual** player transform (parented to the ship), never the physics proxy at
  `Y = −500·n`. Audio is **2D** (screen-x stereo pan only), so the proxy position never matters for sound.
- **Pooling is allowed only inside the juice scripts:** the AudioSource pool, persistent `ParticleSystem`s re-`Emit`ted, and
  small ring/flash pools.

### 0.4 Decisions (defaults in **bold**; change before the phase that needs them)
1. Shield control: **Rotate** (hold left/right or stick X to spin the arc, LiaDS-style, spring-smoothed) / Point (stick direction).
2. Juice bootstrap: **automatic in every scene** (merge needs no scene edits) / only in scenes that contain `JuiceRoot`.
3. Shield scrape damage to latchers: **0 (knock-off only)** / small damage.
4. Shield arc width: **100°**.

---

## Phase 1: Sandbox, Working Turrets & Rotating Hull Shield

**Goal:** In a new isolated sandbox, turrets kill enemies and a crew member can spin a shield arc around the hull that
eats enemy shots, bounces rammers, and scrapes off latched enemies. Visuals are plain for now.

### Files
| Action | File | Change |
|---|---|---|
| Create | `Scenes/JuiceTestScene.unity` | Main Camera (ortho 27.49 like SampleScene, **Post Processing on**, `SecondOrderFollower` → ship, `AudioListener`). Global Volume. `Spaceship_Juice` instance. `LevelManager` (ship ref, `sandboxMode` on). `PlayerJoinManager` (Player.prefab, max 4). Arena: ring of `Obstacle.prefab` instances as walls plus a few pillars (instances, not prefab edits), `Goal.prefab` instance far away. `EnemySpawner` (ring mode, Rammer / Shooter / Latcher samples, maxAlive 6). `JuiceSandbox` object. |
| Create | `Scenes/JuiceTestScene/JuiceVolumeProfile.asset` | Copy of SampleScene's profile: Bloom (threshold **1.24**, intensity 0.5, scatter 0.7) + Tonemapping. A copy, so SampleScene's profile is never touched. |
| Create | `Scripts/Juice/Sandbox/JuiceSandbox.cs` | Editor-only bootstrap (like `DevBootstrap`, without editing it): adds `KeyboardP1` to `PlayerRoster` when the active scene is `JuiceTestScene`. Debug keys (letters/arrows belong to KeyboardP1–P4): **F1** legend · **F2** damage ship 10 · **F3** kill all enemies · **F4** win · **F5** fail · **F6** reload · **[ / ]** spin the shield without a player. On level end, reloads after 2.5 s realtime via `EditorSceneManager.LoadSceneInPlayMode` (the scene is not in Build Settings). Phase 2 adds effect keys. |
| Create | `Scripts/Spaceship/Shield/ShieldModule.cs` | `ShieldModule : SpaceshipModule` (spec below). |
| Create | `Prefabs/Juice/ShipShield.prefab` | Layer 17. Kinematic `Rigidbody2D` (`useFullKinematicContacts`, Interpolate). `PolygonCollider2D` trigger (built in code). `LineRenderer` (plain cyan). `ShieldModule`. |
| Create | `Prefabs/Juice/ShieldConsole.prefab` | Default layer, `BoxCollider2D` trigger (same size as the turret consoles), the existing **`SpaceshipController`** (no new script), `standPoint` child, cyan `InteractableObject` sprite. |
| Create | `Prefabs/Juice/Spaceship_Juice.prefab` | **Variant of `Spaceship.prefab`**. Adds nested `ShipShield` + `ShieldConsole` (console → shield module wired), `Damageable` (HP 100, accepts Contact + Projectile, i-frames 0.5), `FailLevelOnDeath`, `DamageFlash`. Console at bottom deck, local **(−3.0, −6.45)** (outside `Interior`, 3 u from the bottom turret console; verified reachable). |
| Edit | `Prefabs/Bullet.prefab` | Layer **15 ShipProjectile**, Kinematic RB (gravity 0, `useFullKinematicContacts`), `CircleCollider2D` **trigger**, `Projectile` (speed 40, damage 10, type Projectile, `hitLayers` = Enemy, `obstacleLayers` = Default, lifetime 2). The sprite already sits on a child (`Circle`, now scale 0.5, collider r 0.25), so Phase 3 can stretch it without changing the collider. |
| Edit | `ProjectSettings/TagManager.asset`, `Physics2DSettings.asset` | Layer **17 `ShipShield`**, which collides **only** with 13 Enemy and 14 EnemyProjectile. |

**Hook edits (all additive, one commit):**
| File | Add |
|---|---|
| `Combat/Damageable.cs` | static `AnyDamaged(Damageable, DamageInfo)`, `AnyBlocked(Damageable, DamageInfo)`, `AnyDied(Damageable)` |
| `Combat/Projectile.cs` | `Block(Collider2D by)` (marks spent, raises `OnImpact`, destroys) · static `AnyLaunched(Projectile)`, `AnyImpact(Projectile, Collider2D)`, `AnyBlocked(Projectile, Collider2D)`, `AnyExpired(Projectile)` (lifetime end) |
| `Combat/ProjectileLauncher.cs` | Optional **wind-up** (telegraph): `[SerializeField] float windup = -1` (< 0 = use `public static float DefaultWindup`, 0 by default, so behavior is unchanged until Phase 3 sets it). During a wind-up, `TryFire` only updates the aim and returns false. The shot leaves when the wind-up ends. Static `AnyWindup(ProjectileLauncher, float duration)`. |
| `Enemy/EnemySpawner.cs` | static `AnySpawned(EnemySpawner, GameObject)` next to the existing `OnSpawned` |
| `Spaceship/WeaponFire.cs` | If `bullet` has a `Projectile`: `Launch(-centerPoint.right, shipRoot)`. Otherwise keep the old `AddForce` path. · static `AnyFired(WeaponFire, Projectile)` · `public Transform Muzzle => centerPoint` |
| `Spaceship/MovementModule.cs` | `public Vector2 Thrust => currentMoveInput;` (polled, no event) |
| `Spaceship/SpaceshipController.cs` | static `AnyOccupied(SpaceshipController, PlayerInteract)`, `AnyReleased(…)` |
| `Player/PlayerMovement.cs` | static `AnyJumped(PlayerMovement)`, `AnyLanded(PlayerMovement, float fallSpeed)` (grounded false→true edge) · `public bool IsGrounded`, `public bool IsClimbing`, `public float MoveInputX` |
| `Player/PlayerInteract.cs` | `public SpaceshipController Focus` (nearest free console in range, using the existing overlap) |
| `Enemy/EnemyBrain.cs` | static `AnyStateChanged(EnemyBrain, State from, State to)` |
| `Enemy/HullAttacher.cs` | static `IReadOnlyList<HullAttacher> Attached` (add in attach; remove in detach **and** `OnDisable`) · `ForceDetach(Vector2 outwardVelocity, float steeringPause)` · static `AnyAttached(HullAttacher)`, `AnyDetached(HullAttacher, bool byShield)` |
| `Level/LevelManager.cs` | static `AnyStateChanged(LevelState)` · `[SerializeField] bool sandboxMode` (skips the `RunManager` calls) · `public static bool ShowResultText = true` (the HUD turns off the IMGUI text) |
| `Level/ShipCrashDetector.cs` | static `AnyCrash(Collision2D)` (raised before `Fail()`) |
| `Utilities/SecondOrderFollower.cs` | `if (Time.deltaTime <= 0f) return;` at the top of `LateUpdate` (NaN guard for hitstop) |

### Shield spec (`ShieldModule`)
- **Follow:** in `Awake`, cache the parent ship `Rigidbody2D`, then unparent (keep world pose). In `FixedUpdate`, use
  `MovePosition`/`MoveRotation` to the **predicted** ship pose (`ship.position + ship.linearVelocity·dt`, the same trick as `HullAttacher`).
- **Geometry:** derived from the ship's hull `CircleCollider2D` (r 9.65): inner radius = hull + 1.35, thickness 0.7, arc 100°.
  A trigger polygon (24 segments) and a LineRenderer arc share one point generator.
- **Control (Rotate):** `input.x` sets target angular velocity ±220°/s, smoothed by a 1-D spring (f 2.5, z 0.6) for a
  slight overshoot. (Point mode: `target = current + DeltaAngle(current, atan2(input))`.) Unmanned, it **stays at its last angle**.
- **Blocks:** layer 14 shots that enter → `projectile.Block(col)`. Free enemies (layer 13, not attached) → outward impulse 8 +
  steering pause 0.4 (existing `EnemyMover`/`EnemyKnockback` API), with a 0.25 s cooldown per enemy.
- **Scrape:** each `FixedUpdate`, a swept-angle test: covered = `[min(prev, cur) − half, max(prev, cur) + half]`. Every
  `HullAttacher.Attached` on this ship whose `LocalAnchor` angle falls inside → `ForceDetach(outward × 9, 0.6)`. This is
  pure math, so fast swings can't tunnel past an enemy.
- **Events (static, for Phase 3):** `AnyBlocked(ShieldModule, Vector2 point)`, `AnyBumped(ShieldModule, Rigidbody2D, Vector2)`,
  `AnyScraped(ShieldModule, HullAttacher, Vector2)`. Read-only: `Angle`, `AngularSpeed`, `IsManned`.
- When `!LevelGate.IsPlaying`, the shield freezes and ignores contacts.

### Gotchas
- The shield **must** have its own body and be unparented. On the ship body it would change `ship.ClosestPoint` (used by
  enemy AI, pickups, and the spawner), trigger `GoalZone`, and change ship mass.
- Kinematic-vs-Kinematic triggers only report if one body has `useFullKinematicContacts`.
- The console must sit **outside `Interior`**, because `PlayerAndSpaceshipSync` strips interior colliders and consoles. Its stand
  point must be inside `PlayerInteract`'s auto-release range, and it must not overlap the bottom turret console.
- Use `Mathf.DeltaAngle` and unwrapped angles everywhere. Test sweeping across ±180°.
- `ForceDetach` changes `Attached` while you loop over it, so iterate backward. Apply velocity **after** the body type is restored,
  and pause steering, or `LatchBehavior` re-latches instantly.
- If `Enemy_Basic`'s `Damageable` doesn't accept `DamageType.Projectile`, **tell Teammate 3**. Don't edit their prefab.

### Done when
1. Play `JuiceTestScene`: P1 spawns aboard. Holding Interact at a turret fires bullets that damage and kill enemies, never
   push or crash the ship, and despawn after their lifetime.
2. At the Shield Console, the arc spins smoothly through 360° (also across 180°) and stays put when you release it.
3. Shooter shots hitting the arc vanish with no HP loss. Rammers bounce off. Sweeping over latched latchers pops them off.
4. **F2** flashes the ship. HP 0 → lose → reload. **F4** or touching the goal → win → reload.

---

## Phase 2: Core Juice Toolbox

**Goal:** The 5 core scripts plus the coordinator exist and are proven by sandbox hotkeys. The game has sound, shake, hitstop,
glowing bursts, and rumble, but they are not wired to gameplay yet.

### Files (`Scripts/Juice/`)
| File | What it does (keep each ≈ 100–250 lines) |
|---|---|
| `JuiceCoordinator.cs` | Bootstrap (spawns `JuiceRoot` once), `sceneLoaded` wiring (§0.2), static resets, `Enabled`. Event routing gets filled in during Phases 3–4. |
| `JuiceAudio.cs` | Playback only. `enum Sfx` + a 16-voice `AudioSource` pool on `JuiceRoot` (2D, stereo pan from viewport x). `Play(Sfx, Vector2? pos, vol = 1, pitch = 1)` with ±5 % random pitch, a per-id 30 ms cooldown, and max 4 voices per id. `Loop(Sfx, object owner, vol, pitch)` is a keep-alive loop: call it each frame, and it fades out ~0.1 s after calls stop (no handles). Per-sound mix table. Pitch follows `JuiceTime` slow-mo. Adds its own `AudioListener` only if the scene has none. **Clip sources, first match wins:** Inspector `overrides` → a file in **`Resources/Juice/Sfx/<SfxName>.wav/.ogg`** (zero wiring) → `JuiceSynth`. |
| `JuiceSynth.cs` | **Procedural deep-sea sound design**, pure C#, rendered in parallel on worker threads at startup (~0.75 s, no main-thread hitch). **No dry square/saw waves.** Building blocks: sine/FM bell and glass tones, inharmonic metal modes (hull clang/groan), warm detuned band-limited saws through a resonant state-variable filter, white/pink/brown noise sweeps, physically-modelled bubbles (van den Doel) and bubble clouds, sub-bass pitch drops (45–90 Hz), an underwater low-pass (1.5–3 kHz on most sounds), and a **stereo FDN reverb whose tail is baked into each clip** (energy-normalized wet). Loops are made seamless by crossfading, then tiling the reverb. |
| `JuiceCamera.cs` | Added at runtime to `Camera.main`, `[DefaultExecutionOrder(1000)]` (runs after `SecondOrderFollower`). Each `LateUpdate`, removes last frame's offset and then applies the new one (so it works with or without a follower). **Trauma shake** (trauma², a heavy **low-frequency sway (3.5 Hz) blended with a lighter high-frequency rattle (15 Hz)**, max 0.035 × ortho size, roll from the sway only, eased decay), **directional kick** and **zoom punch** (soft spring f 3.2, z 0.45, `dt <= 0` guarded), **look-ahead** toward ship velocity (0.25·v, max 0.08 × size). Unscaled time. Owns `orthographicSize`. `Vignette(intensity, color)` is a **code-built screen-edge glow sprite** (a post-processing Vignette only darkens, which is invisible on a black/abyss background). |
| `JuiceTime.cs` | The only writer of `Time.timeScale`. `Hitstop(dur)` (scale 0, realtime, **min gap 0.1 s**, longest wins), `SlowMo(scale, dur, easeOut)` (lowest wins). `SlowMoFactor` for audio. Never touches `fixedDeltaTime`. Resets on `sceneLoaded`, disable, and quit. |
| `JuiceVfx.cs` | **Soft procedural textures** generated at `Awake` (radial glow halo, bubble with bright rim + clear center + highlight, soft ring, wispy fbm murk, capsule, soft line profile). **Persistent `ParticleSystem`s** fired with `Emit`: water-dragged glow **sparks** (drag 7, current noise), drifting bioluminescent **plankton motes**, rising wobbling **bubbles** (buoyancy + noise, grow then pop), debris chunks, murk; plus `ShipBurst` (ship-space emitter for interior dust). Pooled `Ring` (thin LineRenderer, expo ease-out), `GlowRing` (soft sprite ripple), `Flash` (expo-decaying halo), `Alert` ("!" with halo, pop + bob). **Composites:** `Explosion(pos, color, scale, debrisColor?)` layers hot core + colored bloom, a fast thin pressure ring + a slow soft glow ring, sparks, motes, bubbles and murk; `Impact(pos, normal, color)` is the small version. Palette: `Turquoise`, `Aqua`, `Violet`, `Jelly`, `Amber`, `Abyss`; `Hdr(Color, intensity)`. |
| `JuiceRumble.cs` | `Player(PlayerInput, low, high, dur)`, `Operator(SpaceshipController, …)`, `All(…)`. Each gamepad takes the max of its active envelopes with linear decay, on unscaled time. Keyboard players are skipped. `ResetHaptics` on scene load, focus loss, disable, and quit. |
| `Sandbox/JuiceSandbox.cs` (edit) | **Plain top-row 1…9, 0** (unbound in PlayerControls; Ctrl+digit is eaten by Unity's editor shortcuts): cycle SFX (Shift+1 back) · shake 0.3 / 1.0 · kick · zoom punch · hitstop 0.08 · slow-mo 0.3 for 1 s · layered explosion · rumble all · red pulse. The F1 legend is clickable: every key is also a button, plus Impact / Bubbles / Plankton / Alert / Ship dust buttons and a grid that plays any sound. |

### Assets
- `Resources/Juice/JuiceRoot.prefab`: the components above plus slots for the glow materials and the circle/square sprites.
- `Resources/Juice/Sfx/` (+ `README.txt`): drop `Shoot.wav`, `ShipHit.ogg`, … here to replace generated sounds.
- `Art/Juice/Particle_Alpha.mat`: alpha-blended Particles/Unlit for debris, murk and dust.
- `Art/Juice/Glow_Additive.mat`: `Universal Render Pipeline/Particles/Unlit`, Transparent + Additive, **HDR base × 4**.
  Particle, Line, and Trail vertex colors are **LDR**, so HDR brightness has to come from the material. `SpriteRenderer.color`
  *can* be HDR, so sprites glow just by tinting. If the Particles/Unlit shader doesn't render under the 2D Renderer, fall back
  to a `Sprite-Unlit-Default` material and HDR sprite tints. **Verified: it blooms under the 2D Renderer**, so no fallback is needed.

### SFX catalog (deep-sea sound design; every sound gets a baked stereo reverb tail)
| Sfx | Recipe |
|---|---|
| `Shoot` | Pressurized plasma/bubble pulse: tight band-passed transient + rising watery bubble pop + pink-noise whoosh + sub thump 125→55 Hz + soft FM plasma tone |
| `EnemyShoot` | Darker gloop: low bubble + resonant filtered saw growl + sub |
| `Hit` | Muffled deep-sea impact: brown-noise thud + sub 110→50 Hz + small cavitation bubble burst |
| `EnemyDie` | Deep impact + 28-bubble cavitation burst + warm sub boom 100→38 Hz + faint glass ping, long tail |
| `ShipHit` | Submarine hull clang: inharmonic metal modes that sag (groan) + thud + sub punch |
| `ShipExplode` | Massive pressure boom: sub 88→28 Hz, brown-noise sweep, long hull groan, 70-bubble cloud, 3 s tail |
| `Latch` | Short metal clank + thud + organic resonant squelch + bubbles |
| `ConsoleIn` / `ConsoleOut` | Tactile submarine switch: press click + metal tick + soft thunk + release click + faint confirm tone (lower on release) |
| `Jump` / `Land` | Soft push-off on a metal deck / muffled interior footstep thud |
| `Win` | Lush bioluminescent chord swell (detuned filtered saw pad opening up) + glass bell sparkles, 3.5 s tail |
| `Lose` | Deep submarine descent horn: resonant saws gliding down an octave + groaning hull + slow bubbles |
| `Spawn` | Warp-in bloop: big rising bubble + glass shimmer + swelling water rush |
| `ShieldBlock` / `ShieldBump` | Crystalline FM ping + ripple shimmer / deep membrane "wub" + low glass ping |
| `ShieldScrape` | Hydro-blast pop + crystalline 4-note chord + cavitation burst |
| `ShieldHum` (loop) | Warm deep aquatic hum (55/110/165 Hz with slow beating) + soft shimmer partials |
| `Thruster` (loop) | Muffled hydro-jet rumble + bubbling water stream |
| `Alarm` (loop) | Two resonant horn pulses with a sonar ping (not a harsh beep) |
| `Aggro` / `Charge` | Sonar ping with a long echo / pressurized charge-up with accelerating bubbles |

### Gotchas
- **Hitstop:** `FixedUpdate` stops at scale 0, `WaitForSeconds` pauses (`LevelManager` already uses realtime), and
  `DamageFlash` (scaled `Time.time`) holds its flash during the freeze, which is the classic look.
- Only one `AudioListener` may exist. Watch for the "2 audio listeners" warning.
- Shake amplitudes scale with `orthographicSize`, so tuning carries between scenes.
- `EmitParams`: set `applyShapeToPosition = false` for exact positions. World-space emitters are wrong *inside* the moving
  ship, so use `ShipBurst` there.

### Done when
1. Every SFX (keys `1`/`Shift+1` or the sound grid) is distinct, click-free, and sounds underwater, not 8-bit. Shake, kick, and zoom feel springy and return exactly to rest.
2. The layered explosion (core, two rings, sparks, rising bubbles, plankton) visibly **blooms**.
3. Hitstop freezes enemies and shots while shake and audio continue. Afterward, `Time.timeScale == 1`.
4. A gamepad rumbles and stops. Exiting Play Mode mid-rumble leaves it silent. Entering Play Mode twice: no duplicate `JuiceRoot`.

---

## Phase 3: Combat, Shield & Ship Juice

**Goal:** Fighting feels punchy. All of it is routed in `JuiceCoordinator` plus 3 tiny components added at runtime, so
**any enemy on layer 13 gets it automatically**.

### New files (`Scripts/Juice/`)
- `TurretJuice.cs`: added to each `WeaponFire`. Spring barrel recoil on the turret's visual child along the barrel axis,
  muzzle flash at `Muzzle`, and the operator's rumble.
- `ShipJuice.cs`: added to the ship. **Hydro-jet exhaust** (4 emitters on the hull, opposite to `MovementModule.Thrust`, rate ∝ |thrust|):
  glowing cavitation bubbles + a turquoise wake of soft glow motes that drag and drift, plus the `Thruster` loop.
  Low-HP state (< 30 %): `Alarm` loop, pulsing red edge glow, dark murk + bubbles leaking from the hull.
- `ShieldJuice.cs`: added to each `ShieldModule`. Swaps the plain line for a **bioluminescent arc** (core LineRenderer with the soft
  line profile + wider faint outer glow, `Glow_Additive`, HDR turquoise). Brightness rises with `AngularSpeed`. Dimmed when unmanned. `ShieldHum` loop
  pitch follows spin speed. `Flash()` gives an impact ripple (brightness pulse + width bump).
  **Flair:** two bright **glowing end-caps** (halo sprites, HDR × 4) at the arc tips. Above ~60 % of max spin speed, the trailing
  edge sheds **plankton sparkles and tiny bubbles** (rate ∝ speed).
- `JuiceAbyss.cs`: added by the coordinator **only when the scene has a `LevelManager`** (gameplay or sandbox, not the menu
  or map). A child of the camera, sorting order −100 (behind everything), purely visual (no colliders, no physics):
  a **deep-sea abyssal gradient** (code-generated vertical gradient sprite, deep teal at the top → near-black abyss), soft
  **light shafts** (a few wide additive gradient sprites that sway slowly), and **3 parallax layers**, each one `ParticleSystem`
  driven with `SetParticles` (fixed count, positions wrapped around the camera view, no spawning): far **marine snow**
  (parallax 0.05, tiny, dim), mid **bioluminescent plankton** (0.15, turquoise/violet twinkle, slow drift), and near
  **slow rising bubbles and particulate** (0.5, stretches along the ship's velocity). Near-layer alpha and stretch scale with
  ship speed for a sense of speed.

### Event → feedback map
| Event | Feedback |
|---|---|
| `WeaponFire.AnyFired` | `Shoot` SFX, muzzle flash (halo + a tiny bubble puff), recoil, tiny kick opposite the barrel, operator rumble (0.1 / 0.2, 60 ms) |
| `Projectile.AnyLaunched` | **Bioluminescent plasma bolt:** runtime HDR tint + `TrailRenderer` (`Glow_Additive` with the soft line profile, 0.15 s, tapering width) on the instance, shedding a few tiny bubbles along the way. Ship shots are aqua × 3, enemy shots jelly-pink × 3. The sprite is **stretched along velocity** (x 1.8, y 0.6), but only when it sits on a child `Visual` (our `Bullet.prefab`). Root sprites (teammates' projectiles) only get the trail, so their colliders are never scaled. Enemy shots also play `EnemyShoot` |
| `Projectile.AnyImpact` / `AnyBlocked` / `AnyExpired` | **Detach the trail:** unparent it, `emitting = false`, `Destroy(trail.gameObject, trail.time)`, so the glowing trace lingers and fades instead of vanishing. Impact/block add `JuiceVfx.Impact` + `Hit` |
| `EnemySpawner.AnySpawned` | **Warp-in pop:** elastic scale-in 0.2 → 1 over 0.35 s (overshoot spring, restores the cached scale), a quick HDR ring in the enemy's color, a small flash and bubble puff, and the `Spawn` bloop |
| `ProjectileLauncher.AnyWindup` (layer 13) | **Telegraph:** glowing jelly-pink charge orb at the muzzle, sucking in plankton motes, that grows and brightens over the wind-up, plus a rising `Charge` whine. The coordinator sets `ProjectileLauncher.DefaultWindup = 0.35 s`, so the shield operator has time to react |
| `Damageable.AnyDamaged` (layer 13) | `JuiceVfx.Impact` pushed away from `sourcePos`, **scale punch** 0.12 s (≤ 12 %, skipped while attached, restores the cached scale), `Hit` |
| `Damageable.AnyDied` (layer 13) | **Layered underwater explosion:** `JuiceVfx.Explosion` in the enemy's glow color with debris in its sprite color (core + colored bloom, two pressure rings, sparks, plankton, rising bubbles, murk), `EnemyDie`, shake 0.25, **hitstop 0.04 s**, light rumble to all |
| `EnemyBrain.AnyStateChanged` → Engaged | Glowing "!" pops above the enemy (0.6 s, follows it), `Aggro` (rate-limited) |
| `HullAttacher.AnyAttached` | `Latch` clank, sparks + bubbles at the contact, shake 0.15, rumble all. **While attached:** a spark tick every 0.5 s (coordinator loops over `HullAttacher.Attached`) |
| `Damageable.AnyDamaged` (layer 8) | Sparks + bubbles on the hull toward the source, shake 0.35, kick away from the source, red edge-glow pulse, `ShipHit` hull clang, rumble all |
| `ShipCrashDetector.AnyCrash` | Big `Explosion` (scale 1.6) at the contact point, `ShipExplode`, shake 1.0 (lose banner comes in Phase 4) |
| `ShieldModule.AnyBlocked` | Arc flash + `Impact` in turquoise at the point, `ShieldBlock` crystal ping, shake 0.08 |
| `ShieldModule.AnyBumped` | `ShieldBump` wub, arc flash, sparks + bubbles |
| `ShieldModule.AnyScraped` | **Unmistakable hydro-blast:** a big expanding **shockwave** (fast thin white ring + slower soft turquoise `GlowRing`, r 0 → 6), a **color burst** (40 sparks, turquoise → white → jelly), a gush of bubbles, the whole arc flashes white for 0.08 s, then `ShieldScrape` + hitstop 0.05 + shake 0.3 + zoom punch + operator rumble |

### Gotchas
- `Damageable` destroys the GameObject right after `AnyDied`, so read position, color, and scale **inside** the handler and
  spawn detached VFX.
- Scale punch changes the collider for 0.12 s. Keep it small, and skip enemies that are attached (`HullAttacher` caches its radius).
- `AddComponent<TrailRenderer>` on a projectile instance is a runtime-only change, so there are no prefab conflicts with Teammate 3's projectiles.
- Rate-limit everything that can fire in swarms (per-Sfx cooldown, hitstop min gap, max 1 "!" per enemy per 2 s).
- Detached trails must be unparented **before** the projectile is destroyed (in the same event call). Projectiles are frozen when
  the level ends, and their trails stop on their own.
- Warp-in scaling starts at 0.2, never 0 (zero-size colliders log errors). Skip it if the enemy is already attached.
- The wind-up is the one juice change that **affects gameplay** (shots leave 0.35 s later). It's a single static value,
  so it's easy to tune or set to 0, and it's documented in `MERGE_GUIDE.md` for Teammate 3.
- The abyss background must never use world-space colliders or pick up physics. It's purely visual and wraps around the camera,
  so it costs a few hundred particles total. It must stay behind teammates' sprites (sorting order −100) and never use `Light2D`.
- The dark murk from `JuiceVfx.Smoke` is invisible on pure black; it reads once the abyss gradient is behind it.

### Done when
1. Shooting is crisp: glowing plasma bolts whose trails linger after impact, muzzle flash, recoil, and kills that burst into the layered underwater explosion with a micro-freeze.
2. A latcher sticking on shows a clank, sparks and bubbles. Sweeping the shield over it gives a huge shockwave + color burst + bubble gush.
   Spinning the shield fast sheds plankton sparkles off its glowing end-caps.
3. Enemies warp in with a pop. Shooters visibly charge before firing, and a reacting shield player can block it.
4. Flying shows the abyssal gradient, swaying light shafts, and 3 parallax layers (marine snow, plankton, bubbles) that stretch with speed.
   The thrusters leave glowing hydro-jet bubbles and a turquoise wake.
5. Getting hit reads instantly: shake, red edge pulse, sparks, hull clang. Below 30 % HP, the alarm and leaking murk/bubbles kick in.
6. Drop an **unmodified** enemy prefab (for example `Enemy_Basic`) into the spawner: it gets all of the above with no setup.

---

## Phase 4: Crew Feel, Combat HUD & Win/Lose Polish

**Goal:** The crew feels alive, the ship's HP is readable, and winning or losing is a moment. Then write the merge notes.

### Files
| Action | File | Change |
|---|---|---|
| Create | `Scripts/Juice/CrewJuice.cs` | Added per player on `OnPlayerJoined` (the **visual** player). **Player color** by `PlayerInput.playerIndex` (turquoise / jelly pink / amber / violet, bioluminescent) on its sprite. **Jump/land puffs** (soft dust + a few tiny bubbles) via `JuiceVfx.ShipBurst` at the visual feet, plus `Jump`/`Land` SFX (landing volume ∝ fall speed). **Bouncy procedural animation:** at runtime it inserts a `Bob` transform between the player root and its `Visuals` child (a runtime-only hierarchy change, so `Player.prefab` is untouched and `SquashAndStretch` keeps owning `Visuals.localScale`). `CrewJuice` owns `Bob`'s localPosition, rotation, and scale: a **walk hop** (`|sin|` bounce ≈ 0.12 u at ~9 Hz) and **tilt** (±6° toward the move direction) while grounded and `|MoveInputX| > 0.1`, easing out when stopped. A **squash/pop** on console grab (squash 1.25 × 0.8 → spring back) and release (pop 0.85 × 1.2). An extra **stretch impulse** on jump (0.8 × 1.25) and a **squash** on land scaled by fall speed. All of it runs on one 2-D spring (`V2SecondOrderDynamics`, f 4, z 0.35) that layers on top of the existing velocity squash. |
| Create | `Scripts/Juice/ShipHud.cs` + `UI/Juice/ShipHud.uxml`, `ShipHud.uss`, `JuicePanelSettings.asset` | Its own `UIDocument`, spawned by the coordinator when the ship has a `Damageable`. Font: references `UI/MainMenu/Fonts/RussoOne-Regular.ttf` (read-only). **Ship HP bar:** the fill plus a trailing "damage chunk" bar that catches up after 0.4 s; flashes white and shakes on hit; pulses red at low HP. **Console prompts:** a small label ("E" / "Ⓐ") above each focused console, positioned with `RuntimePanelUtils.CameraTransformWorldToPanel`. **Win/Lose banners.** The top-left corner stays free for Teammate 4's Light counter. |
| Edit | `JuiceCoordinator.cs` | Routes the crew and level events below. Sets `LevelManager.ShowResultText = false` while the HUD exists. |
| Create | `MERGE_GUIDE.md` (repo root) | See below. |

| Event | Feedback |
|---|---|
| `PlayerInteract.Focus` changes | Console sprite glows in the player's color (HDR × 1.6), prompt label appears |
| `SpaceshipController.AnyOccupied` / `AnyReleased` | `ConsoleIn` / `ConsoleOut` click, console pulse, light rumble to that player |
| `LevelManager.AnyStateChanged` → Won | Slow-mo 0.3 for 1 s, a bloom of bioluminescent plankton + rising bubbles in player colors around the ship, "LEVEL COMPLETE" banner slams in (spring scale 1.4 → 1), `Win` chord swell |
| `LevelManager.AnyStateChanged` → Lost | Slow-mo 0.2, 3–5 chained layered hull explosions over 0.8 s (realtime), shake 1.0, the edge glow goes deep red, "HULL BREACHED" banner, `Lose` descent horn, rumble all |

### MERGE_GUIDE.md (≈ 1 page, "2-minute" steps)
1. Merge `main` into the branch first. Only the additive hook edits should conflict, if anything.
2. `SampleScene`: replace the `Spaceship` instance with `Prefabs/Juice/Spaceship_Juice` (or, once Teammate 4's ship
   changes have landed, apply the variant's overrides to `Spaceship.prefab` together). Re-link `LevelManager.ship`, the camera
   `SecondOrderFollower` target, and any scene references to the old ship.
3. Nothing else is needed: `JuiceRoot` auto-bootstraps (real sounds can be dropped into `Resources/Juice/Sfx/` by name), and all enemies, turrets, and players get juice at runtime.
   Tell Teammate 3 that enemy shots now have a 0.35 s telegraph wind-up (`ProjectileLauncher.DefaultWindup`, or a per-launcher `windup`).
4. Smoke test: shoot, get hit, shield scrape, win, lose, then MainMenu → Map → Level with no errors and `timeScale` back to 1.

### Gotchas
- Dust and prompts must follow the **visual** player and the moving ship (ship-space emitter, panel position recomputed every frame).
- Inserting `Bob` must happen **after** `PlayerAndSpaceshipSync` has set up the player, and must keep `Visuals`' local pose.
  Walk detection uses `PlayerMovement.IsGrounded` / `MoveInputX`, never the proxy body's position.
- Win/lose sequences must fit inside `LevelManager.resultDelay` (2 s realtime). `JuiceTime` resets on the next scene load.
- The ship is frozen (`simulated = false`) after the level ends, so drive end sequences from unscaled time, not physics.

### Done when
1. Each player has a distinct color, hops and tilts while walking, squashes when grabbing or releasing a console, and
   jumping or landing kicks up dust (with a stretch/squash) that moves with the ship.
2. Walking up to a console lights it up with a prompt. Grabbing or releasing it clicks.
3. The HP bar drains with a trailing chunk, flashes on hit, and pulses at low HP.
4. Win and lose both feel like events (slow-mo, banner, sound), and the scene still reloads (sandbox) or advances (SampleScene).

---

## 5. Starting Tuning Values
| Thing | Value |
|---|---|
| Shake trauma: shot / hit enemy / kill / ship hit / scrape / crash | 0 / 0.05 / 0.25 / 0.35 / 0.3 / 1.0 |
| Hitstop: kill / scrape | 0.04 s / 0.05 s (min gap 0.1 s) |
| Glow intensities (bloom threshold 1.24) | shots × 3, shield core × 2.5, core flashes × 5–6, colored blooms × 2.2–2.6, sparks × 2.6, plankton × 2, bubbles × 1.8, hydro-jet × 2, "!" × 2.5, console × 1.6. Background ≤ 1. |
| Colors (`JuiceVfx` palette) | ship shots aqua (0.3, 0.8, 1) · shield/thrusters/wake turquoise (0.15, 1, 0.85) · enemy shots jelly (1, 0.35, 0.75) · accents violet (0.7, 0.35, 1) · alert amber (1, 0.75, 0.25) · background abyss (0.03, 0.07, 0.13) |
| Rumble (low, high, dur) | shot (0.1, 0.2, 0.06) · kill (0.2, 0.3, 0.12) · ship hit (0.5, 0.6, 0.25) · lose (0.8, 0.8, 0.6) |
| Enemy shot wind-up | `ProjectileLauncher.DefaultWindup` = 0.35 s (set by the coordinator in Phase 3) |
| Abyss layers (parallax, count) | marine snow (0.05, 250) · plankton (0.15, 120) · bubbles/particulate (0.5, 60) · light shafts 3–4 |
| Crew bob | hop 0.12 u at 9 Hz · tilt ±6° · spring f 4, z 0.35 |

---

## 6. Execution & Verification Workflow (mandatory after every phase)
1. **Verify with Unity MCP / Unity tools:**
   - Refresh and recompile. **Zero compile errors**, and no new warnings from our files.
   - Read the console after entering Play Mode in `JuiceTestScene` for ~10 s: no exceptions, no "2 audio listeners",
     no NaN camera position, and `Time.timeScale == 1` after exiting.
   - Inspect scene and prefab wiring: references set, layers correct (Bullet 15, Shield 17), the variant still inherits from `Spaceship.prefab`.
   - Capture the Game view when glow or VFX are involved, to confirm bloom.
   - **Merge-safety check:** `git diff --name-only main...HEAD` must list **no** file from the ⛔ list in §0.1.
2. **Report back in exactly 3 short sections:**
   - **What was done:** files created or edited, and the key behavior.
   - **What I verified via Unity MCP:** compile, console, and runtime results.
   - **What you should verify in Play Mode:** 3–4 quick hand tests (from the phase's "Done when").
3. Commit the phase on `feat/juice-and-shield` only after you approve, then **stop**.

## Out of scope
Audio mixer and volume settings, accessibility options, scene transitions/fades, map/menu/lobby juice, pickup and Light
juice (Teammate 4), new enemy types (Teammate 3), real art, and real audio (drop files into `Resources/Juice/Sfx/` by name later).

## Progress Log
- [x] Phase 1: Sandbox, turrets, shield (2026-12-09)
- [x] Phase 2: Core juice toolbox (2026-12-09). Note: `JuiceCamera.Vignette` is a code-built screen-edge glow sprite, not a
  post-processing Vignette, because a Vignette only darkens toward its color and is invisible on the black space background.
  `Glow_Additive` (Particles/Unlit) was verified to bloom under the 2D Renderer, so no fallback was needed. `Art/Juice/Particle_Alpha.mat` was added for debris/smoke.
  Rebuilt the same day for the **deep-sea bioluminescent direction**: audio moved to `JuiceSynth` (lush underwater sound design,
  baked reverb, worker-thread render, `Resources/Juice/Sfx/` drop-in overrides); `JuiceVfx` got soft textures, layered
  `Explosion`/`Impact`, bubbles and plankton; camera shake became a sway + rattle blend. Phases 3–4 were updated to match.
- [x] Phase 3: Combat, shield & ship juice (2026-12-10). New: `TurretJuice`, `ShieldJuice`, `ShipJuice`, `JuiceAbyss`;
  all routing in `JuiceCoordinator`; `JuiceVfx` gained `Emit(Layer, …)`, `Implode`, `LineMaterial`/`GlowMaterial`.
  Deviations from the table: ship bolt trails are **0.08 s** (0.15 s at 10 shots/s × 40 u/s is longer than the 4 u gap, so
  the bolts merged into a beam); turret barrels get a runtime dark-steel tint (re-applied each frame because `DamageFlash`
  restores the black it cached in `Awake`); the muzzle flash rides an unscaled anchor (the barrel's scale is non-uniform,
  so a rotated child would shear). Sandbox: **F7** auto-fire, **F8** god mode, **F9** thrust demo, **F10** ship HP 25 %.
  Unity 6.6 note: `Object.GetInstanceID()` is a compile error and `FindObjectsSortMode` is deprecated.
- [x] Phase 4: Crew, HUD, win/lose, merge guide (2026-12-10). New: `CrewJuice`, `ConsoleJuice` (console rim/halo glow in the
  crew color, so the console sprite itself is never recolored), `ShipHud` + `UI/Juice/` (UXML/USS/TSS + `JuicePanelSettings`),
  `JuiceAudio.PlaySteady` (win/lose stingers ignore the slow-mo pitch drop), `MERGE_GUIDE.md`.
  Deviations: the loss banner reads **"SHIP DESTROYED"** (the HP label says "HULL BREACHED" at 0); the gamepad prompt shows
  `RT` (Interact is the right trigger); the HP bar sits bottom centre. **Background:** the opaque abyss gradient + light
  shafts now spawn **only in `JuiceTestScene`**; real levels keep the team's map art/lighting, and the transparent ambient
  layers sit behind `JuiceCoordinator.enableAmbientParticles` on `JuiceRoot`. Sandbox: **F11** choreographed ~25 s
  showcase (Shift+F11 records frames to `Temp/JuiceShowcase/` for ffmpeg; `demo_showcase.mp4` stays untracked).
- [x] Extra: wall bounce + shield cushion (2026-12-10). A bare hull bounces off walls for 15–25 HP (`ShipCrashDetector`,
  event `AnyWallBounce`; < 2.5 u/s is free, 0.5 s cooldown); a shield arc facing the wall bounces the ship for 0 HP
  (`ShieldModule.BounceOffWall`, event `AnyWallBounced`). Layer 17 now also collides with Default and Ground. A ship
  without a `Damageable` still fails on touch. New juice: `HandleHullWallBounce`, `HandleShieldWallBounced`, `ShieldJuice.Ripple`.
- [x] Extra: five upgrades (2026-12-10). **Hydro-Boost** (Interact at the steering console), **Hydro-Pulse** (Interact at the
  shield console: reflects shots, blasts enemies), **co-op clarity** (console tether, player-colored modules, turret aim sight),
  **interior reactions + threat pings** (`ThreatPings`), **ambience + scene fade** (`JuiceFade`). One checkbox each on
  `JuiceRoot` > `JuiceCoordinator`. The scene fade was out of scope in the original plan and lives entirely in `JuiceFade`.
  Both Interact moves ignore the press that grabs the console. Sandbox: F1 panel buttons Hydro-Boost / Shield pulse / Test reflect.
