# MERGE_GUIDE.md: `feat/map-graphics-and-juice` → `main` (≈ 2 minutes)

This branch combines `feat/juice-and-shield`, `map-and-graphics` and `feat/better-enemies`, plus the cave levels built on top of them.

## What this branch touches
- **New (juice + shield):** `Scripts/Juice/**`, `Scripts/Spaceship/Shield/**`, `Prefabs/Juice/**`, `Resources/Juice/**`, `Art/Juice/**`, `Art/Ship/**`,
  `UI/Juice/**`, `Scenes/JuiceTestScene*`.
- **New (caves):** `Assets/Rendering/**` (vision mask, masked shaders, `VisionConeSource`, `CaveRock.mat`), `ParallaxLayer2D`,
  `PolygonTextureClipper2D`, `Prefabs/Levels/CaveRock`, `Layout_Cavern` + `Data/Levels/Level_Cavern`, `Art/Levels/**`.
- **Changed, can conflict:**
  - `SampleScene`: old cave art removed, ship is `Spaceship_Juice`, `LevelManager` active, Bloom on.
  - `Spaceship.prefab`: cave lights, fog, masked materials.
  - All 5 older `Layout_*` prefabs (resized, red boxes → `CaveRock`), `Goal.prefab` (beacon), `Obstacle.prefab`, `RunConfig.asset`.
  - `EnemyTestScene`: lighting only (cave lights off, Global Light 2D added), so the sandbox stays fully lit.
  - URP asset + renderer (vision mask feature, MSAA 2x), `QualitySettings` (uses that asset), layer **17 `ShipShield`** in
    `TagManager` / `Physics2DSettings`.
- **Shared scripts, append-only edits:** `Damageable`, `Projectile`, `ProjectileLauncher`, `WeaponFire`, `MovementModule`,
  `SpaceshipController`, `PlayerMovement`, `PlayerInteract`, `EnemyBrain`, `EnemySpawner`, `HullAttacher`, `LevelManager`,
  `ShipCrashDetector`, `SecondOrderFollower`, `Pickup` (`AnySpawned`, `AnyCollected`) (new members at the end of each class + one-line `?.Invoke`s), `Prefabs/Bullet.prefab`.
- **Enemies:** `Enemy_Basic`, `Enemy_Chaser`, `DeathPop`, `EnemyHealthBar` and `ChaseAvoidBehavior` come unchanged from `feat/better-enemies`.
- **Menus and lobby:** `UI/MainMenu/MainMenu.uxml` + `.uss`, `MainMenuController`, `JoinScreenController` and `PlayerRoster` (an unplugged gamepad no longer throws).
  The scenes `MainMenu` and `PlayerJoinScreen` are unchanged: their deep-sea stage is spawned at runtime (`Prefabs/Juice/MenuStage`, `LobbyStage`).
- **New (polish):** `Data/Biomes/**`, `Scripts/Level/CaveBiome`, pause menu, controls hint, combat framing, master limiter. No scene holds any of them.
- **Never touched:** `MapScene`, the `MainMenu` and `PlayerJoinScreen` scenes, `Player.prefab`, `ShipTurret.prefab`, pickup prefabs, the rest of `Scripts/Pickups`, Light system, Build Settings.

**Open branches that will conflict**
- `feat/level-objectives`: edits the same 5 `Layout_*` prefabs, `GoalZone`, `LevelBootstrap` and `LevelDebugKeys`, with positions for the
  **old small layouts**. Don't auto-merge. Keep our layouts and place the objectives again by hand.
- `feat/gamepad-rebind`: conflicts in `ShipCrashDetector`. Keep our wall-bounce version, and keep only one rumble system (`JuiceRumble`).

## Steps
1. **Merge `main` into the branch first** (`git checkout feat/map-graphics-and-juice && git merge main`).
   In the append-only scripts, **keep both sides** (their changes + our block at the end of the class). For scenes and prefabs,
   take one side and redo the smaller change in the editor.
2. **The ship is already wired:** `SampleScene` uses `Prefabs/Juice/Spaceship_Juice` (a variant, so changes to `Spaceship.prefab` flow in).
   If a merge touches that scene, check that `LevelManager` is active, its `ship` and the camera's `SecondOrderFollower` target point at
   that ship, and no second ship came back. New level scenes should use `Spaceship_Juice` too.
3. **Nothing else to wire.** `JuiceRoot` bootstraps itself in every scene; enemies (layer 13 + `Damageable`), turrets,
   consoles, players and the combat HUD get juice at runtime. Real sounds: drop `Shoot.wav`, `ShipHit.ogg`, … into
   `Resources/Juice/Sfx/` (names = the `Sfx` enum).
