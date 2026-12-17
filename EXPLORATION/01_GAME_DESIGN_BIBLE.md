# 01: Game design bible and idea bank

*Lumens in a Dangerous Space*: 1-4 divers crew one round submarine through dark, glowing caverns.
Written 2026-12-17 on `exp/overnight-lab`, after reading the code and playing every scene through the editor.
These are **proposals**, not decisions. Anything marked **[proto]** is being built in the overnight lab.

**Contents:** [0. Where the game stands](#0-where-the-game-stands) · [1. Pillars](#1-pillars) · [2. The run and the map](#2-the-run-and-the-map) ·
[3. Light economy](#3-light-economy) · [4. Enemies](#4-enemies) · [5. Boss](#5-boss-the-abyssal-leviathan) · [6. Hazards and props](#6-hazards-and-props) ·
[7. Upgrades and co-op synergy](#7-upgrades-modules-and-co-op-synergy) · [8. UX, accessibility, audio, art](#8-ux-accessibility-audio-and-art) · [9. Fun per hour](#9-fun-per-hour-matrix) · [10. Open questions](#10-questions-for-the-team)

---

## 0. Where the game stands

**What already works.** Moment to moment, the ship is the star: weighty steering, a boost, an aimed shield, a pulse that throws shots
back, readable stations and a warm cabin in cold water. That is the hardest part of this kind of game, and it's done.

**What holds it back**, in the order a new player meets it:

| # | Observation (seen in the running game) | Consequence |
|---|---|---|
| 1 | Menu is a yellow logo over a purple planet; lobby is white text on Unity blue; map is brown dashes on parchment; level is a glowing teal cavern | Four scenes, four games. The best-looking part comes last |
| 2 | Nothing teaches the controls. Boost and Hydro-Pulse are both "Interact again while seated", which nobody will guess | The two best verbs may never be used |
| 3 | There is no pause and no volume control | Painful in a live demo |
| 4 | Every open node on the map is an identical white circle. Items and Discard resolve instantly with nothing in them | Choosing a path isn't a choice |
| 5 | One production enemy (`Enemy_Chaser`), which rams | The shield's reflect has nothing to reflect; only one turret matters at a time |
| 6 | The Gauntlet boss is 3 spawners | No climax |
| 7 | Light drops and nothing collects it yet | No reason to fight instead of flee |
| 8 | Hull is full again in every level (the ship is rebuilt from its prefab) | No tension carries between levels |
| 9 | Levels take 6 to 17 seconds to fly through, and nothing stops a crew that just flies (`07_PLAYTEST_DATA.md`) | None of the above can matter yet |

Points 5, 6, 8 and above all 9 matter most. The controls support *far* more game than the content asks for.

---

## 1. Pillars

Use these to say no to things.

1. **Too few hands.** 6 stations, 1-4 divers. Every good encounter makes the crew want one more pair of hands than it has.
2. **Light is life.** Light is what you see with, what you spend, and what lures things to you.
3. **Say it out loud.** If a moment doesn't make someone shout a direction or a name, it isn't co-op yet.
4. **The dark is fair.** Anything that can hurt you glows, breathes or rumbles before it does. Danger is red-orange, and nothing else is.

**The test for any new threat:** *which two stations does it need at the same time?* One station = filler. Two = good. Three = a set piece.

---

## 2. The run and the map

### 2.1 Shape of a run
**Target:** 7 rows of 3-4 minutes, a run of about 25 minutes, right for a party session. **Today it's about one minute:** a bot crew flies all six
levels in 68 seconds (`07_PLAYTEST_DATA.md`). Longer levels with reasons to stop come before everything else in this document. The shape:

| Rows | Depth | Biome (see `02_BIOMES_AND_ART.md`) | What's new |
|---|---|---|---|
| 1-2 | 200-600 m | Twilight Kelp Trench | Chasers, currents. Learn the stations |
| 3-4 | 1,000-2,500 m | Bioluminescent Crystal Reef | Shooters (the shield starts to matter), crystal barriers, mines |
| 5-6 | 4,000-6,000 m | Volcanic Abyssal Rift | Latchers and armour together, vents, less ambient light |
| 7 | 6,500 m | The Gauntlet | Leviathan |

**One conflict to settle:** the fiction goes *down*, but levels are built bottom to top and the water gets lighter upwards. Cheapest fix: the
map shows depth increasing per row, while each level is an *ascent out of* one cavern into the next shaft. The "THE CREW RISES FROM
THE DEEP" banner already fits.

### 2.2 Make the path a real choice
Show three facts on every node: **type icon**, **threat** (1-3 pips), and a **modifier**. Three facts are enough for a crew to argue about.

| Modifier | Rule | Why it's interesting |
|---|---|---|
| **Blackout** | Vision range -35 %, Light drops x2 | Pure risk against reward, one float on the vision light |
| **Swarm** | Double spawner caps, +1 reward pick | Turret showcase |
| **Riptide** | Currents everywhere | Helm showcase |
| **Silent** | Enemies detect you only while a turret fires or you boost | Turns the game into a whispered heist for one level |
| **Salvage** | A wreck with a relic off the main path, 90 s before the cave wakes up | Greed |

### 2.3 Items nodes ("Wrecks")
*Today: visited instantly.* Proposal: **pick 1 of 3, and every player must agree.** Three relics float in a wreck; each diver stands under one;
when all stand under the same one for 2 seconds, it's taken. A tie burns a 15 s timer, and then the relic with most votes wins. It reuses the
platforming, needs no menus, and the argument *is* the content.
Minimal version without a scene: three cards over the map, each player's cursor votes.

### 2.4 Discard nodes ("The Pressure Lock")
*Today: visited instantly.* A node that only takes things away is dead on arrival, so make it a **trade**: give up one upgrade, get one of:
- full hull repair,
- a *reroll* into a random upgrade one tier higher,
- revealing the modifiers of the next two rows.

With no upgrades yet, the fallback offer is 25 max HP for one random upgrade, so it's never an empty stop.

### 2.5 Events (stretch)
One-screen text events with a vote: *"A lamp blinks behind the kelp. Two long, one short."* Answer it or kill your lights. Cheap to write, gives
the world a voice, and reuses the voting from 2.3.

### 2.6 Carrying damage between levels
Keep hull HP across the run, with free repairs of **+25 HP per completed level**. It makes wall bounces matter, gives Items nodes a purpose
and creates the "limp to the boss" story. Integration: `RunState` needs one float. On level start, set the ship's HP from it; on
`LevelManager.AnyStateChanged(Won)`, store it. **Guard:** never start a level below 35 HP, or one bad level ends the run 10 minutes later.

---

## 3. Light economy

*For Teammate 4. The overnight lab does not touch this: no `IResourceReceiver`, no storage.*

### 3.1 What a level pays today
Each enemy drops 2-3 Light (`Enemy_Basic`, inherited by the chaser), so about 2.5 on average:

| Level | Enemies | Light |
|---|---|---|
| Narrow Gap | 2 | ~5 |
| Open Space | 4 | ~10 |
| Pillars, Cavern | up to 8 | ~20 |
| **Zigzag, Gauntlet** | **endless** | **unlimited** |

These are full clears. Measured with a bot crew that just heads for the goal, a level pays about **1** Light, because nobody has to fight.

**Two problems to fix first.** (a) Income varies 4x between levels on the same row. (b) Zigzag can be *farmed forever*. Either cap
`totalToSpawn` there (say 10), or stop dropping Light from a spawner after its first N kills.

### 3.2 Proposal: a 100-unit tank that does three jobs
Start a run at 60. **Base drain: zero.** A timer that kills you for exploring fights pillar 4, and new players lose to it without knowing why.

| Use | Cost | Effect | Hook that exists today |
|---|---|---|---|
| **Searchlight** | 1 per 3 s while above 50 % power | A longer beam. Below 10 Light it dims to 25 %, never to 0 | `ShipSearchlight.Power` (0-1) |
| **Overdrive** | 8 | The next boost or pulse is 1.5x and has no cooldown | `MovementModule.TryBoost`, `ShieldModule.TryPulse(ignoreCooldown)` |
| **Flare** | 5 | Sticks to rock, lights r 14 for 12 s, and **lures enemies** | A style-1 `Light2D` opens the dark; `EnemyBrain` needs a target override |
| **Weld** | 15 | +20 HP over 4 s, the ship must hold still | `Damageable.Heal` **[proto, without the cost]** |
| **Wreck trade** | 25 | A second pick at an Items node | Map |

The flare is the best idea here: *light as bait*. Throw it left, sneak right. It makes the resource tactical instead of a fuel gauge.

### 3.3 No soft-locks, by rule
- The vision cone never goes below 60 % range, at any Light level.
- Below 10 Light, enemies drop 1 extra orb (a quiet mercy rule).
- Nothing needed to *finish* a level may cost Light.
- Orbs last 15 s, so a kill 30 u away is already a decision. Don't shorten it.

### 3.4 HUD
The top-left corner is reserved for it. Show a **glass vial that fills with glowing plankton**, with the number beside it. Flash the *cost* on the
vial when a player hovers over a spend.

---

## 4. Enemies

**Every enemy is a prefab:** `EnemyBrain` + one `EnemyBehavior` + building blocks (`ContactDamage`, `ProjectileLauncher`, `HullAttacher`,
`DropOnDeath`). Nothing below needs a change in core scripts.

| # | Enemy | Silhouette | Tell | What it asks of the crew | Built from |
|---|---|---|---|---|---|
| 1 | **Lantern Jellyfish** **[proto]** | Pulsing dome, long trailing threads | Bell swells and glows hot 0.7 s before firing | Shield must face it (reflect!); turrets pop it in between | `EnemyBehavior` (drift) + `ProjectileLauncher` |
| 2 | **Angler Stalker** **[proto]** | Invisible but for one golden light, then jagged teeth | The fake orb *doesn't pulse like a real one*, and swings on a stalk | Helm learns to distrust loot; boost away from the lunge | `EnemyBehavior` + `ContactDamage` |
| 3 | **Barnacle Leech** **[proto]** | Fat pulsing sac with a ring of teeth | Curls up before it springs | Shield scrapes it off; else it drinks hull HP | `LatchBehavior` + `HullAttacher` + `ContactDamage` |
| 4 | **Armored Shellback** **[proto]** | Spiral shell facing you, soft glowing body behind | Turns slowly; the shell sparks when hit | Helm flanks, opposite turret fires; or reflect a shot into its back | `EnemyBehavior` + armour child with its own `Damageable` |
| 5 | **Ink Skate** | Wide flat wings | Wings fold before it dashes past | Leaves ink that blinds one side of the cone: helm must leave it | Dash behavior + ink prefab |
| 6 | **Choir Eels** | 5 thin ribbons in a ring | They light up one by one, like a countdown | Break the ring in one place before the fifth lights: all turrets on one target | Group behavior, shared timer |
| 7 | **Siphon Ray** | Big slow kite, glowing belly | Draws Light orbs toward itself | Turns kills into a race; killing it returns everything it ate | `Pickup` overlap + `DropOnDeath` |
| 8 | **Tunnel Maw** | A cave wall that breathes | Plants on that wall bend *inwards* | Nothing shoots it: boost out of the suction | Hazard, not an enemy. Force zone |
| 9 | **Bell Diver** | A drowned copy of your own ship, one turret still firing | Its cabin lights flicker on when it wakes | Late-run mirror match | `WeaponFire`-like launchers on layer 13 |

**Numbers to start from.** One turret does 100 dps (10 damage, 10 shots/s). So 30 HP = a third of a second *if you hit*, and time to kill is really
time to **aim**. Tougher enemies should dodge, hide or face away. Adding HP only makes them boring.

### Good pairs
A level is as good as its pairs:
- **Jelly + Leech:** the shield can't face a shooter *and* scrape the other side. The classic "too few hands".
- **Shellback + current:** flanking while the water pushes you.
- **Angler + real orbs:** one fake among five. The crew starts inspecting loot together.
- **Chaser pack + mine:** lead them past it, one shot, all gone.

---

## 5. Boss: the Abyssal Leviathan

Full design and tuning in `03_BOSS_AND_ENEMIES.md`. The idea in short **[proto]**:

A segmented eel 3 ships long that *circles* the arena, so all four turrets and the shield matter in turn, whichever way it goes.
- **Phase 1, Hunt:** glowing nodes along its flanks are the only weak spots. It sweeps past and spits orb volleys (**reflect them**).
- **Phase 2, Fury (half the nodes gone):** telegraphed charge straight through the arena. Boost out of the lane, or take it on the shield.
- **Phase 3, Exposed:** the head's core opens, only right after a missed charge. Everyone on one target.
- **Death:** segments go one by one from the tail, then silence, then the head.

`GAME_API` hooks: every node is a `Damageable` on layer 13 (so turrets, reflected shots, hit effects, threat pings and deaths just work), orbs are a
`ProjectileLauncher`, the body damages through `ContactDamage`, and the end calls `LevelManager.Complete()`.

---

## 6. Hazards and props

Hazards are **neutral**: they hurt enemies too. That's what turns them from obstacles into tools.

| # | Hazard | Tell | Play |
|---|---|---|---|
| 1 | **Thermal Vent** **[proto]** | Crack glows, bubbles thicken, rumble | Pushes the ship (a free elevator) and cooks enemies |
| 2 | **Tethered Mine** **[proto]** | Slow blink, then fast and red-orange within range | Shoot it from afar when chasers pass |
| 3 | **Abyssal Current** **[proto]** | Flowing ribbons of light | A fast lane. Enemies ride it, and shots bend in it |
| 4 | **Brittle Crystal** **[proto]** | Glowing cracks that grow with damage | A shortcut that costs you turret time |
| 5 | **Shy Coral** | Glows until you come close, then goes dark | Drive slowly to keep your light. Uses the same push as `CaveDressing.Blast` |
| 6 | **Echo Bells** | Giant shells that ring when shot | Ringing pulls every enemy to the bell: a decoy with a cooldown |
| 7 | **Sunken Relic** | A hum that pans toward it, faint gold cone | Off the main path. Towing it halves your speed: helm hates it, everyone else wants it |
| 8 | **Kelp Curtain** | Dense hanging kelp | Blocks *sight* (enemy line of sight too), not movement. An ambush tool for both sides |

**The ship's size is a design rule.** It is 19.3 u wide, 21.4 u with the shield up. A hazard smaller than 5 u isn't dodged, it's *absorbed*. So
hazards must be zones, lanes and pushes, not small obstacles to thread between.

---

## 7. Upgrades, modules and co-op synergy

### 7.1 Upgrades: change a verb, not a number

| Slot | Upgrade | Effect |
|---|---|---|
| Turret | **Plasma Lance** | Hold to charge, pierces everything. Firing rate becomes timing |
| Turret | **Flak Scatter** | 5 short bolts. Swarm and leech cleaner |
| Turret | **Tether Harpoon** | Sticks, then drags. Pull a Shellback around, tow a relic, swing on a rock |
| Shield | **Twin Arc** | Two 60° arcs on opposite sides |
| Shield | **Sponge** | Absorbs 5 shots, then the pulse releases them all at once |
| Helm | **Ram Prow** | Boosting into enemies damages them instead of you |
| Helm | **Silt Screen** | Boost leaves a cloud that breaks enemy line of sight |
| Hull | **Sonar Ping** **[proto]** | Reveals walls and enemies beyond the cone for 2 s, **but wakes everything it touches** |

### 7.2 Two players, one moment
The rule: both players must *do* something within about half a second, and the payoff must be bigger than the sum.

1. **Overcharge** **[proto].** Boost or pulse while turrets fire: for 1.5 s bolts are supercharged and a chime rises. *Why it works:* helm already
   boosts and gunners already shoot. The bonus turns noise into a call: "boosting in three, two...".
2. **Return to sender.** A reflected shot that kills its own shooter drops double Light. One line in a listener.
3. **Slingshot.** Boost into the shield's wall cushion: the bounce leaves at 1.5x speed.
4. **Crossfire.** Two turrets on one target within 0.3 s: the hit marks it, the next hit counts double.
5. **Weld while moving.** One diver holds Interact at a crack while another keeps that side of the ship away from enemies.

### 7.3 Solo and two players
Everything here assumes 3-4 divers. With one player, each station is empty most of the time. Cheapest help: **turrets keep their last angle and fire one
bolt per second by themselves when empty**, only with 1-2 players. The shield already holds its angle when its diver leaves.

---

## 8. UX, accessibility, audio and art

**First minute.** Title (logo rises out of the dark) → lobby where joining is *a diver dropping into the water with a splash* → map → a level
whose first 30 s have no enemies. Controls appear once, along the bottom, **and each line disappears when somebody does it** **[proto]**.

**Pause** **[proto].** Resume, restart, back to map, volumes, quit. Any player can open it.

**Accessibility checklist**

| Item | State | Effort |
|---|---|---|
| Volume per channel, saved | **[proto]** | done tonight |
| Key rebinding | Keyboard done, gamepad on a teammate's branch | - |
| Screen shake and flash slider | Missing. One multiplier in `JuiceCamera.Shake` and `JuiceVfx.Flash` | 1 h |
| Colour-blind safety | Danger (red-orange) against ours (cyan) is safe. The **4 crew colours** are not all distinct: add a shape per player (dot, bar, ring, star) on divers and stations | 3 h |
| Hold or toggle fire | Missing | 1 h |
| Text over 18 px at 1080p | Map labels aren't | with the map work |

**Audio.** The generated palette is good and consistent. What's missing is *place*: a different ambience per biome, one short melodic motif (4 notes)
shared by the title, the goal beacon and the win sting, and true silence for 2 s before the boss. Mixing notes in `05_AUDIO_PERF_AUDIT.md`.

**One art direction, in five rules**
1. Background is cold and dim, the ship is warm, interactive things glow.
2. Red-orange means "this will hurt you". Mint means "go here". Gold means "take this" (and the Angler abuses exactly that).
3. Every living thing moves when idle.
4. Darkness is dark navy, never black, never grey.
5. Panels are dark glass with a thin glowing edge, Russo One capitals with wide tracking. No purple, no flat yellow.

**Scene by scene:** menu and lobby **[proto]** · map: a sonar chart **[mockup if time allows]** · levels: done · result screen: depth reached, kills per
diver and "most valuable crank" (who spent most time at the helm).

---

## 9. Fun-per-hour matrix

Fun 1-5 is a guess. Hours are for one teammate who knows the project.

### Quick wins (under 2 h)
| Idea | Fun | Hours | Owner area |
|---|---|---|---|
| Cap endless spawners in Zigzag | 2 | 0.2 | Enemies |
| "Return to sender" double drop | 4 | 1 | Combat |
| Controls hint and pause menu **[proto]** | 4 | - | Juice |
| Node icons and threat pips on the map | 4 | 2 | Map |
| Shake and flash slider | 3 | 1 | Juice |
| Tethered mine in existing caves **[proto]** | 4 | 1 to place | Levels |
| Overcharge window **[proto]** | 4 | 1 to tune | Combat |

### High impact (about a day)
| Idea | Fun | Hours | Owner area |
|---|---|---|---|
| Jellyfish and Leech in real levels **[proto]** | 5 | 6 | Enemies |
| Hull HP carries over, repairs at nodes | 5 | 5 | Run |
| Items node: agree on 1 of 3 | 5 | 8 | Map |
| Biomes by depth **[proto]** | 4 | 4 to wire | Map + Juice |
| Vents and currents in two layouts **[proto]** | 4 | 6 | Levels |
| Light tank + overdrive + flare | 5 | 10 | Light |

### Stretch
| Idea | Fun | Hours | Owner area |
|---|---|---|---|
| Leviathan to production quality **[proto]** | 5 | 20+ | Enemies |
| Turret variants | 4 | 12 | Weapons |
| Relic towing | 4 | 12 | Levels |
| Bell Diver mirror match | 5 | 16 | Enemies |
| Text events with voting | 3 | 10 | Map |

**If only three things happen before the deadline:** (1) levels that make the crew stop: the beacon objectives from `feat/level-objectives`, or longer caves
with something to break through; (2) the jellyfish in those levels, because it gives the shield a job; (3) hull HP that carries over, because then
mistakes matter.

---

## 10. Questions for the team

1. Down or up? (2.1) It affects the map, biome order and text.
2. Does hull damage carry over? (2.6) Most balancing depends on it.
3. Is Light ever *required*? This document says no. (3.3)
4. How many players will the final demo have? With two, 7.3 moves to the top of the list.
