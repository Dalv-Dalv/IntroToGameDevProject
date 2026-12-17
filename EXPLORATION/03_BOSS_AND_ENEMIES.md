# 03: The Leviathan and the four creatures

Everything here is playable in `Assets/Scenes/DeepSeaPrototypesScene.unity`. Press Play, then:
**1** jellyfish · **2** angler · **3** leeches · **4** shellback · **5** chasers · **6** boss · **F7** auto-fire · **F8** god mode · **F1** all commands.

Code: `Assets/Scripts/Prototypes/`. Prefabs: `Assets/Prefabs/Prototypes/`. No core enemy or combat script was changed.

---

## 1. Abyssal Leviathan

A 43-unit eel for The Gauntlet. The head steers, and the body follows the path the head took.
Images: `img/boss_hunt.jpg`, `img/boss_lane.jpg`, `img/boss_stunned.jpg`, `img/boss_core.jpg`, `img/boss_death.jpg`.

### The fight

| Phase | Starts | What it does | What the crew does |
|---|---|---|---|
| **Hunt** | 6 nodes | Circles the ship. The 3 closest nodes glow hot and spit slow orbs | Turrets hit the nodes, shield follows the orbs |
| **Fury** | 3 nodes left | Also charges straight through. A red lane shows it 1.25 s ahead and stops turning for the last 0.35 s | Helm boosts out of the lane, **or** the shield faces it |
| **Exposed** | 0 nodes | Fans of 5 orbs from the mouth. The core opens for 4.2 s after each charge | Everyone on one target |
| **Death** | Core at 0 | Blows up link by link from the tail, then silence, then the head | Cheer |

**The key moment:** catch the charge on the shield, and it's stunned for 4.5 s with its core open, *in any phase*. It costs nothing but nerve: the shield
player has to turn toward the thing everybody else is running from.

**The body is armor.** Bolts spark off it, so spraying doesn't work. A destroyed node lets shots through, so the eel gets easier to see past.

### Which stations does it need?
Hunt: turrets + shield. Fury: helm + shield. Exposed: shield, then all turrets. Each phase asks for a different pair, and with three divers there's
always one seat too few.

### Numbers (Inspector of `Proto_AbyssalLeviathan`)

| | Value | Why |
|---|---|---|
| Node HP | 130 | 1.3 s of one turret that never misses |
| Core HP | 620 | 2 windows with 2 good turrets |
| Reflected orb on a node or the core | 35 + 7 | One good pulse is worth 4 bolts |
| Ram / body touch / orb | 24 / 7 / 7 | 4 rams sink a full hull |
| Charge speed | 52 u/s | The ship does 12. You can't outrun it, only sidestep it |

### Tested with a bot crew
Auto-fire on all four turrets, holding position, no dodging, no god mode. One run each, so treat them as rough.

| Crew | Result | Hull left | Notes |
|---|---|---|---|
| Nobody on the shield | **Lost after 42 s** | 0 | Boss still had nodes left |
| Shield always perfect | **Won after 70 s** | 86 | 9 orbs reflected, 5 stuns |

Real players will land somewhere in between, I'd guess 2-3 minutes. If playtests run long, lower core HP first.

### Two bugs the bot found
- Orbs were aimed when the wind-up *started*, but the eel swims 15 units before they leave: every one missed. It now keeps aiming until the shot goes.
- After a ram, the rest of the body slid across the hull and cost another 21 HP. Touching is now free for 2.5 s after a ram.

### To put it in the real game
**Already built as a real level: The Leviathan's Lair.** Menu **Lumens > Play The Leviathan's Lair**, or set `Level_LeviathanLair` as the boss level in `RunConfig`. It's
a shaft that opens into an arena of about 130 x 110 units. Three tremors, then it's there. Every new phase shakes a repair kit loose. Killing it wins the level.
Pictures: `img/lair_hunt.jpg`, `img/lair_fury.jpg`.

| Simulated crew | Result (1 to 2 runs each, so only a hint) |
|---|---|
| Pilot, shield, 2 gunners | Won, boss dead after 68 and 87 s, hull 93 and 86 |
| Pilot, shield, 1 gunner | Still fighting after 92 s: hull 79, half of the nodes left. Probably 3-4 minutes |
| Pilot, 1 gunner, nobody on the shield | Lost after 38 and 53 s |

