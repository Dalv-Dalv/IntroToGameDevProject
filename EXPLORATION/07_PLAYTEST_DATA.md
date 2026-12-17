# 07: What the bot crew says about the levels

**1. The six real levels are far too short, and nothing in them can stop you.** A bot crew won 120 of 120 runs. All six together are **73 seconds** of flying.
**2. It doesn't have to be that way.** In a test level with gates, chambers and a wreck, the same enemies that four divers beat 9 times out of 10
never let one or two through. Once the level adapts to the crew size, everybody has a chance (Part 3).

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
you, an angler hollow with a sunken wreck, two coral rings, a mine gallery, and a last hall with a second gate.

| Crew | Won | How far (median) | Time | Kills | Light |
|---|---|---|---|---|---|
| 1 | 0/10 | 548 u | 67 s | 4.2 | 8 |
| 2 | 0/10 | 557 u | 66 s | 7.1 | 14 |
| 3 | 3/10 | 697 u | 124 s | 12.6 | 29 |
| 4 | **9/10** | 757 u (finished) | 119 s | 18.9 | 42 |

**What does the work:** the places where the ship must stop. At a gate or the wreck somebody has to shoot while somebody else blocks. Everything else hurts
because you can't just leave.
**What to copy:** one gate with two jellyfish that can see it, or one wreck. An hour per level, no new code.

### Read this before trusting Part 2
- **I tuned the level against the bot.** It was too hard at first, so I weakened the second gate (520 to 260 HP), removed two jellyfish and two chasers from
  the last hall and added a repair kit. "Four divers win" was the goal, not a discovery. That fewer divers do worse on the *same* level is the finding.
- **The bot plays three-diver crews badly.** Its only gunner runs in circles when enemies come from all sides, and its pilot never leaves the wheel to help.
- **The solo bot is dumber than a solo player.** It only leaves the wheel at gates.
- Only crews of 3 and 4 stop at the wreck.
- **Two divers never won** this version. Part 3 fixes that.

---

## Part 3: the same level, adapted to the crew
`CrewSize` is a tiny component: "this object is only here for 3 to 4 players". With it, small crews meet fewer enemies and thinner gates, and get one more repair kit.
That's how The Long Descent is set up now. The table in Part 2 is from before.

| Crew | Won before | Won now | Time | Hull left (all runs) |
|---|---|---|---|---|
| 1 | 0/10 | **10/10** | 76 s | 68 |
| 2 | 0/10 | **4/10** | 82 s | 19 |
| 3 | 3/10 | **8/10** | 129 s | 48 |
| 4 | 9/10 | **8/10** | 125 s | 47 |

- For four, nothing important changed. 9 and 8 out of 10 are the same result.
- **Alone is now too easy and two is still the hardest.** Two bots are a pilot and a gunner with nobody on the shield. Two people would switch.
- It took two rounds of tuning, again against the bot.

**To use it:** add `CrewSize` to an enemy, spawner, gate or kit in a layout and set min and max. Nothing else to do.

---

## How much to trust the bot
It flies a path it has worked out in advance and never gets lost in the dark. It does wobble, brake for corners, react 0.4 s late, aim up to 9° off, and need
1.8 s to walk to another turret. It drives the ship's stations directly, so it doesn't test the cabin. **Real crews will be slower, I'd guess 2-3 times.**

**A correction:** the first version of this page (commit `7543291`) said a fourth diver adds nothing. That was a bug in the bot: two gunners could swap turrets
forever without shooting. I fixed it and ran all 120 runs again. Four smaller bot bugs turned up in The Long Descent; they can't happen in the six real levels. The numbers above are the new ones. The main conclusion didn't change.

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
