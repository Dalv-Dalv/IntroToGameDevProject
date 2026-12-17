# Lumens in a Dangerous Space

A local co-op game for 1–4 players who crew one submarine in the dark deep sea. Run between the stations inside the ship to steer, shoot
and turn the shield, and find the way out of each cave before the hull gives in. Made in Unity.

![Main menu with the submarine floating in a glowing cave](docs/showcase/01-main-menu.jpg)

| | |
|---|---|
| ![Four divers at their stations](docs/showcase/05-ship-stations.jpg)<br>**One ship, up to four divers** | ![Hydro-Pulse catching enemy shots](docs/showcase/06-shield-pulse.jpg)<br>**Throw shots back with the shield** |
| ![Turrets firing and an enemy exploding](docs/showcase/07-turrets-and-deaths.jpg)<br>**Four turrets against the dark** | ![Dark rock with a red glow from below](docs/showcase/04-volcanic-rift.jpg)<br>**Caves that change as you go deeper** |

Every feature, with screenshots: **[FEATURES_README.md](FEATURES_README.md)**

---

## Quick start

1. Open the project in **Unity 6000.6.4f1** (URP, 2D Renderer). The images use Git LFS, so install it before cloning.
2. Open `Assets/Scenes/MainMenu.unity` and press Play.
3. Choose **Play**, press a join key (below), then **Interact** to start the run.
4. On the map, pick a level with left / right and **Interact**. In the level, follow the mint arrow to the exit.

Shortcut in the editor: press Play in `SampleScene` or `MapScene` and you start with one keyboard player (P1).

---

## Controls

Gamepads and up to four players on one keyboard, in any mix. Keys and gamepad buttons can be changed per player in the main menu under **Controls**; the join keys and the gamepad's movement can't.

| | Gamepad | Keyboard P1 | Keyboard P2 | Keyboard P3 | Keyboard P4 |
|---|---|---|---|---|---|
| **Join** | `Start` | `Space` | `Enter` | `Right Shift` | `Numpad Enter` |
| **Move / aim** | Left stick / D-pad | `W` `A` `S` `D` | Arrow keys | `Y` `G` `H` `J` | `O` `K` `L` `;` |
| **Jump** | `A` / `Cross` | `W` | `Up` | `Y` | `O` |
| **Interact** | `RT` / `R2` | `E` | `/` | `U` | `P` |
| **Back** | `LT` / `L2` | `Q` | `'` | `T` | `I` |

**On foot**

| Action | How |
|---|---|
| Climb a ladder | Up / down on the ladder |
| Drop through a platform | Hold down + **Jump**. Gamepad only by default: on the keyboard, Jump is also the up key. Use the ladders there |
| Take a station | **Interact** next to it |
| Leave a station | **Back** |

**At a station**

| Station | Move / aim | Interact |
|---|---|---|
| **Helm** | Steer the ship | **Hydro-Boost**: a burst of speed, every 2.5 s |
| **Turret** (4) | Aim | Hold to **fire** |
| **Shield** | Point the shield in any direction | **Hydro-Pulse**: throws enemy shots back and blasts enemies away, every 3 s |

**Pause:** `Esc`, or `Start` on a gamepad that has joined. **Editor and development builds:** `F8` lights every beacon, `F9` wins the level, `F10` loses it.

The bare hull bounces off walls and takes damage. A shield facing the wall takes the hit for free.

---

## For developers

- **[GAME_API.md](GAME_API.md)**: how everything is wired, recipes (new enemy, station or level), known gotchas and merge notes.
- **[PROJECT_OVERVIEW.md](PROJECT_OVERVIEW.md)**: what works, what's missing, and where things are.
- **Test scenes:** `JuiceTestScene` (`F1` lists all keys, `F11` plays a 25-second showcase) and `EnemyTestScene`.
