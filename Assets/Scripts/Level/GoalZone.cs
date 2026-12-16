using UnityEngine;

// The exit opens when all required objectives are complete.
[RequireComponent(typeof(Collider2D))]
public class GoalZone : MonoBehaviour {
    [SerializeField] private bool requiresObjectives = true;
    [SerializeField] private Color lockedColor = new Color(0.5f, 0.5f, 0.5f, 0.35f);
    [SerializeField] private float lockedHintTime = 0.25f; // Seconds the hint remains after contact.

    public bool IsOpen {
        get {
            var level = LevelManager.Instance;
            return level != null && (!requiresObjectives || level.ObjectivesComplete);
        }
    }

    private Collider2D zone;
    private SpriteRenderer spriteRenderer;
    private Color openColor = Color.white;
    private float lastLockedTouch = float.NegativeInfinity;
    private LevelManager subscribedLevel;

    void Awake() {
        zone = GetComponent<Collider2D>();
        zone.isTrigger = true;

        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null) openColor = spriteRenderer.color;
    }

    void Start() {
        // The layout exists before LevelManager.Awake, so subscribe here.
        subscribedLevel = LevelManager.Instance;
        if (subscribedLevel != null) subscribedLevel.OnObjectivesChanged += Refresh;
        Refresh();
    }

    void OnDestroy() {
        if (subscribedLevel != null) subscribedLevel.OnObjectivesChanged -= Refresh;
    }

    private void Refresh() {
        bool open = IsOpen;
        if (spriteRenderer != null) spriteRenderer.color = open ? openColor : lockedColor;

        // Complete the level if the ship is already inside when the exit opens.
        var ship = LevelGate.Ship;
        if (open && ship != null && ship.IsTouching(zone)) LevelManager.Instance.Complete();
    }

    void OnTriggerEnter2D(Collider2D other) {
        TryEnter(other);
    }

    void OnTriggerStay2D(Collider2D other) {
        TryEnter(other);
    }

    private void TryEnter(Collider2D other) {
        var ship = LevelGate.Ship;
        if (ship == null || other.attachedRigidbody != ship) return;

        if (IsOpen) LevelManager.Instance.Complete();
        else lastLockedTouch = Time.time;
    }

    void OnGUI() {
        if (Time.time > lastLockedTouch + lockedHintTime || !LevelGate.IsPlaying) return;

        DebugText.Draw("Complete the objective first", 28, new Color(1f, 0.8f, 0.3f), TextAnchor.LowerCenter);
    }
}
