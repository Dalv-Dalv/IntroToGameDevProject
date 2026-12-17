# 07: What the bot crew says about the levels

**1. The six real levels are far too short, and nothing in them can stop you.** A bot crew won 120 of 120 runs. All six together are **73 seconds** of flying.
**2. It doesn't have to be that way.** In a test level with gates and chambers, four divers won 5 of 5, three won 1 of 5, one or two never won.

---

## Part 1: the six real levels
5 runs per level and crew size (1 to 4 divers), real layouts, enemies and physics.

| Level | Time (median) | Distance | Hull left | Enemies killed | Part of the time in a fight |
|---|---|---|---|---|---|
| Narrow Gap | **5.6 s** | 58 u | 96 | 0.1 | 59 % |
| Open Space | 7.5 s | 75 u | 98 | 0.4 | 64 % |
| Pillars | 9.5 s | 96 u | 98 | 0.4 | 48 % |
| Cavern | 16.0 s | 168 u | 96 | 0.3 | 30 % |
| The Gauntlet (boss) | 16.9 s | 177 u | 94 | 1.4 | 80 % |
| Zigzag | **17.6 s** | 120 u | 100 | 0.4 | 19 % |

| Crew | Won | Hull left | Kills per level | Light dropped per level |
|---|---|---|---|---|
| 1 (helm only) | 30/30 | 96 | 0.0 | 0.0 |
| 2 (+ gunner) | 30/30 | 96 | 0.3 | 0.8 |
| 3 (+ shield) | 30/30 | 97 | 0.6 | 1.7 |
| 4 (+ second gunner) | 30/30 | 99 | 1.1 | 2.7 |

### What it means
1. **One diver is almost as safe as four** (96 against 99 hull). "Too few hands" can't show up.
2. **Running always beats fighting.** The ship does 12 u/s and chasers do 5.
3. **The Light economy has almost no income:** 0 to 3 orbs per level, not the 5-20 of a full clear.
4. **The boss level is just another short level.** It needs an actual boss.

---

## Part 2: The Long Descent, a level that needs a crew
Menu **Lumens > Play The Long Descent**. It isn't in `RunConfig`, so it never shows up in a normal run. Pictures: `img/descent_*.jpg`.

824 u of cave in six parts: a current that carries you down, a jellyfish hall behind a crystal gate, a leech tunnel, a shaft with a vent blowing against
you, an angler hollow with a repair kit, a mine gallery, and a last hall with a second gate.

| Crew | Won | How far (median) | Time | Kills | Light |
|---|---|---|---|---|---|
| 1 | 0/5 | 536 u | 58 s | 3.6 | 6 |
| 2 | 0/5 | 706 u | 89 s | 8.4 | 17 |
| 3 | 1/5 | 703 u | 99 s | 11.0 | 23 |
| 4 | **5/5** | 758 u (finished) | 106 s | 19.4 | 40 |

**What does the work:** the crystal gates. The ship must stop, so someone has to shoot while someone else blocks. Everything else hurts because you can't just leave.
**What to copy:** one gate per level, with two jellyfish that can see it. That's an hour of work and needs no new code.

### Read this before trusting Part 2
- **I tuned the level against the bot.** It was too hard at first, so I weakened the second gate (520 to 260 HP), removed two jellyfish and two chasers from
  the last hall and added a second repair kit. "Four divers win" was the goal, not a discovery. That fewer divers do worse on the *same* level is the finding.
- **5 runs per crew size is few.** 5/5 against 1/5 is a clear gap. 1/5 against 0/5 isn't.
- **The solo bot is dumber than a solo player.** It only leaves the wheel at gates. A good player alone may do better.
- Two divers never won. For a two-player team the level is probably still too hard.

---

## How much to trust the bot
It flies a path it has worked out in advance and never gets lost in the dark. It does wobble, brake for corners, react 0.4 s late, aim up to 9° off, and need
1.8 s to walk to another turret. It drives the ship's stations directly, so it doesn't test the cabin. **Real crews will be slower, I'd guess 2-3 times.**

**A correction:** the first version of this page (commit `7543291`) said a fourth diver adds nothing. That was a bug in the bot: two gunners could swap turrets
forever without shooting. I fixed it and ran all 120 runs again. The numbers above are the new ones. The main conclusion didn't change.

## Fixes for the real levels, cheapest first

| Fix | Effort | Effect |
|---|---|---|
| **A crystal gate with two jellyfish** in each level | 1 h per level | Tested above: gives every station a reason |
| **Lock the goal** until N enemies are dead or a switch is hit | 1-2 h | Crude, works today |
| **Merge the beacon objectives** (`origin/feat/level-objectives`) | Built for the old small layouts, so maybe half a day | The crew has to go somewhere and defend it |
| **Longer caves:** 400-800 u of route instead of 60-180 | 1-2 h per level | Minutes instead of seconds |

A rule of thumb: the ship covers about **10 units per second** in a cave. So *target seconds x 10 = route length*, plus 5-15 s for every gate.

## Use the bot yourself
Press Play in `SampleScene`, then **Lumens > Playtest Bot**. It plays every level, The Long Descent included, with crews of 1 to 4, three times each, at 4x speed, and
writes `Logs/playtest.csv`. Run it after changing a layout: it also reports `NOPATH` if the ship can't fit through.
To play a single level: select its `LevelConfig`, then **Lumens > Play Selected Level**.
Code: `Scripts/Prototypes/PlaytestBot.cs`, `Scripts/Editor/PlayLevelMenu.cs` (editor only, not in builds).
