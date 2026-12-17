using UnityEngine;

// Keep the effect alive after the damaged object is destroyed.
[RequireComponent(typeof(Damageable))]
public class DeathPop : MonoBehaviour {
    [SerializeField] private Color color = new Color(1f, 0.85f, 0.4f, 0.9f);
    [SerializeField] private float duration = 0.35f;
    [SerializeField] private float startSize = 0.6f;
    [SerializeField] private float endSize = 2.2f;
    [SerializeField] private int sortingOrder = 40;

    private Damageable damageable;

    void Awake() {
        damageable = GetComponent<Damageable>();
    }

    void OnEnable() {
        damageable.OnDied += HandleDied;
    }

    void OnDisable() {
        damageable.OnDied -= HandleDied;
    }

    void OnValidate() {
        duration = Mathf.Max(0.01f, duration);
        startSize = Mathf.Max(0f, startSize);
        endSize = Mathf.Max(0f, endSize);
    }

    private void HandleDied() {
        var go = new GameObject("DeathPop");
        go.transform.position = transform.position;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MapSprites.Circle();
        sr.color = color;
        sr.sortingOrder = sortingOrder;

        var anim = go.AddComponent<DeathPopAnimation>();
        anim.Init(sr, color, duration, startSize, endSize);
    }
}
