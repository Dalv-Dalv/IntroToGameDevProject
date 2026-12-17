# GAME_API.md — Lumens in a Dangerous Space

Team + AI reference for how the game is wired. Every field, default, layer and signature below was checked against the
actual files on 2026-11-19; everything from `juice-and-shield` and `map-and-graphics` was added on 2026-12-16 (branch
`feat/map-graphics-and-juice`). **"Default"** = the C# default in the script; prefab/scene values are given where they differ.

**Contents:** [1. Game & scene flow](#1-game--scene-flow) · [2. Layers & physics](#2-layers--physics2d) ·
[3. Component guide](#3-component--inspector-guide) · [4. Recipes](#4-quick-recipes) ·
[5. Gotchas & pending hooks](#5-known-integration-gotchas--pending-hooks) ([merge notes](#merge-notes-for-open-branches)) · [6. Static hooks](#6-static-hooks)

**Project facts that bite:** Unity 6 (use `linearVelocity`, `linearDamping`, `FindAnyObjectByType`) · 2D gravity
**(0, −24)** · fixed timestep **0.02** · **domain reload disabled** (Enter Play Mode Options = 1 → statics survive Play
sessions; reset them with `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`) · Input System with
`PointersAndKeyboardsRespectGameViewFocus` (keyboard only reaches the game while the Game view is focused).

---

## 1. Game & scene flow

```
MainMenu ──Play──► PlayerJoinScreen ──any joined player presses Interact──► MapScene ◄─────────────┐
(MainMenuController)  (PlayerJoinManager,                (RunManager.StartNewRun)                  │
                       JoinScreenController)                                                       │
MapScene ──pick Level/Boss node──► SampleScene (gameplay) ──Complete()──► next map node ───────────┤
          (MapCursor → RunManager.SelectNode)   │                     (boss won → new run) ────────┤
          Items/Discard nodes: no content yet,  └──Fail()──► RunManager.FailRun() → new run ───────┘
          marked visited instantly                            (map shows RUN COMPLETE / RUN FAILED)
```

| Scene (build order) | Key objects |
|---|---|
| `MainMenu` | `MainMenuController` (UI Toolkit): Play → `PlayerJoinScreen`; Controls = keyboard + gamepad rebinding |
| `PlayerJoinScreen` | `PlayerJoinManager` (maxPlayers 4), `JoinScreenController` |
| `SampleScene` (= `SceneNames.Gameplay`) | Spaceship prefab, `LevelManager` + `LevelBootstrap`, `PlayerJoinManager` (maxPlayers 4), `LevelDebugKeys`, camera `SecondOrderFollower` |
| `MapScene` | `MapView`, `MapCursor`, `MapCamera`, `MapPlayerSpawner`, `RunResultScreen`, `MapDebugView` |
| `EnemyTestScene` (not in build) | Enemy sandbox: ship with test-only overrides, sample enemies, spawners (see §5) |
| `JuiceTestScene` (not in build) | Juice + shield sandbox: `Spaceship_Juice`, `JuiceSandbox` debug keys, `LevelManager.sandboxMode` on (see §5) |

`SampleScene` holds only what every level shares (`Spaceship_Juice`, managers, camera, volume, the parallax `Background`).
The cave itself comes from the level's `Layout_*` prefab, so never build level geometry in the scene.

**Run state (static, survives scene loads):** `RunManager` (current `RunState`, `RunConfig` from `Resources/RunConfig`),
`PlayerRoster` (joined device + control scheme + layout slot). Players are **not** kept between scenes; each scene re-spawns them
from the roster (`PlayerJoinManager.Start` / `MapPlayerSpawner.Start`).

**Gameplay scene start:** `LevelBootstrap.Awake` (order −100) instantiates `RunManager.State.PendingNode.level.layoutPrefab`
and moves the ship to `LevelLayout.shipStart`. Play-in-editor works because `DevBootstrap` (editor only, BeforeSceneLoad)
creates a run + a `KeyboardP1` player when the active scene is `MapScene` or `SampleScene`.

**Level end:** `LevelManager.Fail()` / `Complete()` → `State` = Lost/Won, ship frozen (`linearVelocity = 0`,
`simulated = false`), result text (the `ShipHud` banner, or `OnGUI` if `ShowResultText`), then after `resultDelay` (2 s, realtime) → `RunManager.FailRun()` or
`CompletePendingNode()`.

**RunConfig** (`Assets/Resources/RunConfig.asset`): rows 7, nodes/row 2–3, columns 4, weights Level 6 / Items 2 / Discard 1,
seed 0 (random). Levels: Open Space, Narrow Gap, Zigzag, Pillars, Cavern; boss: The Gauntlet (`Layout_Gauntlet`).

### PlayerAndSpaceshipSync (players inside a moving ship)
- `Awake`: `shipInstanceCounter++` (static, never reset → grows every Play session because domain reload is off), clones
  `interiorRoot` to **(0, −500·n, 0)** as `"<ship>_PhysicsWallsOnly"`, strips its SpriteRenderers (and any
  SpaceshipControllers), then **destroys every Collider2D under the live ship's `interiorRoot`**.
- On `PlayerJoinManager.OnPlayerJoined`: creates `<player>_PhysicsProxy` at the static room's spawn point (same layer,
  copied Rigidbody2D settings + CircleCollider2D). The real player becomes **Kinematic**, is parented to the ship, and
  `PlayerMovement`/`SquashAndStretch` are pointed at the proxy body.
- `LateUpdate`: proxy position relative to the static room → visual player `localPosition` inside the ship.
- Consoles (`*Console`, Default-layer triggers) sit **outside** `Interior` on the live ship, so visual players can still
  interact with them.
- **Rule: keep all gameplay (enemies, spawns, pickups, projectiles) above Y = −400.**

---

## 2. Layers & Physics2D

| # | Layer | Used for |
|---|---|---|
| 0 | Default | Level obstacles, cave walls (solid), Goal (trigger), ship consoles (trigger). **Only crash layer.** |
| 1/2/4/5 | TransparentFX / Ignore Raycast / Water / UI | Unity built-ins (unused by gameplay) |
| 6 | Ground | Ship interior floors/walls (live in the hidden static copy at runtime) |
| 7 | Player | Players (visual Kinematic body on the ship + proxy body in the static room) |
| 8 | Spaceship | Ship root: Dynamic RB (mass 10.36, damping 2.75, gravity 0, freeze rot), solid `CircleCollider2D` r **9.65** = the hull |
| 9 | InnerSpaceship | Not used by Spaceship.prefab or Player.prefab (purpose unclear) |
| 10 | ProxySpaceship | Interior colliders that only players collide with |
| 11 | OneWayPlatform | Interior platforms (`PlatformEffector2D`) |
| 12 | Ladder | Interior ladders (triggers) |
| 13 | Enemy | Enemy bodies (solid Dynamic; Kinematic trigger while hull-attached) |
| 14 | EnemyProjectile | Enemy shots (Kinematic triggers) |
| 15 | ShipProjectile | Ship shots (`Bullet.prefab`) and enemy shots reflected by the shield (Kinematic triggers) |
| 16 | Pickup | Drops (Kinematic triggers) |
| 17 | ShipShield | The rotating shield band (`ShieldModule`, Kinematic trigger on its own body) |

**Collision matrix (layers each one ignores):**

| Layer | Ignores |
|---|---|
| 0 Default | 10, 16 |
| 6 Ground | 10, 16 |
| 7 Player | 7, 8, 9, 13–17 |
| 8 Spaceship | 7, 8, 9, 15, 17 |
| 10 ProxySpaceship | 0, 1, 2, 4, 5, 6, 13–17 (collides with Player, Spaceship, 9–12) |
| 11 OneWayPlatform / 12 Ladder | 13–17 |
| 13 Enemy | 7, 9, 10, 11, 12, 14, 16 → collides with **0, 6, 8, 13, 15, 17** (+ built-ins) |
| 14 EnemyProjectile | everything except **0, 6, 8, 17** |
| 15 ShipProjectile | everything except **0, 6, 13** |
| 16 Pickup | everything except **8** |
| 17 ShipShield | everything except **0, 6, 13, 14** (Default, Ground, Enemy, EnemyProjectile) |

**Rules**
- `ShipCrashDetector.crashLayers` on `Spaceship.prefab` = **1 (Default only)**. A *solid* (non-trigger) Default collider
  touching the hull after the 0.5 s grace period → bounce + damage if the ship has a `Damageable` (`Spaceship_Juice`),
  instant `LevelManager.Fail()` if it doesn't (plain `Spaceship`). (Script default is `~0` = everything — a new
  ship that keeps the default would also react to enemies.)
- Triggers never crash the ship (only `OnCollisionEnter2D`/`Stay2D` are checked).
- Never put projectiles, pickups or attached enemies on Default. Projectiles/pickups are always triggers.
- Kinematic triggers that must hit static walls need `Rigidbody2D.useFullKinematicContacts = true` (see `EnemyProjectile_Basic`).
- `Physics2D.queriesHitTriggers = true` project-wide; enemy line-of-sight explicitly ignores triggers.

---

## 3. Component & Inspector guide

Format: **Attach to** · **Inspector** (field = default → effect) · **API**. `RC` = `[RequireComponent]`.

### Combat — `Assets/Scripts/Combat/` (universal; no enemy types)

**`DamageType`** — `[Flags] enum { None=0, Generic=1, Projectile=2, Contact=4, Module=8, Explosion=16 }`. Additive only.
Module = special ship-module weapons (not plain turret bullets).

**`DamageInfo`** — plain struct: `float amount; DamageType type; Vector2? sourcePos; GameObject source;`
ctor `DamageInfo(float amount, DamageType type = Generic, Vector2? sourcePos = null, GameObject source = null)`.
`sourcePos == null` → no knockback.

**`IDamageable`** — `void DealDamage(DamageInfo hit);`

**`DamageUtil`** — `static bool TryGetDamageable(Collider2D col, out IDamageable target)`: checks
`col.attachedRigidbody`'s GameObject first, then `GetComponentInParent`. Every damage dealer uses this.

**`Damageable`** (IDamageable, `[DisallowMultipleComponent]`) — universal HP for enemies, crates, the ship.
- Attach to: the object's root (next to its Rigidbody2D, so `DamageUtil` finds it).
- Inspector: `maxHealth` = 30 · `acceptedTypes` = Everything (−1) → other types are blocked · `destroyOnDeath` = true
  (false for the ship) · `invulnerabilityTime` = 0 → seconds of blocked hits after each hit.
- API: `float Health`, `MaxHealth`, `bool IsDead`, `DamageType AcceptedTypes` · `bool Accepts(DamageType)` ·
  `DealDamage(DamageInfo)` · `Heal(float)` (clamped, no-op when dead) · `Kill()` (ignores filter/i-frames).
- Events: `Action<DamageInfo> OnDamaged` · `Action<DamageInfo> OnDamageBlocked` (wrong type / invulnerable; nothing
  fires once dead) · `Action<float,float> OnHealthChanged` (current, max) · `Action OnDied` (once, before Destroy).
- Order per hit: Health −= amount → OnHealthChanged → OnDamaged → (0 HP) OnDied → Destroy. Static twins: §6.

**`DamageFlash`** (RC Damageable) — tints sprites on hit.
- Inspector: `renderers[]` = empty → all child SpriteRenderers · `flashColor` = white · `flashDuration` = 0.1 ·
  `flashOnBlocked` = true · `blockedColor` = (0.4, 0.8, 1). Restores colors captured in Awake.

**`FailLevelOnDeath`** (RC Damageable) — `OnDied` → `LevelManager.Instance.Fail()` (null-safe). For the ship.

**`EnemyHealthBar`** (RC Damageable) — thin world-space HP bar built at runtime (square sprites) above the object; subscribes
to `Damageable.OnHealthChanged`, shown `showTime` seconds after a hit, hidden at full/0 HP and while `!LevelGate.IsPlaying`.
Does not rotate or scale with the enemy. Inspector: `offset` = (0, 0.9) · `size` = (1, 0.12) · `showTime` = 2 ·
`sortingOrder` = 50 · `backgroundColor` = (0.05, 0.05, 0.05, 0.6) · `lowColor` red · `highColor` green.

**`DeathPop`** (RC Damageable) — on `OnDied` spawns an unparented circle sprite at the object's position that expands and
fades (driven by the internal `DeathPopAnimation`, then destroyed). Inspector: `color` = (1, 0.85, 0.4, 0.9) ·
`duration` = 0.35 · `startSize` = 0.6 · `endSize` = 2.2 · `sortingOrder` = 40.

**`LevelGate`** (static) — `bool IsPlaying` (LevelManager exists and State == Playing) · `Rigidbody2D Ship` (null unless
Playing). Everything that moves/attacks/spawns/collects halts when `!IsPlaying`.

**`ContactDamage`** — damages what it touches (solid or trigger, Enter + Stay), once per cooldown **per target**.
- Inspector: `damage` = 10 · `damageType` = Contact · `targetLayers` = 256 (Spaceship) · `cooldown` = 0.5.
- Skips: disabled component, `!LevelGate.IsPlaying`, other layers, its own Rigidbody2D. Cooldown starts even if the
  target blocks the hit. `sourcePos` = own position.
- API: `float Damage`, `Cooldown` · event `Action<IDamageable, DamageInfo> OnHit`.

**`Projectile`** (RC Rigidbody2D) — straight-flying shot.
- Prefab setup: trigger collider, **Kinematic** RB, gravity 0, `useFullKinematicContacts` on, layer 14 or 15.
- Inspector: `speed` = 12 · `damage` = 10 · `damageType` = Projectile · `hitLayers` = 256 (Spaceship) ·
  `obstacleLayers` = 65 (Default + Ground) · `lifetime` = 4 · `rotateToDirection` = true.
- Behaviour: forces own colliders to trigger; `MovePosition` each FixedUpdate; frozen while not Playing. On trigger:
  owner ignored → `hitLayers`: damage (if damageable) + despawn → `obstacleLayers`: despawn on **non-trigger** only.
- API: `Launch(Vector2 direction, GameObject owner = null)` (call right after Instantiate) · `GameObject Owner`,
  `Vector2 Velocity`, `float Damage`, `bool IsSpent` · event `Action<Projectile, Collider2D> OnImpact` (not on lifetime expiry).
- `Block(Collider2D by)`: stops the shot with no damage (raises `AnyBlocked`, then the impact events).
- `Reflect(Vector2 newDir, GameObject newOwner, int newLayer, LayerMask newHitLayers, float speedMultiplier = 1.25)`: the
  same shot keeps flying as `newOwner`'s, on the new layer; its lifetime restarts. Used by the shield's Hydro-Pulse.
- **`Bullet.prefab`** (ship shots): `Projectile` on **layer 15**, Kinematic trigger, speed 40, damage 10, `hitLayers` =
  Enemy, `obstacleLayers` = Default, lifetime 2.

**`ProjectileLauncher`** — fires `Projectile` prefabs.
- Inspector: `projectilePrefab` · `muzzle` = this transform if empty · `spawnOffset` = 0.7 · `cooldown` = 1.2 ·
  `spreadDegrees` = 0. Owner = GameObject of the parent Rigidbody2D.
- API: `bool TryFire(Vector2 direction)` (false: cooldown / no prefab / not Playing / zero dir) · `bool IsReady`,
  `float Cooldown`, `Vector2 MuzzlePosition`, `float Windup`, `bool IsWindingUp` · event `Action<Projectile> OnFired`.
- **Wind-up telegraph:** `windup` = −1 → uses static `DefaultWindup` (0, but `JuiceCoordinator` sets **0.35 s**; set
  `windup` = 0 for no telegraph). During it `TryFire` returns false; the shot leaves when it ends, in the latest direction passed.

### Enemy — `Assets/Scripts/Enemy/`

Standard enemy root (see `Enemy_Basic.prefab`): layer 13, SpriteRenderer, CircleCollider2D (solid, r 0.5, scale 1.2),
Rigidbody2D (Dynamic, mass 1, damping 1, gravity 0, freeze Z, interpolate) + the components below.
**Target is always the ship** (`LevelManager.Ship`); distances are measured to the **hull** (`ship.ClosestPoint`).

**`EnemyMover`** (RC Rigidbody2D) — dumb steering motor; knows nothing about AI.
- Inspector: `acceleration` = 6 (used when a command passes no accel) · `arriveDistance` = 0.4 · `slowDownDistance` = 1.5.
- API: `Stop(float accel = -1)` · `SetDesiredVelocity(Vector2 v, float accel = -1)` · `MoveTo(Vector2 point, float speed,
  float accel = -1)` · `PauseSteering(float seconds)` · `Rigidbody2D Body`, `bool HasArrived`, `IsMovingToPoint`,
  `Vector2 TargetPoint`, `bool IsSteeringPaused`. (`accel < 0` = default.)
- Zeroes velocity when not Playing. Disable it to hand the body to something else (latching).

**`EnemyBrain`** (RC EnemyMover, execution order −10) — perception + mode: `enum State { Idle, Patrol, Engaged }`.
- Inspector: `detectRadius` = 8 · `loseRadius` = 13 · `useLineOfSight` = true · `lineOfSightMask` = 321 (Default, Ground,
  Spaceship) · `idleTimeRange` = (1, 2.5) · `patrolRadius` = 4 (around spawn) · `patrolSpeed` = 2.5 · `maxPatrolTime` = 6 ·
  `logStateChanges` = false.
- Flow: Idle ⇄ Patrol; ship hull within detect (+ LOS) → Engaged → calls the `EnemyBehavior`; hull beyond lose (unless
  `HoldAggro`) or level not Playing → Patrol.
- API: `State CurrentState` · event `Action<State,State> OnStateChanged` (from, to) · `Rigidbody2D Ship`,
  `float HullDistance`, `Vector2 ClosestHullPoint` (refreshed each FixedUpdate) · `Vector2 Home` · `float DetectRadius`,
  `LoseRadius` · `EnemyMover Mover` · `bool HasLineOfSight()`.
- Uses the **first** `EnemyBehavior` on the GameObject — variants that change behavior must remove the inherited one.

**`EnemyBehavior`** (abstract, RC EnemyBrain) — the plug-in slot for "what this enemy does when engaged".
- Protected: `Brain`, `Mover`, `Body` (Rigidbody2D), `Damageable` (may be null) — set in `protected virtual Awake()`
  (override → call `base.Awake()`).
- Overrides: `virtual OnEngage()` · `abstract TickEngaged()` (every FixedUpdate, only while Playing) ·
  `virtual OnDisengage()` · `virtual bool HoldAggro => false`.

**`ApproachBehavior`** (`Behaviors/`) — fly at the ship, hover near the hull. `speed` = 6 · `acceleration` = 10 ·
`stopDistance` = 1 (0 = ram) · `slowDownDistance` = 3. Subclasses change only the heading by overriding
`protected virtual Vector2 Steer(Vector2 direct)` (unit direction to fly; speed, easing and stopping stay here).

**`ChaseAvoidBehavior : ApproachBehavior`** (`Behaviors/`) — overrides `Steer` to go around obstacles. With a clear line to
the ship it flies straight; when the line is blocked it picks a side (the better-looking one; a random per-enemy side on
a tie, so groups split) and keeps it until the line clears (+`sideHoldTime`). Each step it circle-casts a fan on that side
(`probeAngles` 25–150° from the line, wide enough to slide along walls): a clear probe always beats a blocked one, the
clear probe closest to the ship wins, and with none clear the one that gets furthest. If it moves slower than a quarter
of `speed` for `stuckSwitchTime` it tries the other side. Local only (no pathfinding): rounds pillars, long and diagonal
walls and L-corners, but a dead-end pocket can still hold it. Avoidance fields: `obstacleLayers` = Default (non-trigger
only) · `lookAhead` = 4 (never past the hull) · `probeRadiusScale` = 0.8 · `sideHoldTime` = 0.4 · `turnRate` = 540°/s ·
`stuckSwitchTime` = 1.

**`LatchBehavior`** (`Behaviors/`, RC HullAttacher) — fly in and latch. `speed` = 6 · `acceleration` = 12 ·
`attachReach` = 0.25 · `waitDistance` = 2.5 (hover when refused) · `retryInterval` = 1 · `reattachDelay` = 2.
`HoldAggro` = attached.

**`EnemyKnockback`** (RC Damageable, Rigidbody2D) — on a hit with `sourcePos`: impulse away + `mover.PauseSteering`.
`knockbackImpulse` = 7 · `steeringPause` = 0.3. Skips non-Dynamic bodies.

**`HullAttacher`** (RC Rigidbody2D) — latch onto the hull and ride along (never reparented).
- Inspector: `maxAttachedPerShip` = 4 (0 = unlimited; counts all attached HullAttachers on that ship) ·
  `stackOutward` = false (true: pile on top of an occupied spot; false: slide to the nearest open spot) ·
  `maxSearchSteps` = 24 · `maxStackHeight` = 6 · `occupancyMask` = Enemy · `shakeOffSpeed` = 0 (off) ·
  `shakeOffTime` = 1 · `detachSpeed` = 4.
- While attached: EnemyMover disabled, RB Kinematic, own colliders `isTrigger = true`, position = ship-relative anchor
  using the ship's predicted pose each FixedUpdate. Stays attached when the level ends.
- API: `bool TryAttach(Rigidbody2D ship)` · `Detach()` · `bool IsAttached`, `Rigidbody2D AttachedShip`,
  `Vector2 LocalAnchor`, `bool StackOutward`, `float BodyRadius` · events `Action OnAttached`, `OnDetached` ·
  `ForceDetach(Vector2 velocity, float steeringPause)` (knocked off by the shield) · `static IReadOnlyList<HullAttacher>
  Attached` (everything currently latched, on any ship; loop backwards, `ForceDetach` removes from it).

**`EnemySpawner`** — keeps up to `maxAlive` of **its own** spawns alive (no manager, no pooling).
- Inspector: `entries[]` {`prefab`, `weight` = 1} · `maxAlive` = 4 · `totalToSpawn` = 0 (endless) · `initialDelay` = 1 ·
  `spawnInterval` = 3 (also the delay after a slot frees) · `aroundShip` = false · `spawnRadius` = 6 (around the
  spawner) · `shipRingDistance` = (18, 24) from the hull (ring mode) · `minDistanceFromHull` = 8 ·
  `activationDistance` = 0 (always; else only while the hull is this close) · `clearance` = 0.8 ·
  `blockingLayers` = Default, Ground, Spaceship, Enemy · `placementTries` = 10 · `container` (optional parent).
- Rejects spots at Y ≤ −400, too close to the hull, or overlapping solid colliders. Paused while not Playing.
- API: `int AliveCount`, `SpawnedTotal`, `bool IsFinished` · event `Action<GameObject> OnSpawned`.

**Prefabs** — `Prefabs/Enemies/Enemy_Basic` (30 HP, Approach, DamageFlash, EnemyKnockback, `EnemyHealthBar`, `DeathPop`,
drops 2–3 Light orbs). `Prefabs/Enemies/Enemy_Chaser` (variant of Enemy_Basic, production chaser, orange tint (1, 0.55, 0.15)):
ContactDamage 5 / 0.75 s (targets Spaceship) · EnemyBrain `detectRadius` 14, `loseRadius` 22, `useLineOfSight` off ·
`ChaseAvoidBehavior` (speed 5, `stopDistance` 0 = rams) instead of the inherited ApproachBehavior (removed in the variant) · 30 HP. Its contact
damage needs a `Damageable` on the ship root: `Spaceship_Juice` has one, the plain `Spaceship` doesn't.
Samples in `Prefabs/Enemies/Samples/` (variants of Enemy_Basic, **demo only, not final mobs**): `Enemy_Sample_Rammer`
(ContactDamage 5 / 0.75 s), `Enemy_Sample_Shooter` (DebugShooterBehavior + ProjectileLauncher), `Enemy_Sample_Latcher`
(LatchBehavior + HullAttacher + ContactDamage 3 / 1 s).

**Test-only (`Enemy/Debug/`, EnemyTestScene only):** `DebugDamager` (`damageKey` K, `damage` 10, `radius` 6,
`damageType` Generic; includes triggers, skips own body) · `DebugSelfDamage` (H, 25, Projectile → own Damageable) ·
`DebugResourceReceiver` (IResourceReceiver stub, `capacity` 10, on-screen counter) · `DebugShipDriver` (WASD →
`MovementModule.SetMoveInput`) · `DebugShooterBehavior` (`preferredDistance` 6, `speed` 4, `acceleration` 8,
`requireLineOfSight` true).

### Pickups — `Assets/Scripts/Pickups/`

**`ResourceType`** — `enum { Light = 0 }` (additive only).

**`IResourceReceiver`** — `float Receive(ResourceType type, float amount)` → amount accepted (0 = full / unwanted).
Must live on the ship root (the GameObject with the ship's Rigidbody2D). **No real implementation yet** (§5).

**`Pickup`** (RC Rigidbody2D) — collectible drop.
- Prefab setup: trigger collider, Kinematic RB, gravity 0, layer 16.
- Inspector: `resourceType` = Light · `amount` = 1 · `driftDeceleration` = 6 · `magnetRadius` = 5 (to the hull) ·
  `magnetSpeed` = 16 · `magnetAcceleration` = 40 · `lifetime` = 15 (0 = forever) · `blinkTime` = 3 · `spriteRenderer`.
- Collects on trigger Enter/Stay with the ship → `Receive`; keeps any rejected remainder; destroyed at 0. No receiver →
  one warning, stays. Frozen while not Playing.
- API: `ResourceType ResourceType`, `float Amount`, `Vector2 Velocity` · `Launch(Vector2 initialVelocity)`. Events: §6.
- Looks: `PickupJuice` hides the plain dot and draws a glowing orb about twice its size. The collider doesn't change.

**`DropOnDeath`** (RC Damageable) — on `OnDied` spawns `drops[]` {`prefab`, `chance` = 1, `count` = (1, 1) min–max
inclusive} with `scatterSpeed` = 4 (each 50–100%). Calls `Pickup.Launch` or sets a Dynamic body's velocity.

Prefab: `Prefabs/Pickups/Pickup_Light` (yellow orb, Light ×1). Projectile prefab: `Prefabs/Projectiles/EnemyProjectile_Basic`.

### Spaceship — `Assets/Scripts/Spaceship/`

**`SpaceshipModule`** (abstract) — a ship system driven by a console.
- Protected: `bool currentInteractInput`, `Vector2 currentMoveInput`.
- API: `SetMoveInput(Vector2)` (clamped to length 1) · `SetInteractInput(bool)`.

**`MovementModule : SpaceshipModule`** (RC Rigidbody2D, on the ship root) — `maxSpeed` = 8 (**prefab: 1650**). Each
FixedUpdate: `AddForce(input · maxSpeed · mass · fixedDeltaTime)`. It is really a force scale: 1650 with damping 2.75 →
top speed ≈ 12 u/s, 0 → 9 u/s in 0.5 s, full reverse in 0.8 s.
- **Hydro-Boost:** Interact at the steering console adds `boostImpulse` = 18 (**prefab: 24**) u/s in the steering direction (motion the
  other way is cancelled first; with no input it uses the last direction). `boostCooldown` = 2.5 s.
- API: `Vector2 Thrust` · `bool TryBoost()` · `float BoostCooldown01` (1 = just used, 0 = ready) · `static bool BoostEnabled`.

**`WeaponFire : SpaceshipModule`** (on each `ShipTurret`) — aims and fires `bullet`.
- Inspector (default → `ShipTurret.prefab`): `cooldown` 2 → 0.1 · `force` 0 → 20.1 · `rotationSpeed` 10 → 102.8 (deg/s; **170 on `Spaceship.prefab`**,
  reached after `turnRampTime` 0.14 s) ·
  `centerPoint` (spawn + aim transform) · `minRotation` −50 → −74.5 · `maxRotation` 50 → 74.3 (each turret instance
  overrides these) · `gizmoRadius` 2 · `bullet` (Bullet.prefab).
- Fire: while interact is held and the timer > cooldown → spawns `bullet` at `MuzzlePosition` (`muzzleDistance` = 2.8
  along the barrel, clear of the hull) and calls `Launch` with the ship as owner. `force` is only used if `bullet` has no
  `Projectile`. Aim: move input (in parent space) → clamped local Z angle.
- API: `Transform Muzzle` · `Vector2 AimDirection`, `MuzzlePosition`.

**`ShieldModule : SpaceshipModule`** (`Shield/`, RC Rigidbody2D, PolygonCollider2D, LineRenderer; `ShipShield.prefab`,
layer 17) — a rotating arc just outside the hull. It **unparents itself in `Awake`** and follows the ship on its own body.
- **Shape:** `gap` 1.35 · `thickness` 0.7 · `arcDegrees` 100 · `startAngle` 90 (up). Radius comes from the hull circle: inner
  ≈ 11.0, outer ≈ 11.7 u from the ship's centre.
- **Aim:** `controlMode` **Point** (default): the stick / move keys at its console point it, the short way round at `maxAngularSpeed` 420°/s; below `inputDeadzone` 0.15 it holds its angle. Or Rotate: left/right spins it at `rotateSpeed` 220°/s. Spring `dynamics` (5, 1, 0).
- **Block:** any `Projectile` not fired by the ship is stopped (`Projectile.Block`).
- **Bump:** free (Dynamic) enemies are thrown outward at `bumpSpeed` 8, plus part of the swing speed; their steering pauses.
- **Scrape:** latched `HullAttacher`s the arc sweeps over are flung off (`ForceDetach`, `scrapeSpeed` 9).
- **Wall cushion:** if the arc touches a solid wall (`wallLayers` = Default + Ground), the ship bounces off at 6–14 u/s with **0 damage**.
- **Hydro-Pulse** (Interact at its console): for `pulseDuration` 0.25 s the arc **reflects** enemy shots back as ship shots
  (×1.25 speed, layer 15), and once blasts enemies in front of it (`pulseRange` 4 past the arc, speed 18). `pulseCooldown` 3 s.
- API: `bool TryPulse(bool ignoreCooldown = false)` · `bool Covers(Vector2)` · `static ShieldModule Covering(Rigidbody2D
  ship, Vector2 point)` · `BounceOffWall(point, normal, impactSpeed)` · `Angle`, `AngularSpeed`, `ArcDegrees`,
  `InnerRadius`, `OuterRadius`, `CenterDirection`, `IsManned`, `IsPulsing`, `PulseCooldown01` · `static bool PulseEnabled`.

**`SpaceshipController`** — a console the player operates.
- Attach to: a console GameObject on the ship with a **trigger** collider (found by `PlayerInteract`'s overlap).
- Inspector: `spaceshipController` (the SpaceshipModule; auto `GetComponentInParent` if empty) · `standPoint`
  (player is snapped to its X).
- API: `PlayerInteract CurrentOperator`, `bool IsOccupied`, `Transform VisualTransform` · `bool TryOccupy(PlayerInteract)`
  · `Release()` · `virtual SetMoveInput(Vector2)`, `SetInteractInput(bool)` · `virtual Initialize(SpaceshipModule,
  Transform)` · `SpaceshipModule Module` · protected `virtual OnOperatorEntered/OnOperatorExited` (exit zeroes the module's inputs).

**`PlayerAndSpaceshipSync`** (ship root) — see §1. Inspector: `interiorRoot`, `localSpawnPoint`.
API: `HandlePlayerJoined(GameObject)`.

**Spaceship.prefab wiring:** SteeringConsole → `MovementModule`; Left/Right/Top/Bottom TurretConsole → that turret's
`WeaponFire`. Turrets sit at local (±9.61, 0) / (0, ±9.61). On the root, outside `Interior`: two point `Light2D`s with soft
shadows, both 360° — `VisibilityCone` (blend style 1, the vision mask; carries the `VisionConeSource`) and `Light` (style 0, cold) —
plus `CabinLight` (style 0, warm, no shadows, radius 9.2 = inside the hull), `Searchlight` and 2 fog particle systems. Tune the cave look
here, not on a scene instance. Hull, cabin and console tints are neutral, so the warm light shows.

**`ShipSearchlight`** (RC Light2D, on `Searchlight`) — beam on the hull that swings toward the steering direction. **Looks only** (style 0):
it doesn't change what the crew can see, and it casts no shadows (`VisibilityCone` and `Light` do). Inspector: `power` 1 · `mountRadius` 9.4 · `turnTime` 0.35 · `fadeSpeed` 3.
API: **`float Power` (0–1)**, for the Light storage to drive · `static bool BeamEnabled` (set by `JuiceCoordinator`).

**`Prefabs/Juice/Spaceship_Juice`** — the ship to use in levels: a **variant** of `Spaceship.prefab` that adds `Damageable`
(100 HP, `destroyOnDeath` off, i-frames 0.3 s, all damage types), `FailLevelOnDeath`, `DamageFlash`, `ShipShield` and `ShieldConsole`.

### Level — `Assets/Scripts/Level/`

**`LevelManager`** — one per gameplay scene. Inspector: `ship` (Rigidbody2D) · `resultDelay` = 2 · `startGracePeriod` = 0.5.
API: `static Instance` · `Rigidbody2D Ship` · `LevelState State` (`Playing, Won, Lost`) · `bool IsInGracePeriod` ·
`Complete()` · `Fail()` (both ignored once not Playing) · `sandboxMode` = false (true: no `RunManager` report, so no scene
change) · `static bool ShowResultText` (false while `ShipHud` exists).
Objectives: `IReadOnlyList<LevelObjective> Objectives` · `bool ObjectivesComplete` (true when there are none) · `event OnObjectivesChanged` ·
`Register` / `Unregister`. It never wins by itself: `GoalZone` decides.

**`LevelBootstrap`** (RC LevelManager, order −100) — `nameShowTime` = 2. Spawns the pending node's layout and places the ship.
Without a `RunManager.State.PendingNode` it logs a warning and loads no layout.

**`LevelConfig`** (ScriptableObject, menu *Run/Level Config*) — `string displayName`, `GameObject layoutPrefab`, `string objectiveHint`
(short line under the level name, can be empty).

**`LevelLayout`** — on a layout prefab root: `public Transform shipStart`.

**`LevelObjective`** (abstract) — something to do before the exit opens. Override `Title` (HUD name), `IsComplete`, and as needed `Required` / `Done` (pips),
`NextProgress01`, `LockedHint`, `NextTarget(from)` (where the HUD arrow points). Call `NotifyChanged()` on progress. Registers itself in `Start`.

**`BeaconObjective`** : LevelObjective — put it on the layout root; `required` = how many of the `Beacon`s under it must be lit (there can be spares).

**`Beacon`** (prefab `Levels/Beacon`, look in `BeaconJuice`) — lights up for good after the hull stayed within `reach` (3) of it for `litTime` (3.5 s); drains at
`decayRate` (1 s per second) while away. A straight pass at 12 u/s gives about 2.5 s, so the crew has to stop. No collider, and any added one is forced to
trigger. API: `static All` · `IsLit` · `Charge01` · `Illuminate(dt)` (other light sources; turn `lightByProximity` off) · `ForceLight()` · `OnLit`.

**`GoalZone`** (RC Collider2D) — the exit; forces its collider to trigger. The ship touching it → `Complete()`, unless `IsLocked` (`requiresObjectives` and the
level has unfinished objectives). Locked = dim lights, no particles, and a message above the hull bar on touch. Without objectives it is simply open.

**`ShipCrashDetector`** (RC Rigidbody2D, ship root) — `crashLayers` = ~0 (**prefab: Default only**). On a solid hit after the
grace period, in this order:
1. Ship has no `Damageable` and `instantFailIfNoDamageable` = true → `Fail()` (the original rule).
2. The shield arc covers the contact → shield bounce, 0 damage.
3. Otherwise the hull bounces (`bounceFactor` 1, leaves at 8.5–17 u/s) and takes **15–25 HP**, scaled by impact speed 3.5–12 u/s
   (slower = free, so at top speed any touch flatter than 17° is; `damageCooldown` 0.5 s). The `DamageInfo.source` is the ship itself.

**`LevelDebugKeys`** — debug builds only: F8 = light every beacon, F9 = Complete, F10 = Fail.

Prefabs (`Prefabs/Levels/`):
- **`CaveRock`** — the one building block for cave walls and obstacles: layer Default, solid `PolygonCollider2D` + textured mesh
  (`PolygonTextureClipper2D`, material `CaveRock.mat`) + `ShadowCaster2D` + `CaveDressing`. **Edit only the collider points;** mesh, shadow and dressing follow.
- **`CaveDressing`** (on `CaveRock`, Play Mode only, nothing is saved) — builds one edge strip (`CaveEdge.mat`: broken outline, dark band,
  rim, moss) and one plant mesh (`CaveFlora.mat`) per rock in `Start`. Kelp, grass and tube worms on floors, vines under ceilings, polyps
  on walls, and a polyp colony on the rock next to every loose style-0 point `Light2D`. Skips outlines inside other rocks and stays
  `goalClearance` (15) away from goals. Inspector: `floraDensity` 1. API: `static bool Visible` · `static CollectFloors(List<Vector2>)`.
- **`Goal`** — trigger box + `GoalZone` + beacon: `VisionLight` (style 1, opens the dark around it), `GlowLight` (style 0), pulse and motes.
- `Obstacle` — the old red box (solid, with `ShadowCaster2D`). Only the two test scenes still use it; use `CaveRock` in levels.
- `Layout_*` — `LevelLayout` + ShipStart + `CaveRock` walls and obstacles + Goal + `Enemies` child (`Enemy_Chaser` spawners/instances):
- `Layout_OpenSpace`: 1 spawner, maxAlive 2, total 4.
- `Layout_NarrowGap`: 2 placed chasers waiting past the gap.
- `Layout_Zigzag`: 1 spawner, maxAlive 3, endless, `activationDistance` 20 (wakes as the ship approaches).
- `Layout_Pillars`: 2 spawners (Left/Right), maxAlive 2, total 4 each, `activationDistance` 20.
- `Layout_Cavern`: 2 spawners, maxAlive 2, total 4 each, `activationDistance` 20.
- `Layout_Gauntlet` (boss): 3 spawners, maxAlive 4 each, endless while the ship is within `activationDistance` 16.

### Player — `Assets/Scripts/Player/`

**`PlayerMovement`** (RC PlayerInput, Rigidbody2D) — platforming (coyote time, jump buffer, ladders, one-way drop-through).
Inspector (default → `Player.prefab`): `playerInput`, `rb` · `moveSpeed` 0 → 9 · `jumpForce` 0 → 10 · `dynamics` (2, 0.5, 2) ·
`groundCheck` · `groundCheckRadius` 0 → 0.69 · `groundMask` → Ground · `oneWayPlatformMask` → OneWayPlatform ·
`dropThroughDuration` 0.25 · `ladderMask` → Ladder · `climbSpeed` 5 → 8 · `ladderHorizontalMultiplier` 0.6 → 0.9 ·
`ladderSnapSpeed` 14 · `verticalIntent` 0.5 (push needed to grab a ladder or drop through) · `hangTime` 0 → 0.15 · `jumpBufferDuration` 0 → 0.15.
API: `SetUsingModule(bool)` · `SetPhysicsRigidbody(Rigidbody2D proxy)` · `bool IsGrounded`, `IsClimbing`, `float MoveInputX`.

**`PlayerInteract`** — `playerInput`, `playerMovement` · `interactRadius` 1.5 → **1.96** · `interactableLayer` → Everything.
Interact = occupy the nearest free `SpaceshipController`; Back or moving beyond 1.5 × radius = release.
API: `ReleaseCurrentModule()` · `PlayerInput Input` · `SpaceshipController CurrentModule`, `Focus` (the console Interact would grab).

**`PlayerJoinManager`** — `playerPrefab`, `maxPlayers` (scenes: 4). Join keys: Gamepad Start, Space (P1), Enter (P2),
Right Shift (P3), Numpad Enter (P4); pads and keyboard key sets never block each other. `JoinKeyNames`. API: `public Action<GameObject> OnPlayerJoined` (a field, not an `event`).

**`JoinScreenController`** — any joined player's Interact → `RunManager.StartNewRun()`.

**`InputBindingPreferences`** (static) — saved layouts, one per slot: `Apply(InputActionAsset, int slot)` (clears the overrides, then
loads) · `Save(asset, slot)`. PlayerPrefs `BindingOverrides.P1–P4.v2`; the first load takes over the keys from the old `KeyboardBindingOverrides.v1`.

`Player.prefab`: layer 7, PlayerInput, PlayerMovement, CircleCollider2D r 0.5 (solid), Rigidbody2D Dynamic (mass 1,
gravity 1, freeze rot), PlayerInteract, child `Visuals` with SquashAndStretch (0.1 / 0.15).

### Map — `Assets/Scripts/Map/`
- **Data:** `NodeType { Level, Items, Discard, Boss }` · `MapNode` {id, row, column, type, `List<int> next`, `LevelConfig
  level`} · `MapData` {nodes, rows; `Get(id)`, `Row(r)`, `RowCount`} · `MapGenerator.Generate(RunConfig, seed)`
  (seeded; first row and the row before the boss are always Level; no two non-Level nodes in a row; throws without
  levels/boss).
- **View:** `MapView` (`xSpacing` 2.5, `ySpacing` 2, `jitter` 0.3, `dashSpacing` 0.4, `visuals`, `backgroundColor`,
  `edgeColor`, `tokenMoveTime` 0.5; `Refresh(MapNode)`, `MoveToken(MapNode)`) · `MapNodeView` (`NodeState { Locked,
  Visited, Available, Selected }`) · `MapEdge` · `MapSprites.Circle()/Square()` · `NodeTypeVisuals` (SO: icon + tint per
  type) · `MapCamera` (`size` 5, `smoothTime` 0.3, `lookAhead` 3; `SetTarget`).
- **Input:** `MapCursor` (`Move(int)`, `Confirm()`) · `MapPlayerSpawner` (`mapPlayerPrefab`) · `MapPlayerInput` (on
  `MapPlayer.prefab`: Move left/right, Interact or A / Cross) · `MapDebugView` (F1, debug builds).

### Level graphics & vision cone — `Assets/Rendering/`, `Assets/Scripts/Map/`
- **`VisionConeMaskFeature`** (renderer feature on the URP 2D renderer) — full-screen pass after transparents, before
  post-processing. Replaces everything the vision light doesn't reach with `shadowColor` (very dark navy, alpha 1), whatever its material.
  IMGUI and UI Toolkit draw on top and are not masked. `maskShader` must stay assigned, or builds lose the darkness (§5 #17).
- **`VisionConeSource`** — marker on a vision-cone light (the ship's `VisibilityCone`). The mask runs only on Game cameras while at
  least one is active, so menus, the map and the Scene view are never masked. API: `static bool HasActive`.
- **Light blend styles:** 0 `Multiply` = normal light · **1 `VisionMask`** = what the crew can see (only the red channel is
  read). Any style-1 `Light2D` opens the dark around it.
- **`SpriteVisionMaskedLit`** (`Custom/2D/…`, material `Custom_LightMasked`) — sprite lit by style 0 only, fading to
  `_GlobalShadowColor`. Used by the hull, ladders, all consoles, the turrets and the cave background; `CaveRock.mat` is the same
  shader with the rock texture. No normal maps.
- **`ParticleVisionMaskedLit`** (shader + material) — particle version. `_LitByScene` (1 = shaded, 0 = self-lit),
  `_OutsideConeVisibility` (the full-screen mask still covers it).
- **`ParallaxLayer2D`** — moves a background with `Camera.main` in LateUpdate. `parallaxFactor` (0.5, 0.5): 0 = world-locked,
  1 = camera-locked · `infiniteHorizontal` / `infiniteVertical` wrap (need a SpriteRenderer).
- **`PolygonTextureClipper2D`** (`[ExecuteAlways]`, RC PolygonCollider2D, MeshFilter, MeshRenderer; on `CaveRock`) — builds a textured
  mesh from the polygon collider on load (never saved). In Edit Mode it rebuilds whenever the points or the transform change,
  and copies the outline into the `ShadowCaster2D`. `uvScale` (0.06; **prefab 0.035**) and `uvOffset` are in world space, so
  overlapping rocks join without a seam · `sortingLayerName`, `sortingOrder` (prefab −10) · `RebuildMesh()`.

### Juice — `Assets/Scripts/Juice/`, `Assets/Resources/Juice/`
All feedback hangs off one persistent object. **Scenes need no setup:** `Resources/Juice/JuiceRoot.prefab` spawns before the
first scene and adds its components to the camera, ship, turrets, consoles and players at runtime.
- **`JuiceCoordinator`** — the only place that maps game events (§6) to effects. Kill switch: `static bool Enabled`.
  - Feature toggles (all on): `enableBoost`*, `enableShieldPulse`*, `enableConsoleTether`, `enablePlayerColoredModules`,
    `enableTurretAimSight`, `enableInteriorReactions`, `enableThreatPings`, `enableGoalArrow`, `enableUnderwaterAmbience` (+ `ambienceVolume`
    0.12), `enableSceneFade`, `enableAmbientParticles`, `enableLevelBackdrop`, `enableCaveDressing`, `enableSearchlight`,
    `enableStationHolograms`, `enableDiverCrew`, `enableTurretModels`, `enableHullDetail`, `enableHullDamage`, `enableHydroWake`, `enablePickupGlow`,
    `enableSpeedCamera`, `enableVariedDeaths`, `enableMicroReactions`, `enableMusic` (+ `musicVolume` 0.35), `enableDucking`, `enableLowHullMuffle`,
    `enableCombatFraming`, `enableDepthBiomes` (+ `previewBiome`), `enableMenuStage`, `enablePauseMenu`, `enableControlsHint`. *Changes gameplay, and so does `enemyWindup` (0.35 s).
  - Flip them live on `JuiceRoot` under *DontDestroyOnLoad*; set them on the prefab to keep the choice.
  - `hullSprites`: the ship overlay PNGs in **`Art/Ship/`** (2048 px, 100 px per unit, centred on the ship; cracks 512 px). To restyle the
    hull, overwrite a file or assign another sprite.
- **`JuiceSprites`** — `Get(Shape)`: stations, hologram icons, diver, turret and orb parts, drawn in code into one atlas when `JuiceRoot` starts.
- **`JuiceAudio`** — `Play(Sfx, pos?, volume, pitch)`, `PlaySteady` (ignores slow-mo pitch), `Loop(Sfx, owner, …)` (call every
  frame; stops by itself). Clip source, first match wins: Inspector override → a file in **`Resources/Juice/Sfx/`** named
  after the `Sfx` enum (`Shoot.wav`, `ShipHit.ogg`; names in its README) → **`JuiceSynth`** (30 generated sounds; shots, hits and
  deaths have 3 variants, and your own files can too: `Shoot2.wav`, `Shoot3.wav`). `DuckGain` (music and loops dip under big impacts) ·
  `Muffle()` (call every frame: low-pass on the listener, used below 30 % hull).
- **`JuiceLimiter`** — put on the active `AudioListener` by `JuiceAudio`: a peak limiter, so stacked sounds never clip.
- **`JuiceMusic`** — two loops in step, in scenes with a `LevelManager`: **Calm** always, **Combat** fades in while `ThreatPings.InCombat`.
  Generated by default. **To use real tracks, drop `Calm` and / or `Combat` (`.ogg`, `.wav`) into `Resources/Juice/Music/`**; no code, no wiring.
- **`JuiceCamera`** (added to `Camera.main`, order 1000, after the follower) — `Shake(trauma)`, `Kick(dir, strength)`, `Surge(dir)` (boost),
  `ZoomPunch(amount)`, `Vignette(intensity, color)`. `ShipHud` draws the vignette (above the vision mask), so it does nothing without a HUD.
- **`JuiceCamera.Frame(toward, wider)`**, every frame while something off to the side matters: drifts (x ortho size) and zooms out slowly, eases back by itself.
  `CombatFraming` (`enableCombatFraming`, on) uses it to keep hunting enemies in the picture.
- **`JuiceTime`** — `Hitstop(seconds)`, `SlowMo(scale, seconds)`, `SetPaused(bool)`, `bool Paused`, `ResetTime()`. The only writer of `Time.timeScale`.
- **`CaveBiome`** (ScriptableObject, `Data/Biomes/`, script in `Scripts/Level/`) — the look of a depth zone: water, unseen colour, particles, rock tint and rim, what grows
  (`Kelp`, `Crystal`, `Ember`), cave and ship light colours. `JuiceCoordinator`: `enableDepthBiomes` (on; the map row picks one, in even parts from the first row to the boss), `previewBiome` (shows one in every level,
  live in Play Mode). Defaults = today's look. `CaveBiome.Switch(biome or null)` changes a running level; `CaveBiome.Look` is never null.
- **`MenuStage`** + **`LobbyCards`** (toggle `enableMenuStage`) — the main menu and join screen as a real scene: `Prefabs/Juice/MenuStage` and `LobbyStage`
  (CaveRocks, lights, ship position) are spawned by `JuiceCoordinator`, the scenes themselves are untouched. `static bool Active`. In the lobby the divers run around in the
  ship (`PlayerAndSpaceshipSync`). The join cards (`UI/Juice/Lobby.uxml`) only display `PlayerRoster`; `JoinScreenController.ShowText` = false while they're up.
- **`PauseMenu`** (UI Toolkit, `UI/Juice/PauseMenu.uxml`; toggle `enablePauseMenu`) — Esc, or Start on a joined gamepad, in scenes with a `LevelManager` while Playing.
  Resume, volume and comfort sliders, Abandon Run (`RunManager.FailRun`: new run on the map) and Quit to main menu. Both lose the run and need a second press.
  Restart Level shows only in sandboxes (`LevelManager.IsSandbox`), so nobody can refill the hull for free. Player input and joining are off while it's open. `static bool IsOpen`.
- **`JuiceSettings`** (static) — the players' Master / Effects / Music sliders, saved in PlayerPrefs. `Get`, `Set`, `Gain(Channel)`. Multiplies the mix on `JuiceRoot`.
- **`JuiceSettings.Shake` / `Flashes` / `Rumble`** (0-1, pause menu sliders, saved) — comfort. `JuiceCamera`, `JuiceVfx.Flash`, the red screen edges and `JuiceRumble` already
  follow them, so effects that go through those need nothing extra. Drawing your own flash? Multiply it by `JuiceSettings.Flashes`.
- **`ControlsHint`** (toggle `enableControlsHint`) — keys beside the hull bar in the first level of a run. Entries go away once done, or after 12 s; an unused station
  action comes back once when somebody first sits there.
- **`CrewJuice.MoveLabel` / `InteractLabel` / `BackLabel`** — a diver's own keys as printed on their device (`E`, `RT`, `CROSS`), after rebinding. Cached, refreshed when a
  binding or pad changes, so reading them every frame is free. Writing a prompt? Use these, never a fixed "RT". Without a `CrewJuice`: `ControlsHint.KeyLabel(playerInput, "Interact")`.
- **`JuiceVfx`** — pooled, built in code, no `Light2D`. `Death` (enemies: 3 beats, sized by the sprite's bounds; rings only when heavy:
  over 1.4 units or 90 HP), `Blast` (pushes plants and plankton), `Explosion`, `Impact`, `Burst`, `Motes`, `Bubbles`, `Debris`, `Smoke`,
  `Ring`, `GlowRing`, `Flash`, `Alert`, `Implode`, `ShipBurst` (moves with the ship) + the colour palette. Glow needs Bloom.
- **`JuiceRumble`** — `Player(...)`, `Operator(console, ...)`, `All(low, high, duration)`, `StopAll()`.
- **`ShipHud`** (UI Toolkit, `UI/Juice/`) — hull HP bar (bottom centre), **objectives (top right**, hidden when there are none), locked-exit message (above
  the hull bar), interact prompts, win/lose banners, damage vignette, and the **arrow** that circles the ship while its target is off screen: gold with a dot
  = nearest unlit beacon, mint = the open exit (not in `JuiceTestScene`). Spawned in every scene with a
  `LevelManager`. **The top-left corner is reserved for the Light counter.**
- Added at runtime: `ShipJuice` (hull overlays, jet wake, low-HP alarm, cracks / leaks / sparks below 75 / 50 / 25 % HP), `TurretJuice`
  (turret model, recoil, `Heat01`), `ShieldJuice`, `ConsoleJuice` (terminal + hologram, recharge and heat rings; new station type: add an icon
  in `IconFor`), `CrewJuice` (the diver, under `JuiceBob`), `PickupJuice`, `ThreatPings` (chevrons to latched/engaged enemies; static `Nearest`, `InCombat`), `JuiceAbyss` (real levels: water gradient that gets
  lighter toward the top of the level, light shafts, 2 parallax silhouette layers, mist; everywhere: plankton, bubbles, grit, floor vents;
  `JuiceTestScene` keeps its own opaque gradient), `JuiceFade` (fade-in after each scene load).

### Run — `Assets/Scripts/Run/`
- **`RunManager`** (static): `RunState State` · `RunConfig Config` · event `Action StateChanged` · `StartNewRun()` ·
  `CreateRun()` · `bool CanSelect(MapNode)` · `SelectNode(MapNode)` · `CompletePendingNode()` · `FailRun()` ·
  `bool? TakeLastResult()`.
- **`RunState`**: `seed`, `map`, `currentNodeId` (−1 = start), `visitedNodeIds`, `MapNode PendingNode` ·
  `AvailableNodes()` · `Visit(MapNode)`.
- **`RunConfig`** (SO, *Run/Run Config*): `rows` 7, `minNodesPerRow` 2, `maxNodesPerRow` 3, `columns` 4, `levelWeight` 6,
  `itemsWeight` 2, `discardWeight` 1, `seed` 0, `levels`, `bossLevel`.
- **`PlayerRoster`** (static): `Entries`, `Count`, `Add`, `UsesDevice`, `UsesScheme`, `Spawn`, `SpawnAll`.
  `RosterEntry` {controlScheme, device, slot}. `Add` picks the slot (saved layout): `KeyboardP<N>` = N, gamepads count separately (first pad = 1).
- **`SceneNames`**: `PlayerJoin` = "PlayerJoinScreen", `Map` = "MapScene", `Gameplay` = "SampleScene".
- **`RunResultScreen`** (`showTime` 3) · **`DevBootstrap`** (editor only).

### Utilities / Editor / UI
- `DebugText.Draw(string text, int size, Color color, TextAnchor anchor)` — call from `OnGUI` only.
- `DetachOnAwake` — `keepWorldTransform` = true; unparents on Awake.
- `DynamicsParams` — struct `f` [0.001–12], `z` [0.001–3], `r` [−5–5]; ctor default (2, 0.5, 2). `f` = speed in Hz, `z` = damping
  (below 1 overshoots), `r` = how strongly it reacts at first. Inspector shows a response graph (`Editor/DynamicsParamsDrawer`).
- `V2SecondOrderDynamics` / `V3SecondOrderDynamics` — `(f, z, r, x0)`; `Update(dt, x, xd)`; `ChangeParameters(f, z, r)`.
- `SecondOrderFollower` — `target`, `dynamics` (3, 0.6, 0); smooth-follows in LateUpdate (gameplay camera → ship). Skips frames with `deltaTime` 0 (hitstop).
- `SquashAndStretch` — `rb`, `deformationMultiplier` 0.05, `maxDeformation` 0.5, `dynamics` (5, 0.25, 0);
  `SetPhysicsRigidbody(rb)`.
- `UI/MainMenu/MainMenuController` (RC UIDocument) — `playerControls`; Play → PlayerJoinScreen. Controls page: tabs
  Player 1–4, each a table action | keyboard | gamepad of the `Gameplay` map, saved via `InputBindingPreferences`. A gamepad button already in use is
  swapped; Start or Esc cancels; LB/RB change player, Y resets. The columns say which device they are for: "Keyboard N" is key set N, "Gamepad N" the Nth pad to join. `GamepadButtonBadge` draws a button the way the pad's brand does. `SpaceBackdrop` only draws the background when `MenuStage` is off.

---

## 4. Quick recipes

**Make something damageable / destructible**
1. Root: collider (solid if it should block; layer Default = also counts as a wall for the ship, Enemy = doesn't).
2. Add `Damageable` (set `maxHealth`, optional `acceptedTypes`, `destroyOnDeath`) + `DamageFlash`.
3. Optional: `DropOnDeath`. Anything calling `DamageUtil` / `IDamageable` can now hurt it.

**Make a new enemy (no core code changes)**
1. In `Prefabs/Enemies/`, create a **prefab variant** of `Enemy_Basic` (keeps layer 13, RB, Damageable, Mover, Brain…).
2. Different engaged behavior? Remove `ApproachBehavior` and add one `EnemyBehavior` subclass (only one per enemy):
   ```csharp
   public class MyBehavior : EnemyBehavior {
       public override void TickEngaged() {
           Vector2 toShip = Brain.Ship.position - Body.position;
           Mover.SetDesiredVelocity(toShip.normalized * 5f);
       }
   }
   ```
3. Add actuators as needed: `ContactDamage` (melee), `ProjectileLauncher` + a projectile prefab (ranged),
   `HullAttacher` + `LatchBehavior` (latcher). Tune `Damageable.acceptedTypes` for armored variants (e.g. Module only).

**Add drops to any Damageable**
`DropOnDeath` → entry {`Pickup_Light`, chance, count}. New resource: add a `ResourceType` value and make a variant of
`Pickup_Light` (trigger, Kinematic, layer 16, `resourceType` set). The ship needs an `IResourceReceiver` to collect.

**Build a new spaceship console/module**
1. `class MyModule : SpaceshipModule` using `currentMoveInput` / `currentInteractInput` in Update/FixedUpdate.
2. Put it on the ship (or a child like a turret).
3. Add a console GameObject on the ship **outside `Interior`** with a trigger collider + `SpaceshipController`
   (`spaceshipController` → MyModule, optional `standPoint`).
4. Weapons that hit enemies: use `ProjectileLauncher` + a projectile on layer 15 (`hitLayers` = Enemy) or
   `DamageUtil` overlaps **with triggers on** (attached enemies are triggers). Use `DamageType.Module` for anti-latcher tools.

**Add a new cave level**
1. Duplicate a `Layout_*` prefab (`Layout_Cavern` is the most organic) or start from a root with `LevelLayout`, plus a child
   `ShipStart` assigned to `shipStart`.
2. Shape the cave with `CaveRock` instances: *Edit Collider* on the `PolygonCollider2D` and move the points. **Don't scale rocks, don't
   add a Rigidbody2D, one outline per rock (no holes).** Close the outer walls by overlapping 4 wall rocks.
3. Keep every passage **≥ 25 u** wide (main route about 30): the ship is 19.3 u, about 21.4 u with the shield up. Flow roughly
   bottom → top, because the goal arrow points in a straight line. Avoid deep pockets (chasers have no pathfinding).
4. Place one `Goal` at the end. Its beacon lights and the HUD arrow need no setup. To lock it, add a `BeaconObjective` to the root and `Beacon`
   instances under it, in open water with room for the hull to stop beside them.
5. Enemies: `EnemySpawner` objects in open water (area mode, `activationDistance` about 20) or enemy prefab instances. Stay above Y −400.
6. Create a `LevelConfig` in `Data/Levels/` (displayName + layoutPrefab) and add it to `RunConfig.levels` (or `bossLevel`).
7. Test: press Play in `SampleScene`. `DevBootstrap` picks a random first-row level, so keep only yours in `RunConfig.levels` while testing.

**Add feedback to a game event**
1. Raise a static `Any…` event from the gameplay script (§6 pattern). Never call juice code from gameplay code.
2. Subscribe in `JuiceCoordinator.Subscribe` and call the `Juice…` facades from the handler.

---

## 5. Known integration gotchas & pending hooks

| # | Issue | Status / what to do |
|---|---|---|
| 1–2 | ~~Turret bullets crash the ship / have no logic~~ | **Fixed:** `Bullet.prefab` is a `Projectile` on layer 15, spawned outside the hull. |
| 3 | **Ship HP:** `Spaceship_Juice` has a `Damageable`; the plain `Spaceship.prefab` still doesn't, so it takes no enemy damage and fails on any wall touch. | Use `Spaceship_Juice` in levels, as `SampleScene` does. |
| 4 | **Light resource:** no `IResourceReceiver` on the ship (no ShipLight script yet); pickups stay uncollected and warn once. | Teammate's Light system implements `IResourceReceiver` on the ship root. |
| 5 | **Attached latchers are triggers:** weapons/modules that use non-trigger queries miss them. | Use `ContactFilter2D { useTriggers = true }`; projectiles already use trigger events. |
| 6 | **After level end the ship is `simulated = false`.** | Don't query ship physics unless `LevelGate.IsPlaying` / `State == Playing`. All enemy/pickup/spawner code already halts. |
| 7 | **Y ≤ −400 is the hidden player-physics zone.** | Never spawn or move gameplay objects there. `EnemySpawner` rejects such spots. |
| 8 | **Domain reload disabled:** statics persist between Play sessions. `PlayerAndSpaceshipSync.shipInstanceCounter` is never reset, so the hidden interior goes to −500, −1000, … −5500… | Harmless now; reset new statics with `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`. |
| 9 | `ShipCrashDetector.crashLayers` script default is `~0`; only the prefab value (Default) makes enemies/pickups safe. | Keep the prefab override; check it on any new ship. |
| 10 | ~~`GoalZone` and `LevelDebugKeys` crash without a `LevelManager`~~ | **Fixed:** both check for null. |
| 11 | Gameplay scene needs a run (`LevelBootstrap` reads `PendingNode`, else no layout loads); works in-editor only via `DevBootstrap`. `Fail()`/`Complete()` in any scene end in a scene load after 2 s (EnemyTestScene → MapScene). | Expected; for sandboxes stop Play Mode before 2 s. |
| 12 | Items/Discard map nodes have no content (marked visited instantly). Run end immediately starts a new run on the map. | Pending design. |
| 13 | **Editor input focus:** keyboard input only reaches the game while the Game view is focused (also for scripted key presses). | Click the Game view before testing. |
| 14 | ~~README out of date~~ (hidden interior position, `interiorRoot`, wall hits) | **Fixed:** the README covers playing the game, this file covers the wiring. |
| 15 | Misc: `MovementModule.maxSpeed` is a force scale, not a speed · `PlayerJoinManager.OnPlayerJoined` is a public field (can be overwritten with `=`) · the ship's `ShipCrashDetector` component is named "WeaponConsole" in the prefab (cosmetic) · `PlayerAndSpaceshipSync` strips SpaceshipControllers from the interior copy, but consoles live outside `Interior` (no-op; if a console is ever moved under `Interior`, its collider is destroyed on the live ship and it becomes unusable). | Cleanup candidates. |
| 16 | **The vision mask needs an active `VisionConeSource`.** No source = no darkness (menus, map, and both test scenes, which keep the ship's `VisibilityCone` off). Empty pixels always count as unseen, so a masked scene also needs a backdrop that fills the view (`Background` in `SampleScene`). | A new ship or vision light needs the component; to turn the dark off in a scene, disable `VisibilityCone` and add a Global Light 2D. |
| 17 | **Shaders found only by `Shader.Find` are stripped from builds.** `VisionConeMaskFeature.maskShader` references the mask shader directly, and the build log shows it is packed. | Reference shaders through a serialized field or material. |
| 18 | **`PolygonCollider2D.CreateMesh` returns world-space vertices** when the collider has no Rigidbody2D. `PolygonTextureClipper2D` converts them to local. | Never put a Rigidbody2D on a `CaveRock`: the mesh would shift. |
| 19 | **Two lit materials look different:** `Sprite-Lit-Default` adds the white vision light on top of the normal light; `Custom_LightMasked` doesn't. | Use `Custom_LightMasked` on ship and cave art. |
| 20 | **Unlit VFX don't show through the darkness.** The mask covers the finished image. | Only UI is safe. Put must-see feedback in `ShipHud`. |
| 21 | **The shield isn't in the ship's hierarchy at runtime** (it unparents in `Awake`). | Use `ShieldModule.Covering(ship, point)`, not `GetComponentInChildren`. |
| 22 | **The press that grabs a console is still held** when its module first sees `currentInteractInput`. | Ignore that press, as `MovementModule` and `ShieldModule` do. |
| 23 | **Time scale:** hitstop and slow-mo change `Time.timeScale`, so `deltaTime` can be 0. | Never divide by `deltaTime` unguarded; UI and camera effects use unscaled time. Don't write `timeScale` outside `JuiceTime`. |
| 24 | **LateUpdate order:** follower (0) → `JuiceCamera` (1000) → `ParallaxLayer2D` (1050) → `JuiceAbyss` (1100). | Scripts that need the final camera position run after 1000. |
| 25 | **Sorting:** cave `Background` −95, water backdrop −90 to −86, ambient particles −78 to −76 (−98 to −96 in `JuiceTestScene`), plants −11, `CaveRock` −10, rock edges −9, jet wake −3, jet plumes −2, nozzles −1, hull and its overlays 0–1, ladders, consoles and turrets 2, crew 3 (one `SortingGroup` each), cabin glass 4, effects about 50. Layers with the same order are stacked by a small z step. | Keep new backgrounds at −95 or below. |
| 26 | `SampleScene`'s volume profile has Bloom on (1.24 / 0.5 / 0.7), Tonemapping and SplitToning off. MSAA is 2x, set on the **URP asset** (URP ignores the Quality settings value). | Change MSAA on the asset, not in Quality settings. |
| 27 | Unity 6000.6: `Object.GetInstanceID()` is a compile error and `FindObjectsSortMode` overloads warn. | Key dictionaries by the object; call `FindObjectsByType<T>()`. |
| 28 | **`ShadowCaster2D` also runs in Edit Mode.** A layout open in Prefab Mode, or loaded by a script with `PrefabUtility.LoadPrefabContents` and never unloaded, casts the shadows of its invisible rocks into the Game view (editor only, never in builds). | Close Prefab Mode before playtesting; always pair `LoadPrefabContents` with `UnloadPrefabContents` in a `finally`. |
| 29 | **Drop-through doesn't work on the default keyboard layouts.** It needs down + Jump, but Jump is also the up key, so the two cancel and the player jumps. | Ladders work. With a separate Jump key (main menu > Controls) both can be held. |

### Merge notes for open branches
Checked on 2026-12-17 with trial merges. In shared scripts our additions sit at the end of each class: **keep both sides**.
For scenes and prefabs, take one side and redo the smaller change in the editor.

**`feat/level-objectives`.** The objective system, beacons, exit lock and F8 are already brought over by hand. Don't merge the branch itself: it would replace our cave
layouts with the old ones. All six `Layout_*` have a `BeaconObjective` and their own beacons (2 of 3; Narrow Gap both, The Gauntlet 4 of 5).

**`feat/gamepad-rebind`.** Already brought over by hand (rebinding, D-pad, A / Cross on the map). Don't merge the branch itself: it would bring back the old
`ShipCrashDetector` and a second rumble system. All rumble goes through `JuiceRumble`.

**Light storage.** Implement `IResourceReceiver` on the ship root (#4), draw the counter in the free top-left corner, and dim the beam with `ShipSearchlight.Power` (0–1).

**After any merge that touches `SampleScene`:** `LevelManager` is active, its `ship` and the camera's `SecondOrderFollower` point at the one
`Spaceship_Juice`, and Bloom is still on.

**Colour rule:** red-orange (`JuiceVfx.Danger`) means enemy shot. Don't use it for players or pickups.

### Test sandbox: `EnemyTestScene`
Not in the build. Its ship instance has **scene-only** overrides (Spaceship.prefab is untouched): Damageable (100 HP,
Projectile/Contact/Explosion, i-frames 0), FailLevelOnDeath, DamageFlash, DebugShipDriver (WASD), DebugDamager K
(Generic, r 12) + M (Module, r 18), DebugSelfDamage H, DebugResourceReceiver. Its cave lights are off (a Global Light 2D lights the scene instead). Contains the sample enemies, 5 latchers and
two spawners (`EnemySpawner_Area`; `EnemySpawner_ShipRing` inactive). Enemy-system planning notes live in `.plans/` (local, gitignored).

### Test sandbox: `JuiceTestScene`
Not in the build. `Spaceship_Juice`, arena walls, all sample enemies and a ring spawner; restarts itself after a win or loss.
**F1** opens a clickable list of every key. Most useful: F2 hit ship · F3 kill enemies · F4 win · F5 lose · F6 reload ·
F7 auto-fire · F8 god mode · F10 HP to 25 % · F11 full feature showcase.

---

## 6. Static hooks
Shared scripts raise static events, so a listener needs no reference to the object. Listeners filter by layer themselves.
**Pattern:** `public static event Action<…> AnyX;`, raised with `?.Invoke` and reset to null in a
`[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` method, because domain reload is off. Unsubscribe in `OnDisable`/`OnDestroy`.

| Class | Static events (arguments) |
|---|---|
| `Damageable` | `AnyDamaged`, `AnyBlocked` (damageable, hit) · `AnyDied` (damageable), before Destroy |
| `Projectile` | `AnyLaunched`, `AnyExpired` (shot) · `AnyImpact`, `AnyBlocked` (shot, collider) |
| `ProjectileLauncher` | `AnyWindup` (launcher, seconds) |
| `WeaponFire` | `AnyFired` (weapon, shot) |
| `MovementModule` | `AnyBoosted` (module, direction) · `AnyBoostReady` (module) |
| `SpaceshipController` | `AnyOccupied`, `AnyReleased` (console, player) |
| `ShieldModule` | `AnyBlocked` (shield, point) · `AnyBumped` (shield, enemy body, point) · `AnyScraped` (shield, attacher, point) · `AnyWallBounced` (shield, point, normal, impact speed) · `AnyPulsed` (shield) · `AnyReflected` (shield, shot, point) |
| `EnemyBrain` | `AnyStateChanged` (brain, from, to) |
| `EnemySpawner` | `AnySpawned` (spawner, enemy) |
| `HullAttacher` | `AnyAttached` (attacher) · `AnyDetached` (attacher, knocked off by a shield) |
| `ShipCrashDetector` | `AnyCrash` (collision), instant fail only · `AnyWallBounce` (`WallBounce` {ship, point, normal, speed, damage}) |
| `Pickup` | `AnySpawned` (pickup) · `AnyCollected` (pickup, accepted amount), before Destroy |
| `LevelManager` | `AnyStateChanged` (Won or Lost) · `AnyObjectivesCompleted` (the exit just opened) |
| `Beacon` | `AnyCharging` (beacon), every frame while it charges · `AnyLit` (beacon) |
| `GoalZone` | `AnyLockedBump` (goal, point), once per visit |
| `PlayerMovement` | `AnyJumped` (player) · `AnyLanded` (player, fall speed). Use the visual player's position, never the proxy's |

**Static settings:** `ProjectileLauncher.DefaultWindup`, `MovementModule.BoostEnabled`, `ShieldModule.PulseEnabled` (all three
driven by `JuiceCoordinator`), `LevelManager.ShowResultText`, `JuiceCoordinator.Enabled`.
