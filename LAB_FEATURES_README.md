# Lab experiments on `exp/overnight-lab`

Prototypes that exist **only on this branch**. None of them is part of the normal game: they live in their own scenes and levels, or are switched off.
Everything already on `feat/map-graphics-and-juice` (menu, lobby, caves, biomes, shield, pause menu and more) is in **[FEATURES_README.md](FEATURES_README.md)**.

No person has playtested these yet. All difficulty numbers come from a bot crew.

1. [Abyssal Leviathan, the boss](#1-abyssal-leviathan-and-the-leviathans-lair)
2. [Four deep-sea creatures](#2-four-deep-sea-creatures)
3. [A new look for the Chaser](#3-a-new-look-for-enemy_chaser)
4. [Cave hazards and landmarks](#4-cave-hazards-and-landmarks)
5. [Ship upgrades and turret variants](#5-ship-upgrades-and-turret-variants)
6. [Map art mockup](#6-deep-sea-map-art-mockup)
7. [Level builder, CrewSize and PlaytestBot](#7-level-builder-crewsize-and-playtestbot)
8. [How to try everything](#8-how-to-try-everything)

---

## 1. Abyssal Leviathan and The Leviathan's Lair

A 43-unit eel with three phases. Its body is armored, so the crew has to hit the right spots.

**Hunt:** it circles the ship and spits orbs. Turrets break the six glowing nodes, the shield reflects the orbs.

![The Leviathan circling below the ship, its nodes glowing](EXPLORATION/img/boss_hunt.jpg)

**Fury**, with three nodes left: it also charges. A red lane shows where, 1.25 seconds ahead. Boost out of it, or face it with the shield.

![A red charge lane drawn across the ship](EXPLORATION/img/boss_lane.jpg)

**Stunned:** a charge caught on the shield stuns it for 4.5 seconds, with its core open.

![The Leviathan stunned against the shield](EXPLORATION/img/boss_stunned.jpg)

**Exposed**, with no nodes left: the core opens after every charge. Everyone fires.

![The last phase: the pink core open in its mouth](EXPLORATION/img/boss_core.jpg)

**Death:** it blows up link by link, from the tail to the head.

![The Leviathan exploding from the tail](EXPLORATION/img/boss_death.jpg)

**The Leviathan's Lair** is a full boss level: a shaft that opens into an arena. Killing the boss wins the level.

![The Leviathan above the ship in its lair](EXPLORATION/img/lair_fury.jpg)

*Still rough: its charges go through rock walls.*

---

## 2. Four deep-sea creatures

| Creature | What it does | How to beat it |
|---|---|---|
| **Lantern Jellyfish** (top left) | Fires three orbs at once | Reflect them with Hydro-Pulse |
| **Angler Stalker** (top right) | Pretends to be a Light orb, then bites | Its orb never pulses. Shoot first |
| **Barnacle Leech** (bottom left) | Sticks to the hull and drains it | Sweep it off with the shield |
| **Armored Shellback** (bottom right) | Its shell stops bullets from the front | Hit its back, or open it with a pulse |

![Close-ups of the four creatures](docs/lab_showcase/creatures.jpg)

**The angler's trap:** you see a Light orb, then the fish behind it, then the teeth.

![The angler in three steps: only the lure, rearing up, lunging at the ship](docs/lab_showcase/angler-trap.jpg)

**Orbs reflected** with Hydro-Pulse, back at the jellyfish.

![Hydro-Pulse next to a jellyfish](EXPLORATION/img/jelly_reflect.jpg)

**All together** around the ship.

![Jellyfish, leeches, a shellback and an angler's lure around the ship](EXPLORATION/img/creatures_brawl.jpg)

---

## 3. A new look for `Enemy_Chaser`

The Chaser is an orange circle today. This dresses it as a fish of glowing coal while the game runs. Its prefab and behavior don't change.

**OFF by default until Bogdan approves it.** To see it, tick *Enable Chaser Look* on `JuiceRoot`.

**Before**

![Chasers as orange circles](EXPLORATION/img/chaser_today.jpg)

**After**

![The same chasers as glowing fish](EXPLORATION/img/chaser_new.jpg)

**The jaw is a warning:** it opens when the Chaser is about to bite, and stays shut for a moment afterwards. From left to right: hunting, about to bite, just bit, being hit.

![Four close-ups of the new Chaser](EXPLORATION/img/chaser_states.jpg)

---

## 4. Cave hazards and landmarks

**Sunken Wreck:** stay close for 14 seconds to winch up the cargo while chasers arrive in waves.

![The winch cable running down to the wreck while chasers arrive](EXPLORATION/img/wreck_winching.jpg)

The reward is four Light orbs and a repair kit.

![The wreck's cargo opening during a fight](EXPLORATION/img/wreck_open.jpg)

**Coral Speed Rings:** fly through one for a push, up to 20 u/s instead of 12.

![The ship between two pink coral rings](EXPLORATION/img/garden_rings.jpg)

**Tethered Mines:** one explosion sets off the next. Shoot them from far away.

![Mines exploding in a chain beside the ship](EXPLORATION/img/hazard_mines.jpg)

**Abyssal Current:** carries the ship along at about 15 u/s and bends shots.

![Glowing current lines flowing past the ship](EXPLORATION/img/hazard_current.jpg)

**Thermal Vent:** a hot jet that lifts the ship and burns whatever follows it.

![A vent erupting under the ship](EXPLORATION/img/hazard_vent.jpg)

**Brittle Crystal Gate:** blocks the passage until the turrets break it.

![A wall of crystal closing the passage](EXPLORATION/img/hazard_crystal.jpg)

---

## 5. Ship upgrades and turret variants

**Sonar Ping:** draws the cave and every creature through the darkness for a few seconds. It's free for now and still needs a cost.

![Glowing cave outlines and red blips beyond the ship's light](docs/lab_showcase/sonar.jpg)

**Co-op Overcharge:** boost or pulse while somebody is firing, and all turrets shoot gold bolts for two seconds. They hit for 22 instead of 10.

![A gold ring around the ship during an overcharge](EXPLORATION/img/overcharge.jpg)

**Hull Weld Canister:** repairs 40 hull. A welding spark jumps from crack to crack and closes them.

![Welding sparks on a cracked hull](EXPLORATION/img/weld.jpg)

**Plasma Lance:** hold to charge...

![All four turrets charging, with thin aim lines](EXPLORATION/img/turret_lance_charge.jpg)

...then one beam goes through every enemy in line. The recoil pushes the whole ship.

![A wide white beam through a group of enemies](EXPLORATION/img/turret_lance.jpg)

**Flak:** slow shells that burst by themselves near enemies. Good when your aim isn't.

![A flak shell bursting beside a group of chasers](EXPLORATION/img/turret_flak.jpg)

---

## 6. Deep-sea map art mockup

A proposal for the Map teammate: the map as a glowing sonar chart, where the run goes down through the three biomes. It uses the real map generator.
**The real `MapScene` is untouched.** The danger lights and modifiers on the cards are made up and do nothing yet.

**The map today**

![The current map with grey and white circles](EXPLORATION/img/map_today.jpg)

**Mockup: Kelp Trench**

![Green depth chart with the first three choices](EXPLORATION/img/map_mockup_top.jpg)

**Mockup: Crystal Reef**

![Blue depth chart halfway down](EXPLORATION/img/map_mockup_reef.jpg)

**Mockup: Volcanic Rift and the boss**

![Red depth chart with the boss at the bottom](EXPLORATION/img/map_mockup_boss.jpg)

---

## 7. Level builder, CrewSize and PlaytestBot

> **The most important finding:** a bot crew flies all six real levels in **73 seconds** and won 120 of 120 runs.
> The levels need more length and more reasons to stop. These tools are for building that.

**Cave Builder:** place a few points, choose how wide each one is, and the rock is built around them. In the game, the goal arrow follows the route around corners.

![The Drowned Garden from above with its route: yellow points, and circles for the width](docs/lab_showcase/cave-builder.jpg)

*The whole Drowned Garden. The markers were drawn for this picture; the editor shows the same route with thinner lines.*

**The Long Descent:** 824 units in six parts, with two crystal gates and a wreck.

![The jellyfish hall of The Long Descent, with the first gate on the left](EXPLORATION/img/descent_jelly_hall.jpg)

**The Drowned Garden:** 648 units, made with the Cave Builder.

![A jellyfish guarding a crystal gate in The Drowned Garden](EXPLORATION/img/garden_gate.jpg)

**`CrewSize`:** set for how many players an enemy, gate or kit exists. With it, a lone bot won The Long Descent 10 times out of 10 instead of 0, and four bots still won 8.

**`PlaytestBot`:** plays every level with crews of 1 to 4, then writes time, hull left and kills to `Logs/playtest.csv`. It also reports passages the ship can't fit through.

---

## 8. How to try everything

### Prototype scene
Open `Assets/Scenes/DeepSeaPrototypesScene.unity` and press Play.

| Key | Does | Key | Does |
|---|---|---|---|
| **1** | 2 jellyfish | **F1** | List of all commands |
| **2** | Angler | **F2** | Next zone: vents, current, mines, crystal, wreck, rings |
| **3** | 4 leeches | **F3** | Clear enemies |
| **4** | Shellback | **F6** | Reload |
| **5** | 3 chasers | **F7** | Auto-fire |
| **6** | **The boss** | **F8** | God mode |
| **7** | Sonar ping | **F9** | Turrets: bolts, flak, lance |
| **8** | Overcharge on / off | **0** | Next biome |
| **9** | Damage the hull and drop a weld canister | | |

### `Lumens` menu in the Unity toolbar
| Menu item | Does |
|---|---|
| *Play The Long Descent*, *Play The Drowned Garden*, *Play The Leviathan's Lair* | Plays that level right away |
| *Play Selected Level* | Plays the `LevelConfig` you selected in `Assets/Data/Levels` |
| *New Cave Route*, then *Build Cave From Route* | Makes a new cave |
| *Fit Selected Gate To The Cave* | Fits a crystal gate into a passage |
| *Playtest Bot* | Runs the bot. Press Play first |

### Map mockup
Open `Assets/Scenes/MapMockupScene.unity` and press Play. **Left / right** choose, **Enter** dives, **R** makes a new map.

### Toggles
On `Assets/Resources/Juice/JuiceRoot.prefab`, under `JuiceCoordinator`:
- *Enable Chaser Look* (off): the new Chaser.
- *Preview Biome*: put one of the assets from `Assets/Data/Biomes` here to see that biome in every level.

### More
- **[Full summary, ratings and cherry-pick recipes](EXPLORATION/00_MORNING_SUMMARY.md)**. It was written before the merge: its "real game" recipe is already on `feat/map-graphics-and-juice`, where biomes and combat framing are now on.
- [Boss and creatures](EXPLORATION/03_BOSS_AND_ENEMIES.md) · [Upgrades and landmarks](EXPLORATION/04_UPGRADES_AND_COOP.md) · [Map mockup](EXPLORATION/06_MAP_MOCKUP.md) · [Bot data](EXPLORATION/07_PLAYTEST_DATA.md) · [How to build a level](EXPLORATION/08_BUILD_A_LEVEL.md)
