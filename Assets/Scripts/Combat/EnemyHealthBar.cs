using UnityEngine;

// Keep the bar upright and independent of the enemy's scale.
[RequireComponent(typeof(Damageable))]
public class EnemyHealthBar : MonoBehaviour {
    [SerializeField] private Vector2 offset = new Vector2(0f, 0.9f);
    [SerializeField] private Vector2 size = new Vector2(1f, 0.12f);
    [SerializeField] private float showTime = 2f;
    [SerializeField] private int sortingOrder = 50;

    [Header("Colors")]
    [SerializeField] private Color backgroundColor = new Color(0.05f, 0.05f, 0.05f, 0.6f);
    [SerializeField] private Color lowColor = Color.red;
    [SerializeField] private Color highColor = Color.green;

    private Damageable damageable;
    private Transform bar;
    private SpriteRenderer background;
    private SpriteRenderer fill;
    private float visibleUntil = -1f;
    private float fraction = 1f;

    void Awake() {
        damageable = GetComponent<Damageable>();
        Build();
        SetVisible(false);
    }

    void OnEnable() {
        damageable.OnHealthChanged += HandleHealthChanged;
    }

    void OnDisable() {
        damageable.OnHealthChanged -= HandleHealthChanged;
        visibleUntil = -1f;
        if (bar != null) SetVisible(false);
    }

    void OnValidate() {
        size = new Vector2(Mathf.Max(0.01f, size.x), Mathf.Max(0.01f, size.y));
        showTime = Mathf.Max(0f, showTime);
    }

    void LateUpdate() {
        if (bar == null) return;

        bool show = visibleUntil >= 0f && Time.time < visibleUntil && !damageable.IsDead && LevelGate.IsPlaying;
        SetVisible(show);
        if (!show) return;

        Vector3 parentScale = transform.lossyScale;
        float sx = Mathf.Approximately(parentScale.x, 0f) ? 1f : 1f / parentScale.x;
        float sy = Mathf.Approximately(parentScale.y, 0f) ? 1f : 1f / parentScale.y;
        bar.localScale = new Vector3(sx, sy, 1f);
        bar.SetPositionAndRotation(transform.position + (Vector3)offset, Quaternion.identity);

        // Left-anchored fill: shrinks toward the left edge
        fill.transform.localScale = new Vector3(size.x * fraction, size.y, 1f);
        fill.transform.localPosition = new Vector3(-size.x * 0.5f + size.x * fraction * 0.5f, 0f, 0f);
        background.transform.localScale = new Vector3(size.x, size.y, 1f);
        fill.color = Color.Lerp(lowColor, highColor, fraction);
    }

    private void Build() {
        var go = new GameObject("HealthBar");
        bar = go.transform;
        bar.SetParent(transform, false);

        background = MakeSprite("Background", backgroundColor, sortingOrder);
        fill = MakeSprite("Fill", highColor, sortingOrder + 1);
    }

    private SpriteRenderer MakeSprite(string spriteName, Color color, int order) {
        var go = new GameObject(spriteName);
        go.transform.SetParent(bar, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MapSprites.Square();
        sr.color = color;
        sr.sortingOrder = order;
        return sr;
    }

    private void SetVisible(bool visible) {
        if (background.enabled != visible) background.enabled = visible;
        if (fill.enabled != visible) fill.enabled = visible;
    }

    private void HandleHealthChanged(float current, float max) {
        fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        if (current <= 0f) {
            visibleUntil = -1f;
        } else if (current < max) {
            visibleUntil = Time.time + showTime;
        }
    }
}
