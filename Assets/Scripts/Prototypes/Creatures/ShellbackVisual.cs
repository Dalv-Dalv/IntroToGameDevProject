using UnityEngine;

// A nautilus: ridged dark shell in front, soft glowing body and tentacles behind. The bright side is the side to shoot, and the shell
// flares where it stops a hit.
[RequireComponent(typeof(ShellbackArmor), typeof(ShellbackBehavior))]
public class ShellbackVisual : CreatureVisual {
    const int ShellPoints = 34, Tentacles = 6, Ridges = 5;
    static readonly Color ShellDark = new(0.15f, 0.19f, 0.28f), ShellEdge = new(0.62f, 0.74f, 0.84f);

    ShellbackArmor armor;
    ShellbackBehavior mind;
    Transform pose;
    SoftShape shell, flesh;
    readonly LineRenderer[] ridges = new LineRenderer[Ridges];
    readonly SoftRope[] ropes = new SoftRope[Tentacles];
    SpriteRenderer core, spark, eye;
    readonly Vector2[] shellLine = new Vector2[ShellPoints], fleshLine = new Vector2[18];
    float open;

    protected override void Build() {
        armor = GetComponent<ShellbackArmor>();
        mind = GetComponent<ShellbackBehavior>();
        pose = new GameObject("Pose") { layer = gameObject.layer }.transform;
        pose.SetParent(transform, false);
        for (int i = 0; i < Tentacles; i++) ropes[i] = new SoftRope("Tentacle", transform, 10, Random.Range(2.6f, 3.6f), 0.4f, 1.5f, 5);
        flesh = new SoftShape("Flesh", pose, fleshLine.Length, 6);
        core = ProtoGlow.Halo("Core", pose, 7);
        shell = new SoftShape("Shell", pose, ShellPoints, 8);
        for (int i = 0; i < Ridges; i++) {
            ridges[i] = ProtoGlow.Line("Ridge", pose, 12, 0.16f, 0.9f, 9);
            ridges[i].useWorldSpace = false;
        }
        eye = ProtoGlow.Halo("Eye", pose, 10);
        spark = ProtoGlow.Halo("Spark", transform, 11);

        // A dome over the front that curls in behind: two thirds of a circle with a lip at both ends
        for (int i = 0; i < ShellPoints; i++) {
            float u = i / (ShellPoints - 1f);
            if (u < 0.72f) { // outside
                float a = Mathf.Lerp(-118f, 118f, u / 0.72f), bump = 1f + 0.035f * Mathf.Cos(a * Mathf.Deg2Rad * 11f);
                shellLine[i] = Dir(a) * (2.75f * bump * (1f + 0.06f * Mathf.Cos(a * Mathf.Deg2Rad)));
            } else { // inside, back again
                float a = Mathf.Lerp(106f, -106f, (u - 0.72f) / 0.28f);
                shellLine[i] = Dir(a) * 1.1f + new Vector2(-0.35f, 0f);
            }
        }
        for (int i = 0; i < Ridges; i++) {
            float a = Mathf.Lerp(-82f, 82f, i / (Ridges - 1f));
            for (int k = 0; k < 12; k++) {
                float t = k / 11f;
                ridges[i].SetPosition(k, Dir(a + t * 34f - 12f) * Mathf.Lerp(1.45f, 2.6f, t));
            }
        }
    }

    protected override void Draw(float dt) {
        open = Mathf.MoveTowards(open, armor.IsOpen ? 1f : 0f, dt / 0.15f);
        pose.localRotation = Quaternion.Euler(0f, 0f, mind.Angle);
        pose.localPosition = armor.Facing * (-0.25f * Mathf.Clamp01(1f - (Time.time - armor.LastBlock) / 0.12f)); // recoils from a blocked hit

        float beat = 0.8f + 0.2f * Mathf.Sin(Clock * (3f + 9f * open));
        for (int i = 0; i < fleshLine.Length; i++) {
            float a = i * Mathf.PI * 2f / fleshLine.Length;
            float r = 1.35f + 0.1f * Mathf.Sin(a * 3f + Clock * 2f) + 0.3f * open;
            fleshLine[i] = new Vector2(Mathf.Cos(a) * r * 0.95f - 1.25f - 0.5f * open, Mathf.Sin(a) * r);
        }
        Color soft = Color.Lerp(glow, JuiceVfx.Amber, 0.35f * open);
        flesh.Draw(fleshLine, new Vector2(-1.2f, 0f), Lit(Color.Lerp(soft, Color.white, 0.25f)), Lit(soft * 0.45f + Color.black * 0.55f), Lit(soft), 0.2f);
        core.transform.localPosition = new Vector3(-1.5f - 0.4f * open, 0f, 0f);
        core.transform.localScale = Vector3.one * (3.6f + 1.6f * open) * beat;
        core.color = JuiceVfx.Hdr(soft, 1.2f + 1.4f * open + 2f * Flash) * new Color(1f, 1f, 1f, 0.6f);

        float since = Time.time - armor.LastBlock, clang = Mathf.Clamp01(1f - since / 0.16f);
        Color edge = Color.Lerp(ShellEdge, Color.white, clang);
        shell.Draw(shellLine, new Vector2(1.7f, 0f), Color.Lerp(ShellDark * 2.4f, ShellEdge, 0.3f * clang) + Color.black, ShellDark, edge, 0.17f);
        for (int i = 0; i < Ridges; i++) ridges[i].startColor = ridges[i].endColor = ProtoGlow.Fade(Color.Lerp(new Color(0.32f, 0.45f, 0.56f), Color.white, clang * 0.7f), 0.55f);
        eye.transform.localPosition = new Vector3(-0.85f, 0.95f, 0f);
        eye.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
        eye.color = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Amber, Color.white, 0.4f), 2.4f);
        spark.enabled = clang > 0f;
        spark.transform.position = armor.LastBlockPoint;
        spark.transform.localScale = Vector3.one * (2.4f * clang);
        spark.color = JuiceVfx.Hdr(Color.white, 3f * clang);

        Vector2 back = -armor.Facing, side = new(-back.y, back.x), at = (Vector2)transform.position + (Vector2)pose.localPosition;
        for (int i = 0; i < Tentacles; i++) {
            float u = (i + 0.5f) / Tentacles * 2f - 1f;
            ropes[i].Update(at + back * (1.9f + 0.4f * open) + side * (u * 1f), (back + side * (u * 0.55f)).normalized, 13f, 26f, Clock + i * 1.9f, dt, 1f + 0.25f * open);
            ropes[i].Line.startColor = Lit(soft);
            ropes[i].Line.endColor = ProtoGlow.Fade(Color.Lerp(soft, Color.white, 0.3f), 0.35f);
        }
    }

    void OnDestroy() {
        shell?.Release();
        flesh?.Release();
    }
}