4. **Tell Teammate 3:** enemy shots now have a **0.35 s telegraph wind-up** (`ProjectileLauncher.DefaultWindup`, set by
   `JuiceCoordinator.enemyWindup`; per-launcher `windup` overrides it, 0 = old behavior). `HullAttacher` gained
   `Attached`, `ForceDetach`, `AnyAttached/AnyDetached`; `EnemyBrain` gained `AnyStateChanged`.
5. **Tell Teammate 4:** the HUD keeps the **top-left corner free** for the Light counter (HP bar is bottom centre,
   its own `UIDocument` / `UI/Juice/JuicePanelSettings`). The Light storage can dim the ship's beam with
   `ShipSearchlight.Power` (0–1, on the ship's `Searchlight` child).
6. **Background & lighting (Dalv-Dalv's map/vision-cone work wins):**
   - **Deep-sea look (Pass 1):** real levels now get a see-through water backdrop from `JuiceAbyss` (gradient, light shafts, distant
     silhouettes, mist) **in front of** the `Background`, which still shows through. It is built at runtime and never saved. Off switch:
     `JuiceRoot` > `JuiceCoordinator` > **Enable Level Backdrop**. For it, `SampleScene`'s `Background` moved to sorting order −95 and its tint
     went from 0.07 to (0.36, 0.42, 0.48). `JuiceTestScene` keeps its own opaque gradient.
   - `SampleScene`'s camera is at **ortho 24** (was 27.49) with **dithering on**. 23 left under one hull length of view when flying up.
   - Unseen areas are very dark navy instead of black: `VisionConeMaskFeature` > `shadowColor` (0.03, 0.06, 0.11). Keep alpha at 1.
   - The transparent ambient particles (marine snow, plankton, bubbles, streaks, floor vents) stay on in every gameplay scene, above the
     `Background` and behind the rocks. Off switch: `Resources/Juice/JuiceRoot` > `JuiceCoordinator` > **Enable Ambient Particles**.
   - The neon glow (shield, bolts, explosions, HUD-adjacent VFX) needs **Bloom**, which is on in
     `SampleScene/Global Volume Profile`: threshold **1.24**, intensity **0.5**, scatter **0.7** (Tonemapping and SplitToning off).
     If a merge turns it off, everything still works but reads flat.
   - `Spaceship_Juice` is a **variant** of `Spaceship.prefab`, so the cave lights (`VisibilityCone`, `Light`), the fog particles
     `CabinLight`, `Searchlight` and the `Custom_LightMasked` materials flow into it automatically. Tune them on `Spaceship.prefab`, not on a scene instance.
     The variant only adds the shield, its console, `Damageable`, `FailLevelOnDeath` and `DamageFlash`. Re-check that its
     overrides list contains nothing else after the merge.
   - **World-space juice VFX are masked outside the vision cone.** `VisionConeMaskFeature` blacks out the finished image wherever
     the cone can't see, so unlit/additive materials make no difference: explosions, bolts, shield sparks and threat pings
     behind a wall or out of range stay hidden, by design. Only overlay UI (the ship HUD, `OnGUI` text) always shows. That is
     why `ShipHud` draws the red damage vignette.
   - The mask only runs on Game cameras while a `VisionConeSource` is active (it sits on the ship's `VisibilityCone`). Scenes
     without one (`MainMenu`, `MapScene`, both test scenes) and the Scene view are never masked. To turn the darkness off in a
     scene, disable that object and add a Global Light 2D.
   - **Every masked scene needs a backdrop that fills the view** (`SampleScene`'s `Background` does). Empty pixels always count as
     unseen, so without one they turn black and sprites get visible square edges.
   - The renderer's `VisionConeMaskFeature` > **Mask Shader** must stay assigned, or builds strip the shader and lose the darkness.
   - MSAA is **2x**, set on `Settings/New Universal Render Pipeline Asset`, not in Quality settings.
7. **Cave levels:** walls and obstacles are `CaveRock` instances. Edit only the `PolygonCollider2D` points; the rock mesh and its
   `ShadowCaster2D` follow by themselves. In Play Mode `CaveDressing` (on `CaveRock.prefab`) adds broken mossy edges and plants, so **no
   `Layout_*` prefab needs an edit** and rocks merged from other branches are dressed too (off switch: **Enable Cave Dressing**).
   `Layout_Cavern`'s two red lights are now violet and sit on rocks, where polyp colonies grow as their source. Never scale a rock or give it a Rigidbody2D. Each `Goal` has a light beacon, and the HUD shows
   a mint **goal arrow** while it is off screen (`JuiceCoordinator.enableGoalArrow`). To add a level: `GAME_API.md` §4, *Add a new cave level*.
8. **Walls no longer kill on touch:** with `Spaceship_Juice` (it has a `Damageable`), the hull bounces off walls and loses
   15–25 HP, and a shield arc facing the wall bounces it for free. The plain `Spaceship` (no `Damageable`) keeps the instant
   fail. Tuning: `ShipCrashDetector` and `ShieldModule` Inspector fields. Layer 17 now also collides with Default (0) and Ground (6).
9. **New moves on Interact** (they work in every scene, also with the plain `Spaceship`):
   - **Hydro-Boost** at the steering console. Append-only block at the end of `MovementModule` (`TryBoost`, `BoostCooldown01`,
     `AnyBoosted`, `AnyBoostReady`; Inspector: `boostCooldown` 2.5 s, `boostImpulse` 24 u/s on the prefab). The thrust code is unchanged.
     The plain `Spaceship` still fails the level on any wall touch; `Spaceship_Juice` bounces instead.
   - **Hydro-Pulse** at the shield console (`ShieldModule`, ours). It uses the new `Projectile.Reflect(...)`, appended to the end
     of `Projectile`: the shot keeps flying as the ship's own (layer 15, hits layer 13). Nothing else in `Projectile` changed.
10. **Feature toggles:** `Resources/Juice/JuiceRoot` > `JuiceCoordinator` > **Feature toggles**, one checkbox each (all on):
   `enableBoost`, `enableShieldPulse` (these two change gameplay), `enableConsoleTether`, `enablePlayerColoredModules`,
   `enableTurretAimSight`, `enableInteriorReactions`, `enableThreatPings`, `enableGoalArrow`, `enableUnderwaterAmbience` + `ambienceVolume`, `enableSceneFade`,
   `enableLevelBackdrop`, `enableCaveDressing`, `enableSearchlight`, `enableStationHolograms`, `enableDiverCrew`, `enableTurretModels`,
   `enableHullDetail`, `enableHullDamage`, `enableHydroWake`, `enablePickupGlow`, `enableSpeedCamera`, `enableVariedDeaths`,
   `enableMicroReactions`, `enableMusic` + `musicVolume`, `enableDucking`, `enableLowHullMuffle`, `enableMenuStage`, `enablePauseMenu`,
   `enableControlsHint`, `enableDepthBiomes` (looks only: Kelp Trench → Crystal Reef → Volcanic Rift by map row) and `enableCombatFraming`
   (the camera widens up to 16 % and drifts toward hunting enemies).
   The ship, crew, turret and pickup visuals are all attached at runtime: the plain squares and circles you see in the prefabs are only hidden in Play Mode.
   In Play Mode, flip them on the `JuiceRoot` under *DontDestroyOnLoad*; to keep a choice, set it on the prefab.
   `enableSceneFade` also fades **in** the menu and map (`sceneLoaded` only; `RunManager` and the menu code are untouched).
11. **Game feel (Pass 3), values that changed:**
   - `Spaceship.prefab`: `maxSpeed` 1000 → 1650, damping 2.01 → 2.75, `boostImpulse` 18 → 24 (top speed 10 → **12 u/s**), turrets 103 → **170°/s**
     (an override per turret; `ShipTurret.prefab` is unchanged), wall bounce 8.5–17 u/s, wall damage from 3.5 u/s. `ShieldModule`'s wall bounce follows.
     `EnemyTestScene` overrides the ship's damping, so that override went from 2 to 2.75.
   - **Red-orange means enemy shot** (`JuiceVfx.Danger`, also the tint of `EnemyProjectile_Basic`). Don't use it for players or pickups.
   - **Music:** drop `Calm` / `Combat` (`.ogg`, `.wav`) into `Resources/Juice/Music/` to replace the generated loops. It plays only in scenes with a `LevelManager`.
   - `WeaponFire`: the turn-speed line now goes through `TurnSpeed(...)` (soft start). If a merge conflicts there, keep ours.
12. **Smoke test** (SampleScene, then MainMenu → Map → Level): shoot, get hit, boost, shield scrape, pulse a shot back, bounce off a wall (hull and shield), pause (Esc), Abandon Run, win, lose. Expect no console
   errors, only one AudioListener, and `Time.timeScale == 1` after each result screen.

Sandbox extras: `JuiceTestScene` **F11** plays a ~25 s choreographed showcase of every feature (Shift+F11 also records
frames to `Temp/JuiceShowcase/` for ffmpeg; `demo_showcase.mp4` is never committed).

Kill switch if anything misbehaves: `JuiceCoordinator.Enabled = false` (gameplay is unaffected except the shield/turret fixes).
