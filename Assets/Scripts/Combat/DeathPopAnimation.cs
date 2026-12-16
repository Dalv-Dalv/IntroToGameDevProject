using UnityEngine;

class DeathPopAnimation : MonoBehaviour {
    private SpriteRenderer sr;
    private Color color;
    private float duration;
    private float startSize;
    private float endSize;
    private float elapsed;

    public void Init(SpriteRenderer renderer, Color popColor, float popDuration, float from, float to) {
        sr = renderer;
        color = popColor;
        duration = Mathf.Max(0.01f, popDuration);
        startSize = from;
        endSize = to;
        Apply(0f);
    }

    void Update() {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        Apply(t);
        if (t >= 1f) Destroy(gameObject);
    }

    private void Apply(float t) {
        float size = Mathf.Lerp(startSize, endSize, t);
        transform.localScale = new Vector3(size, size, 1f);
        var c = color;
        c.a = Mathf.Lerp(color.a, 0f, t);
        sr.color = c;
    }
}
