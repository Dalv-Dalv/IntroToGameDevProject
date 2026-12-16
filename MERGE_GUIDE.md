# MERGE_GUIDE.md: `feat/juice-and-shield` → `main` (≈ 2 minutes)

## What this branch touches
- **Ours (new):** `Scripts/Juice/**` (incl. `ThreatPings`, `JuiceFade`), `Scripts/Spaceship/Shield/**`, `Prefabs/Juice/**`, `Resources/Juice/**`,
  `Art/Juice/**`, `UI/Juice/**`, `Scenes/JuiceTestScene*`, `JUICE_AND_SHIELD_PLAN.md`, this file.
- **Shared, append-only edits:** `Damageable`, `Projectile`, `ProjectileLauncher`, `WeaponFire`, `MovementModule`,
  `SpaceshipController`, `PlayerMovement`, `PlayerInteract`, `EnemyBrain`, `EnemySpawner`, `HullAttacher`,
  `LevelManager`, `ShipCrashDetector`, `SecondOrderFollower` (new members at the end of each class + one-line `?.Invoke`s),
  `Prefabs/Bullet.prefab`, layer **17 `ShipShield`** in `TagManager.asset` / `Physics2DSettings.asset`.
- **Never touched:** `SampleScene`, `MapScene`, menus, `Spaceship.prefab`, `Player.prefab`, `ShipTurret.prefab`,
  enemy/level/pickup prefabs, `Scripts/Map`, `Scripts/Pickups`, Light system, Build Settings.

## Steps
1. **Merge `main` into the branch first** (`git checkout feat/juice-and-shield && git merge main`).
   Only the append-only hook files can conflict. Resolve by **keeping both sides** (their changes + our block at the end of the class).
2. **Wire the ship into `SampleScene`** (the only scene edit, do it once in the editor):
   - Replace the `Spaceship` instance with `Prefabs/Juice/Spaceship_Juice` (a variant of `Spaceship.prefab`, so
     Light-storage changes to the base flow in automatically). Or, once Teammate 4's ship changes are merged, apply the
     variant's overrides onto `Spaceship.prefab` together.
   - Re-link `LevelManager.ship`, the camera's `SecondOrderFollower` target, and any other scene reference to the old ship.
   - Do the same in every level scene/prefab that spawns its own ship.
   - ⚠️ On `main`, SampleScene's **`LevelManager` object is saved inactive**. Re-enable it, or levels (and all the juice) never start.
3. **Nothing else to wire.** `JuiceRoot` bootstraps itself in every scene; enemies (layer 13 + `Damageable`), turrets,
   consoles, players and the combat HUD get juice at runtime. Real sounds: drop `Shoot.wav`, `ShipHit.ogg`, … into
   `Resources/Juice/Sfx/` (names = the `Sfx` enum).
4. **Tell Teammate 3:** enemy shots now have a **0.35 s telegraph wind-up** (`ProjectileLauncher.DefaultWindup`, set by
   `JuiceCoordinator.enemyWindup`; per-launcher `windup` overrides it, 0 = old behavior). `HullAttacher` gained
   `Attached`, `ForceDetach`, `AnyAttached/AnyDetached`; `EnemyBrain` gained `AnyStateChanged`.
5. **Tell Teammate 4:** the HUD keeps the **top-left corner free** for the Light counter (HP bar is bottom centre,
   its own `UIDocument` / `UI/Juice/JuicePanelSettings`). Juice never uses `Light2D`.
