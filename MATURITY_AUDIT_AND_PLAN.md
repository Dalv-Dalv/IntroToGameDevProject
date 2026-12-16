# MATURITY_AUDIT_AND_PLAN.md

Visual maturity and game feel audit of `feat/map-graphics-and-juice` @ `3fc33c3`, 2026-12-16, plus a 3-pass polish plan.
Target: *Lovers in a Dangerous Spacetime* in *Subnautica*'s bioluminescent caverns. Nothing was changed for this audit.

**[M]** = measured or seen running in `SampleScene` (`Layout_Cavern`, 1920×1080) · **[C]** = read from code or assets · **[J]** = my judgement.
Audio was judged from code and clip measurements only. I can't listen, so it needs your ears.

**Short version:** the effects layer is close to finished, but everything it decorates is still a placeholder.
Bright neon on top of black emptiness, flat squares and flat circles is what reads as "prototype". Adding more particles won't fix it.

---

## 1. Scorecard

1 = programmer art, 3 = polished jam entry, 5 = promo still.

| Axis | Score | Evidence |
|---|---|---|
| Palette | 2 | Juice has a palette. Consoles are raw blue squares, and the cave lights are pure red (1, 0, 0) |
| Style uniformity | 2 | Photo-textured rock, flat vector ship, neon VFX and primitive circles in the same frame |
| Depth and lighting | 1 | One visible background layer, one round light with the same strength in every direction |
| Silhouettes | 1 | Crew, enemies and Light orbs are all plain circles |
| HUD | 4 | The most finished part of the game |
| Feedback | 3 | Every event has a response, but most look alike and many are too small to see |

---

## 2. Why it looks like a prototype

### 2.1 The background reads as outer space
- **It is almost black.** In the idle frame the average brightness is 7%, and 78% of the screen is under 8% **[M]**.
- **The cave backdrop exists but can't be seen.** `Background` is tinted to 7% **[C]**. `SpriteVisionMaskedLit` then applies the light twice
  (`lerp(black, albedo × light, light)`), so brightness falls with the square of the light **[C]**.
- **The plankton are stars.** Small round turquoise, violet and blue dots that twinkle, over black, with almost no parallax (0.05–0.15) **[M][C]**.
- **Nothing says "water" or "depth".** The vertical gradient and light shafts exist, but only in `JuiceTestScene` **[C]**.
  Levels have no distant silhouettes, no mist, and no difference between up and down.
- **Unseen areas are pure black**, so shadows behind rocks look like holes cut in the picture **[M]**.
- Dark gradients show visible rings (banding), because camera dithering is off **[M]**.
- When the ship moves, drifting bubbles stretch into ovals that look like coins **[M]**.

### 2.2 Rocks are razor-edged cut-outs
- A free-standing rock has only 23 points, so its edges are straight lines 4–5 units long, about 90 px on screen **[M]**.
- The texture is equally bright right up to the edge, then stops. No rim, darkening, moss, rubble or silhouette noise **[M]**.
- Nothing grows or moves on any surface **[M]**.
- The two pure red lights in `Layout_Cavern` turn the rock bubblegum pink, with no visible source **[M]**.

### 2.3 The ship is flat, and its interior is unreadable
- **All six consoles are 1×1 squares**: five identical, one light blue. Nothing shows which one steers, shoots or shields **[M]**.
- **Crew vanish at their station.** A crew circle and a console square have the same size and sorting order (2). Centred on a console,
  the player is completely hidden. This is a bug, not only a style issue **[M]**.
- **Everything that matters is tiny.** At ortho 27.49, one unit is 20 px: crew and consoles are 20 px, Light orbs 9 px **[M]**.
- **Boost and pulse cooldowns aren't shown at the console** **[C]**.
- The hull is two flat blues. No plating, glass, shading or interior light **[M]**.
- **Damage only shows below 30% HP.** From 100 to 31 the ship looks brand new **[C]**.
- Turrets are half a grey circle plus a glow. The recoil animation works, but there is no visible barrel to recoil **[M]**.

