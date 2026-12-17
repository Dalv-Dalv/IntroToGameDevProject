# Good morning. Here's the night.

**Watch these first:** `Builds/demo_overnight_lab.mp4` (50 s: menu, lobby, biomes, creatures, boss) and `Builds/demo_night_two.mp4` (51 s: map mockup, Chaser, lance,
wreck, boss level). Both are 9.2 MB, small enough for Discord.
**Then play:** `Assets/Scenes/DeepSeaPrototypesScene.unity`, press Play, then **6** for the boss. **F1** lists everything else.
**Then read:** `07_PLAYTEST_DATA.md`. It's the most important thing I found: **a bot crew flies all six real levels in 73 seconds and never loses.**

Everything is on the local branch `exp/overnight-lab`. Nothing was pushed, and `feat/map-graphics-and-juice` is untouched.

---

## What I'd do with it

1. **Make the levels stop the crew.** Nothing else matters as much. Try the menu **Lumens > Play The Long Descent** for what gates and a wreck do, and
   `08_BUILD_A_LEVEL.md` for building more like it.
2. **Take the real-game part today.** Pause menu, playable lobby, new main menu, biomes (off), and the fixes. It's finished and tested.
3. **Show the boss** (menu **Lumens > Play The Leviathan's Lair**, now a real level) **and the angler to the team** before deciding anything else. They answer "what is this game missing?" better than a document.
4. **Show the map mockup** (`MapMockupScene`) to whoever owns the map. It's only a look, nothing in `MapScene` changed.

## Decisions I need from you
- **"Return to map" in the pause menu is free.** A crew about to die can just leave. Is that fine, or should it cost something?
- **Biomes by depth:** they're off. Switch on *Enable Depth Biomes* on `JuiceRoot` if you like them.
- **Combat framing** is off. The camera widens a little toward enemies at the edge. In my test, shots fired from outside the picture dropped from 6 of 24 to 0. Tick
  *Enable Combat Framing* on `JuiceRoot` and see if you like the movement.
- **The Chaser's new look** is off, because it's a teammate's enemy. Tick *Enable Chaser Look* on `JuiceRoot` and show them.
- **Does hull damage carry over between levels?** Most balancing waits for that answer (design bible, 2.6).

---

## Rating

| What | Verdict | Why |
|---|---|---|
| Playable lobby + main menu | **Keep** | Biggest visible jump. Divers drop into the real ship and run around while others join |
| Pause menu + volume sliders | **Keep** | Was simply missing |
| Shake, flashes, rumble sliders | **Keep** | Some people can't play without them. At 0 the camera never jolts and brightness jumps are 65 % smaller (not a medical guarantee) |
| Combat framing | **Keep** | Nobody gets shot from off screen. Off until you've felt it |
| Controls hint | **Keep** | Everybody sees their own keys, and each one leaves once used |
| Volcanic Rift biome | **Keep** | The strongest of the three |
| Kelp Trench biome | **Keep** | Same as today's look |
| Crystal Reef biome | **Tweak** | Beautiful next to walls, plain in open water |
| Abyssal Leviathan | **Keep** | Three phases, readable, loses to teamwork. Charges ignore walls |
| The Leviathan's Lair (boss level) | **Keep** | The run finally has an ending. Simulated crews without a shield player died both times |
| Angler Stalker | **Keep** | The one people will talk about |
| Lantern Jellyfish | **Keep** | The shield finally has something to reflect |
| Barnacle Leech | **Keep** | In groups of 3-4 |
| Armored Shellback | **Tweak** | "Flank it" is hard with one ship. Works best next to jellyfish |
| Abyssal Current | **Keep** | Most fun per line of code |
| Tethered Mines | **Keep** | Chain reactions are always good |
| Thermal Vent | **Tweak** | Good lift. On floors the hull bar covers its warning |
| Brittle Crystal | **Keep** | Needs something worth finding behind it |
| Sonar Ping | **Keep** | Gorgeous. Must cost something, or it's free information |
| Overcharge | **Tweak** | Right idea, the timing needs real players |
| Plasma lance (turret) | **Keep** | One beam through everything, and it shoves the whole ship |
| Flak (turret) | **Tweak** | Nice burst, but only slightly better than bolts against groups. Needs real players |
| Weld canister | **Keep** | Ordinary health pack, lovely repair |
| New look for `Enemy_Chaser` | **Keep** | The only real enemy stops being an orange circle, and its jaw warns before it bites. Off until its owner agrees |
| Map mockup (sonar chart) | **Keep** | Looks like this game, and the current map doesn't yet |
| Sunken wreck | **Keep** | Hold still, winch, defend. The best co-op moment in this branch |
| Coral rings | **Keep** | Cheap joy for the pilot |
| Cave builder (*Lumens > Build Cave From Route*) | **Keep** | Place a few points, get a cave. The most useful thing here if you need more levels |
| The Drowned Garden (test level) | **Keep** | Made with that tool. Bots win 4, 4, 3 and 5 of 5 runs with 1 to 4 divers, on the first try |
| Goal arrow follows the cave | **Keep** | Only in levels with a `CaveRoute`. Everywhere else it's the old arrow |
| Drop-in crystal gate (`Encounter_CrystalGate`) | **Tweak** | Fits itself into any cave. Six times the kills per level, but short levels stay too easy, and The Gauntlet becomes impossible with it |
| Playtest bot | **Keep** | Run it after every layout change |
| The Long Descent (test level) | **Keep** | Needs a crew, at last. Bots win 10, 4, 8 and 8 of 10 runs with 1 to 4 divers. Tuned against bots, so play it |
| `CrewSize` (enemies per player count) | **Keep** | One small component, and a level works for 1 to 4 players |

Nothing is rated Skip, which probably means I'm a little too close to it. If you have to cut, cut the Shellback first.

---

## How to take it

Both cherry-pick recipes below were **tested** (they apply without conflicts and compile) against `feat/map-graphics-and-juice` at `5e3046f`. Picking other single commits will conflict, because they build on each other.

**Recommended: everything for the real game, no prototypes**
```
git checkout feat/map-graphics-and-juice
git cherry-pick 45256cd 16a99e7 a0e0a47 c6f7a6d d584644 c51f7c8 dc7fb99
```

**Only the bug fixes** (faster effects, no crash after unplugging a gamepad, no distorted audio)
```
git cherry-pick c6f7a6d d584644
```

**Everything, prototypes included**
```
git merge exp/overnight-lab
```
The prototype and mockup scenes aren't in Build Settings, The Long Descent, The Drowned Garden and The Leviathan's Lair aren't in `RunConfig`, and no real level uses the prototype prefabs.

---

## Commits

| Commit | What |
|---|---|
| `5291869` | Design bible |
| `45256cd` | Pause menu, volume sliders, controls hint |
| `16a99e7` | Deep-sea main menu, playable lobby |
| `a0e0a47` | Three depth biomes |
| `ff58968` | Prototype scene, four hazards |
| `626982d` | Four creatures |
| `d2dea07` | Leviathan boss |
| `6a74573` | Sonar, overcharge, hull weld |
| `c6f7a6d` | Performance, gamepad and edge case fixes |
| `d584644` | Master limiter |
| `224b276` | Map mockup scene |
| `7543291` | Playtest bot (its data is corrected by the next one) |
| `e04d9bd` | The Long Descent, fixed bot, new data |
| `5d8bcee` | New look for `Enemy_Chaser` (off) |
| `c51f7c8` | Shake, flashes and rumble sliders |
| `59ea198` | Turret weapons: flak, plasma lance |
| `cd6ff7b` | Sunken wreck, coral rings, 40 new bot runs |
| `a5caa79` | The Leviathan's Lair, a boss level |
| `cf0a92f` | Levels adapt to the crew size |
| `dc7fb99` | Combat framing (off) |
| `672afe0` | Drop-in crystal gate, tested in the real levels |
| `a827b92` | Cave builder, The Drowned Garden, goal arrow that follows the cave |

## Documents
| File | In one line |
|---|---|
| `01_GAME_DESIGN_BIBLE.md` | Run structure, Light economy, ideas, fun-per-hour table. Includes a real problem: Zigzag's endless spawner lets players farm Light forever |
| `02_BIOMES_AND_ART.md` | How the biomes work and how to add one |
| `03_BOSS_AND_ENEMIES.md` | The boss fight, its numbers, how to put it in The Gauntlet |
| `04_UPGRADES_AND_COOP.md` | The three upgrades, two turret weapons with measured kill times, and what each still needs |
| `05_AUDIO_PERF_AUDIT.md` | Frame rates, what was fixed, and the 10 sounds most worth replacing |
| `06_MAP_MOCKUP.md` | The map as a glowing depth chart, and how to move it into the real map |
| `07_PLAYTEST_DATA.md` | Over 300 bot runs: how long and how dangerous the levels really are |
| `08_BUILD_A_LEVEL.md` | **How to build a long level quickly**, step by step |

Screenshots: `EXPLORATION/img/`. Videos: `Builds/demo_overnight_lab.mp4`, `Builds/demo_night_two.mp4`, `Builds/demo_vertical_slice_discord.mp4` (9.0 MB).

---

## The Windows build
`Builds/OvernightLab/Lumens.exe` has the normal game (the prototype scenes and levels only open in the editor). A temporary self-test played the same code in a build: menu,
lobby with 2 divers, map, level, combat, pause, win, back to the map. **0 errors, 0 warnings, 270-320 FPS, worst frame 11 ms.**

## What I could not check
- **Nobody played this.** Difficulty numbers come from a bot crew. All "fun" ratings are my guess.
- **Real gamepads:** tested with a simulated one.
- **Sound** was measured, never heard. Give the new sonar, chime and weld sounds a listen.

## Shared files I touched
Small changes your teammates might notice: `WeaponFire.cs` (`HoldFire` and `TriggerHeld`, nothing uses them outside the prototypes), `PlayerRoster.cs` (skips unplugged gamepads), `JoinScreenController.cs` (its text can be switched off),
`MainMenuController.cs` and the menu's `.uss`/`.uxml` (new look), `VisionConeMaskFeature.cs` (a biome can tint the darkness), `CaveDressing.cs` (biomes, one bug fix).
Not touched: `MapScene`, `Scripts/Map/Map*`, the six existing `Layout_*` prefabs, every existing enemy prefab, packages.
