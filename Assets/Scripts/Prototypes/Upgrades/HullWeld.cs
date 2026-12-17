using System.Collections;
using UnityEngine;

// Repairs the hull where everyone can see it: a welding point jumps from crack to crack, sparks fly, HP climbs in ticks, and the
// cracks close by themselves (ShipJuice follows the HP). Use WeldCanister for a pickup, or call Begin as a node reward.
public class HullWeld : MonoBehaviour {
    const int Ticks = 12;

    Coroutine running;
    SpriteRenderer arc, glow;
    public bool IsWelding => running != null;

    public static HullWeld Begin(Rigidbody2D ship, float amount, float seconds = 2.6f) {
        if (ship == null || !ship.TryGetComponent(out Damageable hp) || hp.IsDead) return null;
        if (!ship.TryGetComponent(out HullWeld weld)) weld = ship.gameObject.AddComponent<HullWeld>();
        if (weld.running != null) weld.StopCoroutine(weld.running);
        weld.running = weld.StartCoroutine(weld.Run(hp, amount, seconds));
        return weld;
    }

    IEnumerator Run(Damageable hp, float amount, float seconds) {
        if (arc == null) {
            glow = ProtoGlow.Halo("WeldGlow", transform, 5);
            arc = ProtoGlow.Halo("WeldArc", transform, 6);
        }
        arc.enabled = glow.enabled = true;
        TryGetComponent(out ShipJuice looks);
        float angle = Random.Range(0f, 360f);
        Vector2 local = Vector2.zero;
        for (int i = 0; i < Ticks; i++) {
            if (hp == null || hp.IsDead || !LevelGate.IsPlaying) break;
            // On to the next seam every third tick: a real crack if there is one, else somewhere on the hull
            if (i % 3 == 0) {
                angle += Random.Range(80f, 150f);
                Vector2 spot = looks != null && looks.OpenCrack is { } crack ? crack : (Vector2)transform.position + Dir(angle) * 8.6f;
                local = transform.InverseTransformPoint(spot);
            }
            hp.Heal(amount / Ticks);
            JuiceAudio.Play(Sfx.Weld, transform.TransformPoint(local), 0.8f, Random.Range(0.9f, 1.15f));
            float end = Time.time + seconds / Ticks;
            Vector2 tangent = new Vector2(-local.y, local.x).normalized;
            while (Time.time < end) {
                local += tangent * (2.4f * Time.deltaTime); // runs along the seam
                Vector2 at = transform.TransformPoint(local);
                float flicker = Random.Range(0.6f, 1f);
                arc.transform.localPosition = glow.transform.localPosition = local;
                arc.transform.localScale = Vector3.one * (1.5f * flicker);
                arc.color = JuiceVfx.Hdr(new Color(0.8f, 0.95f, 1f), 6f * flicker);
                glow.transform.localScale = Vector3.one * (6f * flicker);
                glow.color = JuiceVfx.Hdr(new Color(0.45f, 0.8f, 1f), 1.6f) * new Color(1f, 1f, 1f, 0.5f * flicker);
                if (Time.deltaTime > 0f && Random.value < 0.6f) {
                    JuiceVfx.ShipBurst(at, (at - (Vector2)transform.position).normalized + Vector2.down * 0.6f, 120f, 2, Random.Range(10f, 24f), Color.Lerp(JuiceVfx.Amber, Color.white, Random.value * 0.6f), 0.3f, 0.5f, transform, true);
                }
                yield return null;
            }
        }
        arc.enabled = glow.enabled = false;
        running = null;
        if (hp == null || hp.IsDead) yield break;
        JuiceVfx.GlowRing(transform.position, 9f, 12.5f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 1.1f), 0.5f);
        JuiceAudio.Play(Sfx.BoostReady, transform.position, 1f, 0.8f);
    }

    static Vector2 Dir(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
}
