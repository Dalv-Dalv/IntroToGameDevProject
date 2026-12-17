# 04: Upgrades and co-op synergy

Three prototypes in `DeepSeaPrototypesScene`. Keys: **7** sonar · **8** overcharge on/off · **9** damage the hull and drop a weld canister · **F7** auto-fire.
Code: `Assets/Scripts/Prototypes/Upgrades/`. Each is **one component on the ship**: add it and it works, remove it and nothing is left. No weapon, module
or shield code was changed.

---

## 1. Sonar Ping
`SonarPing` · images: `img/sonar.jpg`

A ring of sound races out. The camera pulls back for two seconds, and the cave draws itself in glowing lines out of pure black, with a red blip
for every living thing.

- **Why it's good:** the only moment when the crew sees *where they are*. It turns the darkness from an obstacle into a question they can ask.
- **How it works:** the vision mask blacks out everything in the world, so the sonar draws on the HUD instead. Outlines come from the rocks' own
  colliders: it works in every level with no setup.
- **Cost:** 438 outline pieces in this scene, 107-134 FPS while it runs.

**What it still needs: a price.** Right now it's free information. Pick one:
1. **It wakes whatever it touches.** Best fit for the theme. Needs a small public `Alert()` on `EnemyBrain`.
2. It costs Light (about 6).
3. A long cooldown (20 s instead of 6).

**Who triggers it?** Proposal: the helm, by *holding* Interact for half a second. A tap still boosts.

## 2. Overcharge
`Overcharge` · image: `img/overcharge.jpg`

Boost or pulse **while** somebody fires (within 0.35 s, in either order), and for 2 s all turrets shoot gold bolts that hit for 22 instead of 10. Each
bolt plays the next note of a rising scale.

- **Why it's good:** nobody has to learn a new button. The helm already boosts, gunners already shoot. The game just notices when they do it together,
  and then they start counting down out loud.
- **The sound is the reward.** The scale only climbs while the crew keeps firing.
- **Cooldown 3 s after it ends.** Without it, one player holding fire makes every boost an overcharge, and the timing stops mattering.

**To watch in playtests:** gunners fire almost all the time, so today it's *really* the helm's timing. If it triggers by accident too often, ask for a shot that
*starts* within the window.

## 3. Weld Burst
`HullWeld`, `WeldCanister` · image: `img/weld.jpg`

A canister heals 40 HP over 2.6 s. A blue-white welding point jumps from crack to crack, sparks rain down, the hull bar climbs in ticks, and the
cracks really close.

- **Why it's good:** the hull already shows its damage. Now it also shows its repair, so healing feels earned and not like a number changing.
- **As a map reward:** `HullWeld.Begin(ship, 40)` from anywhere. It fits an Items node, or the "+25 HP per level" idea in the design bible.
- In the sandbox, one canister sits **behind the brittle crystal**, so a shortcut has something at the end of it.

**Not a `Pickup` on purpose.** Pickups belong to the Light system and need an `IResourceReceiver`. This only touches `Damageable.Heal`.

---

## Verified in Play Mode
| Check | Result |
|---|---|
| Sonar hears rocks and creatures beyond the cone | 438 pieces, 10 blips |
| Sonar respects its cooldown, camera returns to its size | yes |
| Overcharge doesn't trigger without a boost or pulse | yes |
| Boost while firing triggers it once, ends after 2 s | yes |
| Canister taken, hull 35 → 75 | yes |
| Errors, time scale afterwards | 0, exactly 1 |
| FPS, lowest average (overcharge, with two creatures) | 89-94 |

## Next ones worth building
In this order, from the list in the design bible:
1. **Return to sender:** a reflected shot that kills its own shooter drops double Light. `ReflectedShots` already reports the hit, so it's about an hour.
2. **Plasma Lance** turret: hold, release, pierce. Makes gunners care about *when*.
3. **Twin Arc** shield: two 60° arcs. Changes how the shield player moves.

## Honest ranking
1. **Sonar: keep**, once it has a price.
2. **Overcharge: keep**, tune with real players.
3. **Weld: keep** for the visual. The canister itself is an ordinary health pack, and that's fine.

---

## Two more turret weapons
Prototype scene, **F9** switches all four turrets: bolts, flak, plasma lance. Pictures: `img/turret_flak.jpg`, `img/turret_lance.jpg`, `img/turret_lance_charge.jpg`.

- **Flak:** slow shells that burst by themselves next to an enemy. The ring shows exactly what gets hurt. Forgives bad aim.
- **Plasma lance:** hold to charge (1.25 s), then one beam goes through everything in line until it hits rock. **It pushes the whole ship back** (3 u/s), so the
  gunner can ruin the pilot's parking, or save it.

### Seconds until everything is dead
One turret, perfect aim, targets that don't move, one run each:

| Target | Bolts | Flak | Lance |
|---|---|---|---|
| 6 chasers in a clump | 2.6 | **2.1** | 4.6 |
| 4 chasers in a row | 1.7 | 4.4 | **1.3** |
| 5 chasers spread out | **4.0** | 5.4 | 7.9 |
| One big target, 200 HP | **2.6** | 5.2 | 2.9 |
| A shellback (moves) | **4.4** | 6.1 | never: its armor faces the ship |

So they're side-grades, not upgrades: the normal gun stays the best all-rounder. That's what makes a "swap a weapon" node a real choice.

**The table flatters bolts.** They need good aim, and flak doesn't. I haven't measured that: try both with friends before changing any number.
My first version of this test was wrong (targets got knocked out of range) and I balanced on it for a while. The table is from the fixed test.

**Verdict:** lance **Keep**, the recoil makes it a co-op weapon. Flak **Tweak**, it needs real players to prove itself.
**To use one in a run:** `TurretVariant.Fit(weapon, 1 or 2)` on one turret. One special turret out of four is more interesting than four: somebody has to run to it.

---

## Landmarks: places to stop, and places to fly
Both are in the prototype scene (**F2** until "Sunken Wreck" / "Coral Rings") and in The Long Descent.

**Sunken wreck** (`img/wreck_winching.jpg`, `img/wreck_open.jpg`). Stay close for 14 seconds and a cable winches the cargo up: 4 Light and a repair kit. The winch is loud, so
2, then 3, then 4 chasers arrive. Fly off and the cargo slowly sinks back. The chasers also push the ship, so **somebody has to hold the wheel the whole time**:
one pilot, one shield, and never enough gunners. A ring around the ship shows how far it is.
**Verdict: Keep. The best co-op moment in this whole branch**, and it doubles as an objective: let the goal open when `SunkenWreck.IsOpen`.

**Coral rings** (`img/coral_rings.jpg`). The ship flies *through* them, half the ring in front and half behind. Each one throws you forward (up to 20 u/s, the engine does 12),
and rings in a row play a rising scale.
**Verdict: Keep.** Cheap joy for the pilot between two fights. They make a level shorter, so put them after a hard part, never instead of one.
