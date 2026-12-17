# 07: What 120 bot runs say about the real levels

**The short version: the levels are far too short, and nothing in them can stop you.**
A bot crew won 120 out of 120 runs. All six levels together are **68 seconds** of flying.

## The numbers
5 runs per level and crew size (1 to 4 divers), real layouts, real enemies, real physics.

| Level | Time (median) | Distance | Hull left | Enemies killed | Part of the time in a fight |
|---|---|---|---|---|---|
| Narrow Gap | **5.6 s** | 58 u | 95 | 0.0 | 59 % |
| Open Space | 7.6 s | 76 u | 96 | 0.3 | 64 % |
| Pillars | 9.4 s | 96 u | 99 | 0.3 | 49 % |
| Zigzag | 12.0 s | 116 u | 100 | 0.0 | 19 % |
| Cavern | 16.0 s | 168 u | 97 | 0.2 | 30 % |
| The Gauntlet (boss) | **16.9 s** | 178 u | 85 | 1.0 | 80 % |

| Crew | Hull left | Kills per level | Light dropped per level |
|---|---|---|---|
| 1 (helm only) | 94 | 0.0 | 0.0 |
| 2 (+ gunner) | 95 | 0.2 | 0.5 |
| 3 (+ shield) | 97 | 0.6 | 1.3 |
| 4 (+ second gunner) | 95 | 0.5 | 1.1 |

## How much to trust this
The bot flies a path it has worked out in advance, never hesitates and never gets lost in the dark. It does wobble, brake for corners, react
0.4 s late and aim up to 9° off. **Real crews will be slower, I'd guess 2-3 times.** That still makes Narrow Gap a 15-second level.

The differences *between* levels and crew sizes are more reliable than the exact seconds.

## What it means
1. **One diver is as safe as four.** With a pilot who just flies to the goal, gunners and shield change nothing. The game's main idea, "too few hands", can't show up.
2. **Running always beats fighting.** The ship does 12 u/s and chasers do 5. There's no reason to ever stop.
3. **The Light economy has no income.** About 1 orb per level, not the 5-20 a full clear would pay. Any Light costs have to wait for this.
4. **The boss level is the second-longest easy level.** It needs an actual boss.

*This corrects the first version of the design bible, which assumed 3-5 minutes per level. I had read the layouts but not timed them.*

## Fixes, cheapest first

| Fix | Effort | Effect |
|---|---|---|
| **Merge the beacon objectives** (`origin/feat/level-objectives`) | It was built for the old small layouts and conflicts with the new ones, so maybe half a day | Forces the crew to go somewhere, stay and defend it. Solves 1, 2 and 3 at once |
| **Lock the goal** until N enemies are dead or a switch is hit | 1-2 h | Crude, works today |
| **Longer caves:** 400-500 u of route instead of 60-180 | 1-2 h per level | 2-3 minutes per level |
| **Enemies that block instead of chase:** jellyfish in a chamber you have to cross, a crystal wall that takes turret time | 1 h per level with the prototypes | Gives every station a reason |
| Chasers faster than the ship in a straight line (14 u/s) | 1 min | Running stops working. Try it, but it may just feel unfair |

A rule of thumb from the data: the ship covers about **10 units per second** in a cave. So *target seconds x 10 = route length*, plus 20-30 s for every place where the crew has to stop.

## Use the bot yourself
Press Play in `SampleScene`, then the menu **Lumens → Playtest Bot**. It plays every level with crews of 1 to 4, three times each, at 4x speed, and writes
`Logs/playtest.csv`. Run it after changing a layout: it also reports `NOPATH` if the ship can't fit through.
Code: `Scripts/Prototypes/PlaytestBot.cs` (editor only, not in builds).
