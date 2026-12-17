# 02: Depth biomes and art direction

Three looks for the same levels. Each one is a small asset in `Assets/Data/Biomes/`, and no layout, prefab or scene had to change.
**Off by default:** `SampleScene` looks exactly as before until someone turns it on.

## Try it
1. Press Play in `SampleScene`, then select `JuiceRoot` (under *DontDestroyOnLoad*) → `JuiceCoordinator` → *Depth biomes*.
2. Drag an asset from `Data/Biomes` into **Preview Biome**. The running level changes at once. Edit the asset, then clear and reassign it to see the change.
3. To make a run descend through all three, tick **Enable Depth Biomes** on `Resources/Juice/JuiceRoot.prefab`.

## The three

| | Twilight Kelp Trench | Bioluminescent Crystal Reef | Volcanic Abyssal Rift |
|---|---|---|---|
| Image | `img/biome_kelp.jpg` | `img/biome_crystal.jpg` | `img/biome_rift.jpg` |
| Water | Teal, lighter toward the surface | Midnight indigo | Charcoal, magma glow from below |
| Rock | Slate, mint rim, green moss | Cobalt, electric blue rim | Near black, burning orange rim |
| Grows | Kelp, grass, vines, violet polyps | Faceted crystal clusters, cyan and gold | Obsidian spires with molten tips, red worms |
| Drifts | Marine snow, sinking | Gold spores, hovering | Embers, rising |
| Feels | Curious | Wonder, a little cold | Pressure |

The first one *is* today's look: every default in `CaveBiome` equals the old constants.

## How a run descends
`img/biome_descent_7_rows.jpg` shows one run. `JuiceCoordinator` splits the map's rows evenly: rows 1-3 Kelp, 4-5 Crystal, 6 and the boss Rift.

Two layouts repeat in a 7-row run. In the sheet, Pillars appears in the Reef and again in the Rift, and it reads as a different place. That's the real value: **biomes multiply 6 layouts by 3**.

**For the map (Teammate: Map):** tint each row band with the biome's `waterTop` and name it once when the crew crosses into it.

## What was measured (1920x1080, in the editor)

| | Average FPS | Note |
|---|---|---|
| Kelp | 147-160 | same as before biomes |
| Crystal | 147-157 | |
| Rift | 152-159 | |

Short dips to 32-50 FPS show up in the first second after a level loads, in every biome including the default. They come from loading, not from biomes.

## Can you still read the fight?
The worry was red-orange enemy shots on red water. Look at `img/biome_rift_combat.jpg`:
- **Shots: fine.** Their yellow-white core is far brighter than the water, which is dark and low in saturation behind the ship.
- **Threat chevrons: weaker** than in the other two biomes. They're thin, red and don't glow.
- **Orange chasers: the weak spot.** `Enemy_Chaser` is amber, close to the ember colour. A cooler rim light on enemies would fix it without touching the prefab.

**Rule for new biomes:** keep the water behind the ship under about 12 % brightness, and put strong colour at the screen's edges (rock rims, floor glow).

## What worked, what didn't
- ✅ Rock rim colour does most of the work. It costs nothing and changes the whole mood.
- ✅ The glow from below in the Rift. One sprite, and the level suddenly has a *down*.
- ⚠️ Crystals needed a second pass: lit like plants they looked like grey shards. They have to glow by themselves.
- ⚠️ At the very start of a level the Reef is the weakest of the three, because the camera sees mostly open water. Its best shots are next to walls.
- ❌ The far cavern silhouettes have the same shapes in all three. Pointed ones for the Reef and columns for the Rift would help.

## Next steps
1. One ambience sound per biome (crystal chimes, a low rumble).
2. One hazard per biome, so they *play* differently too: currents in Kelp, brittle crystals in the Reef, vents in the Rift (all three exist in the prototype scene, see Wave 5).
3. A fourth look for the Gauntlet alone: no light from above at all.

## Art direction, across scenes
| Scene | Before | Now |
|---|---|---|
| Main menu | Yellow logo, purple planet (`img/menu_before.jpg`) | The real ship in a real cave (`img/menu_after.jpg`) |
| Join screen | White text on blue (`img/lobby_before.jpg`) | Divers drop into the ship and run around (`img/lobby_after.jpg`) |
| Map | Brown dashes on parchment | Unchanged, it belongs to a teammate |
| Level | Deep sea | Deep sea, with three optional depths |
