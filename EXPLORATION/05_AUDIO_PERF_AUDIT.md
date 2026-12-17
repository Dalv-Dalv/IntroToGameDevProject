# 05: Audio, feel and performance audit

Measured 2026-12-17 in the Unity editor at 1920x1080 with V-Sync off. The editor is slower than a build, so treat these as a floor.

## 1. Frame rate

| Scene | Average FPS | Slowest 1 % | Garbage per frame (median) |
|---|---|---|---|
| Main menu | 173 | 94 | |
| Join screen | 167 | 69 | |
| 6 level layouts | 154-169 | 88-128 | about 9 KB |
| Paused | 167 | 128 | about 9 KB |
| Prototype scene, idle | 157 | 122 | 9 KB |
| Prototype scene, 10 creatures, 4 turrets firing | 98 | 44 | |
| Prototype scene, boss, 4 turrets firing | 96 | 53 | |

Every scene averages above 60. In the heaviest fights the slowest 1 % of frames still drops under it.

**Scripts are not the problem.** In a fight with 6 jellyfish, all scripts together take about 2.2 ms of a 13 ms frame.

## 2. Found and fixed

| Problem | Effect | Fix |
|---|---|---|
| Effect pools switched whole GameObjects on and off, up to 80 times a second | 40 hits a second cost 3.5 ms per frame. Most likely the editor refreshing its Hierarchy window, so builds may never have had it | Pools switch the renderer instead. 10.0 → 6.3 ms, the same as no effects at all |
| Every level load made 4 new materials that were never freed | Slow memory growth in long sessions | `JuiceVfx.GlowMaterial` shares them |
| A gamepad unplugged during a run threw an exception in the next scene | That player was lost, and so was everyone after them in the list | `PlayerRoster.SpawnAll` skips missing devices. Plug it back in and the player returns in the next scene |
| Rocks whose first edge is very long drew a streak across the screen | Visual glitch, seen on the lobby's rocks | `CaveDressing` no longer closes the outline to the wrong point |
| The final mix peaked at **1.9** in combat (1.0 is the limit), so big moments were cut off as harsh distortion | Audible crackle when several large sounds land together | New `JuiceLimiter` on the listener turns the mix down for a few milliseconds. Peaks now stop at 0.9, calm scenes sound the same |
| Hint chips stayed on screen in later levels | Clutter | Hidden by default in the stylesheet |

## 3. Audio

- **Voices:** Unity mixes 32 at once. The game uses at most 28 for effects and 2 for music. The boss fight peaked at **29**, so it's full but never over. *Any new always-on sound has to replace one.*
- **Busiest source:** the turrets. All four firing is 40 shots a second, already capped at 12 voices.
- **Volume sliders** (new, in the pause menu) multiply the mix. At 100 % it sounds as designed.
- **Pausing** muffles everything and silences engine, shield and alarm loops. The music keeps going underneath.
- **The boss borrows sounds:** its call is the "lose" sound slowed down, its charge is the boost. They work, but players will have heard them before.

### The 10 sounds most worth replacing with real recordings
Drop a `.wav` or `.ogg` with exactly this name into `Assets/Resources/Juice/Sfx/` (music: `Juice/Music/`). No code, no wiring.

| # | File | Why it matters most | Look for |
|---|---|---|---|
| 1 | `Music/Calm` | Plays 80 % of the time. The single biggest upgrade | 2-3 min loop, slow pads, distant whale-like tones, no beat |
| 2 | `Music/Combat` | Same length and tempo as Calm, they run in step | Low pulse, muffled drums |
| 3 | `Shoot` (+ `Shoot2`, `Shoot3`) | Up to 40 times a second. Small flaws become torture | Very short (under 0.4 s), soft attack, watery |
| 4 | `Ambience` | Sells "underwater" more than any visual | Seamless loop, hull creaks now and then |
| 5 | `ShipHit` (+2, 3) | The hit you must *feel* | Metal hull struck under water, deep |
| 6 | `EnemyDie` (+2, 3) | The main reward sound | Wet burst with a tail of bubbles |
| 7 | `Thruster` | Constant while steering | Electric hum with water flow, seamless |
| 8 | `Win` | Last thing players hear in a level | 2 s, warm brass or choir |
| 9 | `ShieldReflect` | The most skilful thing in the game | Crystal ping, bright |
| 10 | `Alarm` | Plays below 30 % hull, gets annoying fast | Soft two-note klaxon, not a siren |

Free sources with clear licences: freesound.org (filter by CC0) and Kenney's audio packs.

## 4. Contrast and readability

Brightness of enemy shots against the water behind them (WCAG contrast formula, from the Wave 4 screenshots):

| Biome | Contrast |
|---|---|
| Kelp | 4.1 : 1 |
| Crystal | 4.6 : 1 |
| Rift | 5.0 : 1 |

3 : 1 is the usual minimum for graphics. The Rift, the one I worried about, is the best of the three.

**Photosensitivity.** Five mines in a chain first flashed the whole screen. Now each blast is a thin ring and sparks. Two effects deserve the same
treatment, and a "reduce flashes" switch would cover both:
- The win sequence: a very large bright ring.
- Deaths of heavy enemies (90 HP or more): the soft ring grows to 10 times their size.

## 5. Edge cases checked

| Case | Result |
|---|---|
| Pause during hitstop and slow motion | Continues where it was, time scale ends at exactly 1 |
| Enter on "Resume" with a free player slot | Doesn't join a new player |
| Start on a gamepad that hasn't joined | Joins, doesn't pause |
| Pause during the win sequence | Ignored |
| Menu and lobby loaded 8 times in a row | Nothing piles up |
| 6 level reloads | Meshes and textures stable |
| Boss killed, level won, scene restarted | 0 links left behind |
| `AudioListener` | Exactly one in every scene |

## 6. Still open
1. **"Return to map" has no price.** A crew about to die can leave for free. Team decision.
2. **Windows build:** see the note at the end.
3. `LevelBootstrap` draws the level's name with Unity's default font, the last piece of old UI inside a level.
4. Light orbs still log "ship has no IResourceReceiver" once each, until the Light system lands. Expected.

## 7. Windows build
`Builds/OvernightLab/Lumens.exe` (not in git), 171 MB, built in 60 s with 0 errors and 0 warnings. It starts, the new deep-sea menu renders with all its
shaders, and its log has no errors.

**Not tested in the build:** join screen, levels, pause menu. Nobody was at the keyboard to bring the window to the front. They all work in the
editor, but give the build two minutes by hand: menu → join → map → level → Esc.