### 2.4 Lighting is one even lamp
- Both ship lights are 360° circles **[M]**. Nothing points forward, and inside and outside share the same cold blue.
- The hull, cabin and five of the consoles have **zero red** in their tint, so a warm light can't warm them until those tints change **[C]**.

### 2.5 Pickups
- A Light orb is a flat yellow dot with no pulse, glow or trail **[M]**. It is meant to be the game's key resource.
- The magnet pulls orbs **into the cabin, where they pile up** **[M]**. Nothing on the ship collects them yet (the teammate's Light storage).

---

## 3. Why it feels flat

### 3.1 Movement and camera

| Measured in open water **[M]** | Now | Why it matters |
|---|---|---|
| Rest to 5 / 9 u/s | 0.36 / 1.20 s | Starts well, then crawls to top speed |
| Top speed | 9.9 u/s | About 10% of the screen width per second, in levels 75–190 units long |
| Full reverse to −9 u/s | 1.51 s | Hard to dodge |
| Coasting to a stop | 1.2 s, 4.9 units | Fine, keep it |
| Boost | peaks at 27 u/s, under 12 again after 0.9 s | Good numbers, weak on screen |
| Ship's shift on screen during a boost | 0.25 units (5 px) | The camera is glued to the ship, which hides the speed |

The exhaust is separate bubbles and dots that clump together, not a continuous wake **[M]**.

### 3.2 Combat
- **Most shake can't be seen.** Shake strength is trauma squared, so the maximum movement at 1080p is **[C]**:
  enemy hit **0.08 px** · enemy kill **1.9 px** · ship hit **3.7 px** · wall crash **7.6 px**.
- **The player's hull taking a hit has no hitstop** **[C]**. An enemy kill does (40 ms).
- **Every death is the same donut:** one big coloured ring with a black hole in the middle, whatever died **[M]**.
- **Friend and foe share a colour.** Enemy shots are (1, 0.35, 0.75) and player 2 is (1, 0.32, 0.72), which also tints that player's
  barrel and aim line **[C]**.
- Turrets turn at 103°/s, so a full sweep takes 1.45 s **[C]**. That feels heavy next to 10 shots per second.
- Enemies have no hurt, idle or anticipation shape beyond a tint and a small squash **[M][C]**. New enemy art will solve part of this.

### 3.3 Audio
- **There is no music at all** **[C]**. This is the largest single gap in the whole game.
- One clip per event with ±5% pitch. Held turret fire repeats the same sample many times per second **[C]**.
- Shots last 0.9 s but only 4 can play at once. With 4 turrets firing, each tail is cut off after about 0.1 s **[C]**.
- Nothing ducks: explosions compete with the thruster, hum and alarm at full volume **[C]**.
- `ShipHit` has only 17% of its energy below 120 Hz, against 55–58% for enemy hits and deaths **[M]**. Our own damage sounds lighter than theirs.

### 3.4 What is already good, keep it
The HUD, shield arc and Hydro-Pulse, goal beacon, plasma bolts, boost streaks, shot telegraphs, crew squash and hop, and the event-driven juice structure.

---

## 4. Ground rules for all three passes
- No packages, no new managers. Extend the `Juice*` scripts, and attach visuals at runtime where possible, so prefabs and scenes stay clean.
- One toggle per feature on `JuiceRoot`, like today.
- **Never touched:** `MapScene`, `Scripts/Map/Map*`, enemy prefabs, `Player.prefab`, and the 5 layouts that `feat/level-objectives` edits.
- **Light storage stays open:** we never implement `IResourceReceiver`. The searchlight exposes one `Power` value (0–1) that storage can drive later.
- **Future enemy art stays open:** effects read the enemy's sprite bounds and colour and never assume a circle.
- Each pass ends with the same 14 screenshots, retaken for a before/after comparison.

**Performance budget.** Editor, RTX 3050 laptop, 1080p, MSAA 2x **[M]**:

| | Average | p95 | p99 |
|---|---|---|---|
| Idle | 6.1 ms (164 FPS) | 7.4 ms | 11.1 ms |
| Combat, 14 enemies, all turrets | 12.4 ms (81 FPS) | 15.8 ms | 17.5 ms |

- A heavier test (12 enemies constantly respawning) reached p95 20 ms. The profiler shows the worst spikes are Editor windows redrawing. The game's
  camera render takes about 3 ms, and no game script in the list went over 0.25 ms.
- Idle GPU time is 2.3 ms, so there is room. Combat GPU readings weren't reliable.
- **Limit per pass:** at most +1 ms CPU and +1.5 ms GPU. Final check in a **Windows build on the team's weakest laptop**, not measured yet.

---

## 5. Pass 1: Deep-Sea Atmosphere & Living Caverns

**Goal:** a screenshot with the ship cropped out still reads as a deep-sea cave.

| # | Work | Approach |
|---|---|---|
| 1.1 | **Water, not space** | Extend `JuiceAbyss` to real levels: depth gradient tied to world height (teal above, near-black below), soft light shafts. Raise the `Background` tint |
| 1.2 | **Distance** | 2 parallax layers of misty cavern silhouettes (generated, tiling), plus 1 slow mist layer |
| 1.3 | **Plankton stop being stars** | Fewer dots, drifting in loose clouds with the current, varied shapes. Bubbles stay round |
| 1.4 | **Unseen = deep water** | `VisionConeMaskFeature.shadowColor` from black to very dark navy. Still hides everything |
| 1.5 | **Rock edges** | New `CaveDressing` on `CaveRock.prefab` builds an edge strip mesh: broken outline, dark inner band, thin lit rim, moss on top faces |
| 1.6 | **Life on the rocks** | Same script: kelp and tube worms on floors, hanging vines on ceilings, glowing polyps on walls. One mesh per rock, sway done in the shader, bends as the ship passes |
| 1.7 | **Bubble vents** | 2–4 per level on floor edges, using the existing bubble pool |
| 1.8 | **Warm inside, cold outside** | Warm cabin light limited to the hull, neutral hull and cabin tints, colder outer light |
| 1.9 | **Searchlight (optional)** | Soft forward beam that eases toward the steering direction. Look only, it doesn't change what can be seen |
| 1.10 | **Small fixes** | Dithering on, camera closer (decision 5), `Layout_Cavern` red lights become violet with glowing polyps as their source |

**Files**
- *New:* `Scripts/Level/CaveDressing.cs`, `Scripts/Spaceship/ShipSearchlight.cs`, `Rendering/Shaders/CaveEdge` and `CaveFlora` (`.shader` + `.mat`)
- *Edited:* `JuiceAbyss.cs`, `JuiceCoordinator.cs` (toggles), `CaveRock.prefab`, `Spaceship.prefab` (lights, tints), `Layout_Cavern.prefab`
  (2 lights), `SampleScene` (`Background`, camera), `New Universal Render Pipeline Asset_Renderer.asset` (shadow colour), `GAME_API.md`, `MERGE_GUIDE.md`

**Done when:** under 50% of the idle frame is below 8% brightness (78% now) · no straight rock edge longer than 2 units is visible ·
all 6 layouts are dressed without editing the other 5 · enemies in shadow are still hidden · frame time is within budget.

---

## 6. Pass 2: Ship, Stations, Turrets, Crew & Pickups

**Goal:** someone who has never played can point at the steering console.

| # | Work | Approach |
|---|---|---|
| 2.1 | **Crew never hidden** (first, it's a bug) | Crew sort in front of consoles |
| 2.2 | **Readable stations** | Terminal sprite instead of the square, with a floating hologram icon: helm, turret with a direction arrow, shield arc |
| 2.3 | **Cooldown rings** | Ring around the icon from `BoostCooldown01` and `PulseCooldown01`, with a pop when ready. Turrets show heat |
| 2.4 | **Crew** | Little divers: round helmet, visor with eyes that look where they move, blinking, operating pose. Player colour on the suit. Same collider |
| 2.5 | **Hull** | Overlay layers: plating seams, rivets, rim light, portholes, faint glass sheen over the cabin |
| 2.6 | **Progressive damage** | Cracks, leaks and sparks at 75 / 50 / 25%, placed where hits landed. They fade when healed |
| 2.7 | **Turrets** | Visible housing, barrel and muzzle brake, so the existing recoil shows. Housing follows the aim slightly |
| 2.8 | **Wake** | Continuous ribbon from the active nozzles plus finer bubbles. Wider and brighter while boosting |
| 2.9 | **Light orbs** | Pulsing core, halo and small trail, grow when pulled in, burst on collect. Roughly twice the visual size, same collider |

**Files**
- *New:* `Scripts/Juice/PickupJuice.cs`, `Scripts/Juice/JuiceSprites.cs` (generated icons and shapes), `Art/Ship/` (hull overlay PNGs, decision 6)
- *Edited:* `ConsoleJuice.cs`, `CrewJuice.cs`, `TurretJuice.cs`, `ShipJuice.cs`, `ShieldJuice.cs` (small), `JuiceCoordinator.cs`,
  `Spaceship.prefab` (console and turret tints), `Pickup.cs` (append-only `AnySpawned` and `AnyCollected` events)
- `Pickup_Light.prefab` and `ShipTurret.prefab` stay unchanged.

**Done when:** all 6 stations are told apart in a 1080p screenshot without text · crew are visible at every console · hull state is readable with the HUD hidden.

---

## 7. Pass 3: Game Feel, Combat Punch & Audio Weight

**Goal:** it feels good with the HUD off, and recognisable with the screen off.

| # | Work | Starting values |
|---|---|---|
| 3.1 | **Snappier ship** | Force 1000 → 1650, damping 2.01 → 2.75: top speed about 12, 9 u/s in about 0.5 s. Boost impulse 18 → about 24 to keep its distance |
| 3.2 | **Camera shows speed** | Look-ahead up to 5–6 units, 6–8% zoom-out at speed, lag then catch-up on boost, tiny roll when turning |
| 3.3 | **Visible impact** | Minimum shake per event: enemy hit 1 px (directional), kill 5, ship hit 12, crash 18. Ship hit gets 60 ms hitstop |
| 3.4 | **Varied deaths** | Explosion in 3 beats: flash, burst, lingering glow and debris. Size and shape follow the enemy's bounds. Donut ring only on big kills |
| 3.5 | **Clear colours** | Enemy shots become hot red-orange (decision 7) |
| 3.6 | **Turrets** | Turn speed 103 → about 170°/s with a soft start, heavier muzzle kick |
| 3.7 | **Micro-reactions** | Cabin lights flicker on hits, plants and plankton pushed by blasts, crew brace on boost and look at threats |
| 3.8 | **Music** | Two loops: calm deep pad, and a combat pulse that fades in with engaged enemies |
| 3.9 | **Sound weight** | 3 variants for shots, hits and deaths. Deep layer on `ShipHit`. Ambience and music duck under big impacts. Sound muffles at low HP. Turret tails no longer cut off |

**Files**
- *New:* `Scripts/Juice/JuiceMusic.cs`
- *Edited:* `JuiceCoordinator.cs`, `JuiceCamera.cs`, `JuiceVfx.cs`, `JuiceAudio.cs`, `JuiceSynth.cs`, `ShipJuice.cs`, `CrewJuice.cs`,
  `Spaceship.prefab` (movement), `ShipTurret.prefab` (turn speed, or an override on the ship), `ShipCrashDetector` values if top speed changes

**Done when:** the table in 3.1 is re-measured and meets the new targets · a 4-turret fight has no clipped tails · you approve the mix by ear.

---

## 8. Unity / URP gotchas

| Topic | Rule |
|---|---|
| **Domain Reload is off** | Every new static (caches, events) needs a `SubsystemRegistration` reset. Cached textures and materials are destroyed objects in the next session, so check for null |
| **`HideFlags.DontSave`** | Such objects survive scene loads, so release them in `OnDisable`. `CaveDressing` should build in **Play Mode only**: child objects made in Edit Mode would be saved as overrides in every layout |
| **Runtime materials** | Never change a material asset at runtime, the Editor keeps the change. Use property blocks or copies, and destroy them |
| **`PlayerAndSpaceshipSync`** | It copies `Interior` to Y = −500·n and removes only sprites and consoles from the copy. Lights, particles and scripts under `Interior` would be **duplicated**, and colliders there are **destroyed** on the real ship. Put visuals outside `Interior` |
| **Crew transform** | Overwritten every frame. Animate only below `JuiceBob` |
| **Ship root** | Never rotate, scale or squash it: crew, shield and colliders depend on it, and its rotation is frozen. Tilt the camera instead |
| **Vision mask** | Runs after all transparents and before Bloom, so it hides everything outside the cone, unlit glow included. Only UI escapes. The backdrop must fill the view |
| **Two light styles** | Style 0 lights things, style 1 decides what can be seen. A look-only searchlight must use style 0 |
| **Sorting** | Background layers at −81 or below, ambient −78 to −76, rocks −10, hull 0–2, effects about 50. `Background` is opaque, so new layers go in front of it and it moves further back |
| **LateUpdate order** | Follower 0 → `JuiceCamera` 1000 → `ParallaxLayer2D` 1050 → `JuiceAbyss` 1100. New parallax runs after 1000 |
| **`DamageFlash`** | Restores colours cached in `Awake`. Change console and hull tints in the prefab, not at runtime |
| **Custom 2D shaders** | Need the `Universal2D` pass, and a material reference so builds don't strip them |
| **Shadows** | Each shadowed light costs about 0.2 ms CPU. Cabin light without shadows, searchlight with, nothing else |
| **Overlapping rocks** | Skip edge and plant points that lie inside another rock, or lines appear across solid walls |
| **Hitstop** | `deltaTime` can be 0. Never divide by it |

**Merge risk:** `feat/level-objectives` edits `SampleScene` and the other 5 layouts. Pass 1 changes only `Background` and the camera there, so the overlap is small.
Keep plants away from beacons and goals.

---

## 9. Decisions for you
Bold = my recommendation. **1–5 are needed before Pass 1.**

| # | Question | Options |
|---|---|---|
| 1 | **Depth mood** | **Twilight teal: visible blue-green water, black only at the bottom** · Midnight: near-black, lit only by glow |
| 2 | **Backdrop in real levels** | **Allow it.** `MERGE_GUIDE.md` §6 currently forbids it because Dalv-Dalv owns the background, so they should agree first |
| 3 | **Unseen areas** | **Very dark navy** · Keep pure black. Also Dalv-Dalv's call |
| 4 | **Searchlight** | **Look only** · Real mechanic (smaller round vision, long forward beam): more tension, but changes level balance · Skip |
| 5 | **Camera distance** | **Ortho 27.5 → 23**: crew and consoles 20% bigger, and most of the black side edges leave the screen. Cost: 16% less view ahead · Keep |
| 6 | **Ship and crew art** (Pass 2) | **Icons and crew generated in code, hull overlays as a few PNGs** · All in code · A teammate draws them |
| 7 | **Enemy shot colour** (Pass 3) | **Hot red-orange, for danger only** · Keep pink and change player 2's colour |
| 8 | **Ship top speed** (Pass 3) | **About 12** · Keep 10 and only improve acceleration |
| 9 | **Music** (Pass 3) | **Free-licence files dropped into the project**, usually better than generated music · Generated in code, like the sounds |

**Order:** Pass 1 → 2 → 3, one per session, each committed once verified. Bring 2.1 (hidden crew) into Pass 1, since it's a small sorting fix.
**If time runs short, cut in this order:** 1.9, 3.7, 1.7, 2.5. Don't cut 1.1, 1.5, 2.2 or 3.8.

**Outside this plan:** `MapScene` is beige with grey dots, and the main menu shows stars and a planet. Both will clash with the new look and
belong to teammates. Tell them the direction early.
