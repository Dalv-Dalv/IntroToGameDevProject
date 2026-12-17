using System.Collections;
using UnityEngine;

// Wakes the Leviathan once the ship is inside the arena. Killing it wins the level (Leviathan calls LevelManager.Complete), so a layout
// with this needs no Goal. Every new phase shakes a repair kit loose, so a crew that has been hit still has a chance.
// Position = the middle of the arena.
public class BossArena : MonoBehaviour {
    [SerializeField] Leviathan boss;
    [SerializeField] GameObject repairKit;
    [SerializeField] float wakeRadius = 42f;
    [Tooltip("Where it comes from, relative to the middle")]
    [SerializeField] Vector2 lurksAt = new(-58f, -26f);
    [SerializeField] float omen = 2.6f; // seconds between the first tremor and the boss

    Leviathan alive;
    Leviathan.Phase seen;
    bool woken;

    void FixedUpdate() {
        var ship = LevelGate.Ship;
        if (ship == null) return;
        if (!woken && Vector2.Distance(ship.position, transform.position) < wakeRadius) {
            woken = true;
            StartCoroutine(Wake());
        }
        if (alive == null || alive.Stage == seen) return;
        seen = alive.Stage;
        if (seen != Leviathan.Phase.Dying) DropKit(ship);
    }

    // The water goes quiet, something moves, then it's there
    IEnumerator Wake() {
        Vector2 from = (Vector2)transform.position + lurksAt;
        for (int i = 0; i < 3; i++) {
            JuiceAudio.Play(Sfx.Lose, from, 0.35f + 0.2f * i, 0.42f);
            JuiceCamera.Shake(0.22f + 0.1f * i);
            JuiceRumble.All(0.2f + 0.15f * i, 0.1f, 0.35f);
            JuiceVfx.Bubbles(LevelGate.Ship != null ? LevelGate.Ship.position : from, 16, 13f, 0.8f);
            yield return new WaitForSeconds(omen / 3f);
        }
        if (!LevelGate.IsPlaying || boss == null) yield break;
        alive = Instantiate(boss, from, Quaternion.identity);
        seen = alive.Stage;
    }

    void DropKit(Rigidbody2D ship) {
        if (repairKit == null) return;
        Vector2 toMiddle = (Vector2)transform.position - ship.position;
        Vector2 dir = toMiddle.magnitude > 6f ? toMiddle.normalized : Random.insideUnitCircle.normalized;
        Vector2 at = ship.position + dir * 19f;
        JuiceVfx.Ring(at, 0.5f, 5f, JuiceVfx.Hdr(new Color(0.45f, 1f, 0.72f), 2.4f), 0.5f, 0.2f);
        Instantiate(repairKit, at, Quaternion.identity);
    }

    void OnDrawGizmosSelected() {
        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, wakeRadius);
        Gizmos.DrawWireSphere(transform.position + (Vector3)lurksAt, 3f);
    }
}
