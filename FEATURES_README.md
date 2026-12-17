# Features

Each feature with screenshots, taken on 2026-12-17.
How it's wired: [GAME_API.md](GAME_API.md). Merging another branch: [merge notes](GAME_API.md#merge-notes-for-open-branches).

1. [Main menu and lobby](#1-deep-sea-main-menu-and-playable-submarine-lobby)
2. [Cave levels and vision cone](#2-dark-cave-levels-and-vision-cone)
3. [Atmosphere and living caves](#3-deep-sea-atmosphere-and-living-caves)
4. [Depth biomes](#4-three-depth-biomes)
5. [Hull, stations and divers](#5-hull-stations-and-divers)
6. [Shield and Hydro-Pulse](#6-360-shield-and-hydro-pulse)
7. [Flight, boost, turrets and combat](#7-flight-hydro-boost-turrets-and-combat)
8. [Finding the exit](#8-finding-the-exit)
9. [Pause menu, accessibility, hints and audio](#9-pause-menu-accessibility-controls-hint-and-audio)
10. [Gamepad rebinding and live prompts](#10-gamepad-rebinding-and-live-button-prompts)
11. [Beacon objectives and the locked exit](#11-beacon-objectives-and-the-locked-exit)
12. [Try it yourself](#12-try-it-yourself)

---

## 1. Deep-sea main menu and playable submarine lobby

**Main menu:** the real submarine, cave and water behind the title. Keys and gamepad buttons can be changed under [Controls](#10-gamepad-rebinding-and-live-button-prompts).

![Main menu with the submarine floating in a glowing cave](docs/showcase/01-main-menu.jpg)

**Lobby:** everyone who joins drops into the real submarine and can run around while the others join. Each diver gets a color and a card with their own keys.

![Three divers inside the submarine on the join screen](docs/showcase/01-lobby.jpg)

---

## 2. Dark cave levels and vision cone

- Six closed rock caves: the five older levels rebuilt, plus the new `Layout_Cavern`.
- The ship only sees what its light reaches. Rocks cast real shadows that follow their outline automatically.
- Passages are at least 25 units wide, so the 19-unit ship fits with its shield up.
- The darkness only exists in levels. `MapScene` is unchanged and fully visible.

![A rock ledge hiding everything behind it in shadow, next to a tall cave wall](docs/showcase/02-cave-shadows.jpg)

---

## 3. Deep-sea atmosphere and living caves

- Teal water that gets darker with depth, with misty rock silhouettes far behind.
- Swaying kelp, glowing violet polyps and bubbles rising from vents in the cave floor.
- A searchlight that turns toward where you steer.

![Violet polyps and kelp in the Cavern level, with the searchlight pointing down](docs/showcase/03-living-cave.jpg)

---

## 4. Three depth biomes

The look changes as a run goes deeper. It's visual only, the difficulty stays the same.

| Map rows | Biome |
|---|---|
| 1–3 | **Kelp Trench**: the teal look in the screenshots above |
| 4–5 | **Crystal Reef**: deep blue, crystals on the rocks |
| 6–7, boss included | **Volcanic Rift**: dark rock, embers and a red glow from below |

**Crystal Reef**

![Blue rocks covered in crystals on both sides of the ship](docs/showcase/04-crystal-reef.jpg)

**Volcanic Rift**

![Dark rock with glowing red edges and embers in the water](docs/showcase/04-volcanic-rift.jpg)

---

## 5. Hull, stations and divers

- Riveted armor plates and a warm cabin.
- Every station has a glowing icon: wheel, shield or crosshair. Arrows show which way each turret faces.
- Rings around the icons show cooldown and turret heat.
- A station, its turret's aim line and the shield tips take the color of the diver using them. Divers blink and look where they aim.

![Four divers at their stations, with cooldown rings on the wheel and the right turret](docs/showcase/05-ship-stations.jpg)

**Damage you can see:** cracks below 75 % hull, leaks and sparks below 50 %, a red "Hull critical" bar and an alarm below 30 %, and glowing cracks below 25 %.

![The same ship at 24 hull with glowing cracks, leaking bubbles and sparks](docs/showcase/05-hull-damage.jpg)

---

## 6. 360° shield and Hydro-Pulse

- Aim it like a turret: hold a direction and the arc swings there at 420° per second.
- It blocks enemy shots, scrapes off enemies stuck to the hull, and bounces the ship off walls with 0 damage.
- **Hydro-Pulse** (Use at the shield station, every 3 s) throws shots back at whoever fired them.

![Hydro-Pulse catching four enemy shots](docs/showcase/06-shield-pulse.jpg)

*The green shooters come from the test scenes. The six levels only have chasers so far, and those don't shoot.*

---

## 7. Flight, Hydro-Boost, turrets and combat

- **Flight:** top speed 12 u/s with quick turns, and water jets that show the thrust.
- **Hydro-Boost** (Use at the wheel, every 2.5 s): a burst of speed.
- **Camera:** looks ahead and zooms out at speed. *Combat Framing* also makes room for enemies hunting you from the edge of the screen.

![The ship boosting upward while chasers close in](docs/showcase/07-hydro-boost.jpg)

**Turrets** recoil and fire glowing bolts. **Enemies** die in three beats: flash, burst, fading embers.

![Two turrets firing, and a chaser exploding on the right](docs/showcase/07-turrets-and-deaths.jpg)

**Light orbs** drop from defeated enemies. The ship can't collect them yet: that needs the Light system.

![Golden Light orbs floating beside the ship](docs/showcase/07-light-orbs.jpg)

**Getting hit** flashes the screen edges red, also when the hit comes from the dark.

![Red screen edges just after the hull is hit](docs/showcase/07-damage-vignette.jpg)

---

## 8. Finding the exit

**A mint arrow** beside the ship points to the exit while it's off screen.

![Mint arrow pointing up and left, toward the exit](docs/showcase/08-goal-arrow.jpg)

**A glowing light** marks the exit itself. Once you can see it, the arrow disappears. In the six caves the exit starts locked: see [Beacon objectives](#11-beacon-objectives-and-the-locked-exit).

![The glowing exit, with no arrow on screen](docs/showcase/08-goal-beacon.jpg)

---

## 9. Pause menu, accessibility, controls hint and audio

**Pause** with `Esc`, or Start on a gamepad that has joined.
- Six sliders: master, effects and music volume, plus screen shake, flashes and rumble.
- **Abandon Run** needs a second press and ends the run, so a dying crew can't leave to get a fresh hull.

![Pause menu with six sliders, Abandon Run and Quit](docs/showcase/09-pause-menu.jpg)

**Controls hint:** the first level shows everyone's keys. Each hint fades once you've used it, or after about 12 seconds.

![Key hints in the bottom corners of the first level](docs/showcase/09-controls-hint.jpg)

**Audio:** calm music that gains a combat layer when enemies engage, and a limiter so big moments don't crackle.

**Performance:** about 150 FPS on average in a quiet level and 87 in a fight with 8 enemies and 4 turrets firing (Unity editor, 1080p, one PC).

---

## 10. Gamepad rebinding and live button prompts

Brought over from Bogdan's `feat/gamepad-rebind` (#13) and adapted to this game's look.

**Controls page:** every player has a keyboard and a gamepad column.
- Select a cell and press a button to rebind it. If that button is already in use, the two actions swap.
- Icons match the pad in your hands: Xbox (left) or PlayStation (right).
- The D-pad moves your diver too, and `A` / `Cross` confirms on the map.
- Layouts are saved per player. Keyboards and gamepads are numbered separately, so a pad never takes a keyboard player's place.

![Two captures of the Controls page side by side, with Xbox icons for Player 1 and PlayStation icons for Player 2](docs/showcase/10-controls-rebinding.jpg)

**Prompts show your real buttons** in the lobby (left) and inside levels (right). Here both pads moved Interact to `A` / `Cross`, and the keyboard player uses `F`.

![The lobby with three divers and their own keys, next to a level where the prompts say Cross and A](docs/showcase/10-lobby-and-prompts.jpg)

---

## 11. Beacon objectives and the locked exit

Brought over from Bogdan's `feat/level-objectives` (#14), with new art and new positions in all six caves.

**Light the beacons to open the exit.** Keep the hull next to one for 3.5 seconds. The charge drains if you leave early, so the crew has to stop and hold its ground.

| Cave | Beacons to light |
|---|---|
| Open Space, Zigzag, Pillars, Cavern | 2 of 3 |
| Narrow Gap | both |
| The Gauntlet (boss) | 4 of 5 |

The goal is shown under the level name at the start, and the count stays in the top-right corner. A gold arrow points to the nearest unlit beacon (left) until it's on screen. The ring shows the charge (right).

![Two moments at the same beacon: the gold arrow pointing to it, then its ring filling up beside the ship](docs/showcase/11-beacon-charging.jpg)

**The exit stays dim and locked** until enough beacons are lit. The message sits above the hull bar, and the top-left corner stays free for the Light counter.

![The ship touching the dim exit, with the message Light the beacons first above the hull bar](docs/showcase/11-exit-locked.jpg)

**Lit beacons keep their part of the cave bright.** Once the exit opens, it flares up and the arrow turns mint.

![A lit beacon on the right, and the mint arrow pointing up to the glowing open exit](docs/showcase/11-exit-open.jpg)

---

## 12. Try it yourself

1. **Full game:** open `Assets/Scenes/MainMenu.unity` and press Play.
2. **Everything in 25 seconds:** open `Assets/Scenes/JuiceTestScene.unity`, press Play, then `F11`. `F1` lists all the test keys.
3. **Switch a feature off:** untick it on `Assets/Resources/Juice/JuiceRoot.prefab`, under `JuiceCoordinator`.

**Demo videos:** the first Discord video (43 s) shows the submarine, boost, shield, turrets, hull damage and the exit. The new menu, lobby, pause menu, controls hint and biomes were added after it. Later clips also show experiments, such as new creatures and a boss, that are **not** on this branch.