The shield decides this fight, at last. For three or fewer players, lower the nodes' health (`Damageable` on the node prefab parts) so it doesn't drag.

To put it into another layout instead:

1. Duplicate `Layout_Gauntlet`, remove the 3 spawners, and add the prefab about 50 units from `ShipStart`. It needs open water: **at least 80 x 60 units**.
2. The boss calls `LevelManager.Complete()` itself. Remove the Goal, or keep it closed until then.
3. Set the new layout on the boss `LevelConfig`.

### What's weak
- It ignores walls: it swims *behind* the rocks, which looks fine, but charges pass through them too. In a tight cave it needs a wall check.
- Its call is the "lose" sound pitched down. It deserves its own.
- In the Fury phase it can aim while partly off screen. The lane helps, but an arrow at the screen's edge would be fairer.

---

## 2. The creatures

| | HP | Damage | Hardest for | Counter |
|---|---|---|---|---|
| **Lantern Jellyfish** | 45 | 7 per orb, 3 orbs | Crews without a shield player | Face it, pulse: the orbs fly home |
| **Angler Stalker** | 70 | 15 per bite | Greedy helms | Its orb never pulses. Spot it, shoot first. After a lunge it's slow for 1.7 s |
| **Barnacle Leech** | 25 | 2 per second each | Ships that don't look around | One sweep of the shield clears a side |
| **Armored Shellback** | 95 | 12 per bump | Crews that only shoot forward | Fly around it (it turns 48° per second), pulse it open, or reflect somebody else's shot at it |

Close-ups: `img/creatures_closeup.jpg`. Together: `img/creatures_brawl.jpg`. The trap: `img/angler_lure.jpg`.

### Verified in Play Mode
- Jellyfish: 3 orbs per volley, a reflected one hurt it (45 → 38).
- Angler: lurk, rear up, lunge, spent, slip away. Only the lure is visible while it lurks.
- Leeches: latch, drink (the gut fills with light), and the shield sweep flung off every one.
- Shellback: front blocked a full second of turret fire (95 → 95), the back didn't (95 → 85), a pulse opened it, a reflected shot pierced it (95 → 67).
- 8 creatures at once with auto-fire: 88 FPS average at 1080p in the editor.

### Honest ranking
1. **Angler: keep.** The best of the four. People will remember being fooled by it.
2. **Jellyfish: keep.** It gives the shield a job, which the game needs most.
3. **Leech: keep**, in groups of 3-4. One alone is a chore.
4. **Shellback: tweak.** The idea works, but with one ship and four fixed turrets, "flank it" mostly means "the helm flies past". Pair it with jellyfish so there is something to reflect.

### Using them in a level
Drag a prefab into a layout, or into an `EnemySpawner`'s entries. They drop Light like any enemy. Start with **2 jellyfish + 3 chasers**: the shield
and the turrets get different jobs at the same time.

### Swapping in real art
Behavior and looks are separate components. Delete the `…Visual` component, add sprites or a Blender model, done. Keep one `SpriteRenderer` whose
size and colour match the creature: the hit and death effects scale with it.

---

## A new look for `Enemy_Chaser`
The only enemy in the real levels is an orange circle. This makes it a fish of hot coal, **without changing the prefab or how it behaves**.
Before and after: `img/chaser_today.jpg`, `img/chaser_new.jpg`. Close-ups: `img/chaser_states.jpg`.

**Try it:** tick *Enable Chaser Look* on `JuiceRoot` (works live in Play Mode). It's off, because the Chaser belongs to a teammate.

| You see | It means |
|---|---|
| Dim, eye half shut | It hasn't noticed you |
| Bright, fins up | It's hunting you |
| Jaw opening, throat glowing hot | It's about to bite |
| Jaw shut and dark | It just bit. Harmless for 0.75 s, the real cooldown of its `ContactDamage` |

12 at once: 133-143 FPS. Hits, deaths and the threat arrows work as before.
**Keep.** It's the biggest change to how the real levels look for one tick of a box. The collision circle is still 0.6 units, so shots at the tail miss.
