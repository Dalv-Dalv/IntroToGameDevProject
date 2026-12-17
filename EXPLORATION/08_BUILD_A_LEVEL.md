# 08: Build a long level in half an hour

The real levels are too short (`07_PLAYTEST_DATA.md`), and drawing long caves by hand is slow. These tools do the slow part. Everything is in the **Lumens** menu.

## Step by step
1. **Start.** New prefab with a `LevelLayout`, like the other `Layout_*`. Add an empty `ShipStart` and assign it. Add `Prefabs/Levels/Goal`.
2. **Draw the way.** *Lumens > New Cave Route*. The child objects are the points of the route, in order. Move them, duplicate them to get more. **Scale X is half the width** of the water:
   16-18 for a passage, 25-35 for a chamber. Red circles are too narrow for the ship.
3. **Make the cave.** Select the route, *Lumens > Build Cave From Route*. Takes less than a second. Change *Seed* for another shape, *Roughness* for smoother rock. Building again
   replaces the old walls (they're normal `CaveRock`s). Routes can cross themselves: the rock in between becomes an island.
4. **Put things in.** Plan on a reason to stop every 150-200 units:
   - `Encounter_CrystalGate`, then *Lumens > Fit Selected Gate To The Cave*
   - `Landmark_SunkenWreck` on the floor of a chamber
   - `EnemySpawner` with a small total, never endless near a gate
   - `Landmark_CoralRing` after a hard part, `Proto_WeldCanister` before the last one
5. **Small crews.** Add `CrewSize` to whatever is too much for 1 or 2 players.
6. **Test.** Make a `LevelConfig` (Create menu) with a name and the layout. Select it, *Lumens > Play Selected Level*. Then *Lumens > Playtest Bot* in Play Mode: it reports how long the
   level takes, who survives, and `NOPATH` if the ship doesn't fit through.
7. **Use it.** Add the `LevelConfig` to `RunConfig`.

Keep the route in the layout. **The goal arrow follows it** around bends; without a route it points straight at the goal, through the rock.

## Proof: The Drowned Garden
Made with exactly these tools. *Lumens > Play The Drowned Garden*. 648 units: coral rings, a jellyfish chamber with a gate, mines in the bend, a wreck, a tunnel with leeches, anglers, a
last hall with a second gate. Pictures: `img/garden_rings.jpg`, `img/garden_gate.jpg`.

Bots, first version, nothing adjusted afterwards, 5 runs each:

| Crew | Won | Time | Hull left (all runs) |
|---|---|---|---|
| 1 | 4/5 | 77 s | 44 |
| 2 | 4/5 (1 ran out of time) | 75 s | 68 |
| 3 | 3/5 | 90 s | 45 |
| 4 | 5/5 | 89 s | 89 |

Four divers have it a little too easy here. Real crews should need 3-4 minutes, because they're slower than the bot.

## Good to know
- The rock is two big polygons. Fine for these sizes: 124-139 FPS in this level.
- The numbers in the route are the plan, rough rock takes up to 3 units of it. The bot's `NOPATH` is the real test.
- I placed the enemies with a script, not by hand in the editor, so "half an hour" is my guess.
