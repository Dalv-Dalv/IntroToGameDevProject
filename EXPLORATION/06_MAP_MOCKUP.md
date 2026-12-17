# 06: Map mockup, a glowing depth chart

`Assets/Scenes/MapMockupScene.unity`, press Play. **Left / right** choose, **Enter** dives, **R** makes a new map.
Before: `img/map_today.jpg`. Mockup: `img/map_mockup_top.jpg`, `img/map_mockup_reef.jpg`, `img/map_mockup_boss.jpg`.

This is a *look*, for whoever owns the map. `MapScene` and `Scripts/Map/` weren't touched, and the mockup never loads a level or changes the real run.

## The idea
The crew looks at a sonar chart. The sea floor sinks along every route, so **the contour lines wrap around the paths by themselves**. Each new seed
gives a different landscape. The run goes *down*: teal, then indigo, then ember, the same three biomes the levels use.

It runs on the real `RunConfig` and `MapGenerator`, so every map you see is one the game could really produce.

## What a node tells you now
| | Today | Mockup |
|---|---|---|
| Type | Same white circle for every open node | Porthole = cavern, chest = wreck, hexagon = pressure lock, spiked eye = boss |
| Danger | - | 1 to 3 red lights under the node |
| Modifier | - | On the card: Blackout, Swarm, Riptide, Silent, Salvage |
| Depth and biome | - | On the card, and top left for the ship |
| Where you can go | Pulses slightly | Light runs along the open routes |

Threat and modifiers are **made up** from the node's position. They do nothing yet. They show how little is needed to make a path feel like a choice.

## Moving it into the real map
1. The floor and contour lines are one function, `BuildFloor`: it only needs node positions and links.
2. `SonarChart.Outline` has the four icons.
3. `MapView` can keep its logic (`Refresh`, `MoveToken`) and only swap what it draws.
4. Flip the vertical direction, or keep going up. The chart works both ways.

## Honest notes
- **Best part:** nobody has to explain it. Lines, lights and colour say where it's deep and dangerous.
- The card covers the far right column on some maps. The real version should move it to whichever side is free.
- With several players the choice needs votes: one small diver light per player around the node.
- 194-217 FPS. Building a map takes one short hitch.