6. **Background & lighting (Dalv-Dalv's map/vision-cone work wins):**
   - The opaque teal abyss gradient + light shafts are a **JuiceTestScene-only placeholder**. In `SampleScene` and every
     real level, juice never creates a backdrop, so the `ParallaxLayer2D` backgrounds, cave walls and Light2D
     vision cone are never covered or tinted.
   - The transparent ambient particles (marine snow, plankton, speed-streak bubbles) stay on in every gameplay scene.
     One click turns them off: `Resources/Juice/JuiceRoot` > `JuiceCoordinator` > **Enable Ambient Particles**.
     Decide together whether they suit the cavern map.
   - The neon glow (shield, bolts, explosions, HUD-adjacent VFX) needs **Bloom**, which is on in
     `SampleScene/Global Volume Profile`: threshold **1.24**, intensity **0.5**, scatter **0.7** (Tonemapping and SplitToning off).
     If a merge turns it off, everything still works but reads flat.
   - `Spaceship_Juice` is a **variant** of `Spaceship.prefab`, so the cave lights (`VisibilityCone`, `Light`), the fog particles
     and the `Custom_LightMasked` materials flow into it automatically. Tune them on `Spaceship.prefab`, not on a scene instance.
     The variant only adds the shield, its console, `Damageable`, `FailLevelOnDeath` and `DamageFlash`. Re-check that its
     overrides list contains nothing else after the merge.
   - **World-space juice VFX are masked outside the vision cone.** `VisionConeMaskFeature` blacks out the finished image wherever
     the cone can't see, so unlit/additive materials make no difference: explosions, bolts, shield sparks and threat pings
     behind a wall or out of range stay hidden, by design. Only overlay UI (the ship HUD, `OnGUI` text) always shows. That is
     why `ShipHud` draws the red damage vignette.
   - The mask only runs on Game cameras while a `VisionConeSource` is active (it sits on the ship's `VisibilityCone`). Scenes
     without one (`MainMenu`, `MapScene`, `JuiceTestScene`) and the Scene view are never masked. To turn the darkness off in a
     scene, disable that object and add a Global Light 2D.
7. **Walls no longer kill on touch:** with `Spaceship_Juice` (it has a `Damageable`), the hull bounces off walls and loses
   15–25 HP, and a shield arc facing the wall bounces it for free. The plain `Spaceship` (no `Damageable`) keeps the instant
   fail. Tuning: `ShipCrashDetector` and `ShieldModule` Inspector fields. Layer 17 now also collides with Default (0) and Ground (6).
8. **New moves on Interact** (they work in every scene, also with the plain `Spaceship`):
   - **Hydro-Boost** at the steering console. Append-only block at the end of `MovementModule` (`TryBoost`, `BoostCooldown01`,
     `AnyBoosted`, `AnyBoostReady`; Inspector: `boostCooldown` 2.5 s, `boostImpulse` 18 u/s). The thrust code is unchanged.
     The plain `Spaceship` still fails the level on any wall touch, so boosting is risky until step 2 (`Spaceship_Juice` bounces instead).
   - **Hydro-Pulse** at the shield console (`ShieldModule`, ours). It uses the new `Projectile.Reflect(...)`, appended to the end
     of `Projectile`: the shot keeps flying as the ship's own (layer 15, hits layer 13). Nothing else in `Projectile` changed.
9. **Feature toggles:** `Resources/Juice/JuiceRoot` > `JuiceCoordinator` > **Feature toggles**, one checkbox each (all on):
   `enableBoost`, `enableShieldPulse` (these two change gameplay), `enableConsoleTether`, `enablePlayerColoredModules`,
   `enableTurretAimSight`, `enableInteriorReactions`, `enableThreatPings`, `enableUnderwaterAmbience` + `ambienceVolume`, `enableSceneFade`.
   In Play Mode, flip them on the `JuiceRoot` under *DontDestroyOnLoad*; to keep a choice, set it on the prefab.
   `enableSceneFade` also fades **in** the menu and map (`sceneLoaded` only; `RunManager` and the menu code are untouched).
10. **Smoke test** (SampleScene, then MainMenu → Map → Level): shoot, get hit, boost, shield scrape, pulse a shot back, bounce off a wall (hull and shield), win, lose. Expect no console
   errors, only one AudioListener, and `Time.timeScale == 1` after each result screen.

Sandbox extras: `JuiceTestScene` **F11** plays a ~25 s choreographed showcase of every feature (Shift+F11 also records
frames to `Temp/JuiceShowcase/` for ffmpeg; `demo_showcase.mp4` is never committed).

Kill switch if anything misbehaves: `JuiceCoordinator.Enabled = false` (gameplay is unaffected except the shield/turret fixes).
