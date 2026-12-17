using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

// The game's own deep sea behind the main menu and the join screen: real water (JuiceAbyss), real cave rocks and the real ship.
// Two prefabs (Prefabs/Juice/MenuStage and LobbyStage: rocks, lights, ship position), spawned by JuiceCoordinator when those scenes
// load, so the scenes themselves stay as they are. Switch: JuiceRoot > JuiceCoordinator > Enable Menu Stage.
// In the lobby the crew drops into the ship and can run around while the others join (PlayerAndSpaceshipSync, as in a level), and
// LobbyCards draws the join cards. Joining and starting stay in PlayerJoinManager and JoinScreenController.
public class MenuStage : MonoBehaviour {
    [SerializeField] GameObject shipPrefab;
    [SerializeField] Transform shipAnchor;
    [SerializeField] float cameraSize = 18f;
    [Tooltip("Height in the water: 0 = the dark bottom of a level, 1 = the light top")]
    [SerializeField, Range(0f, 1f)] float waterHeight = 0.5f;
    [SerializeField] Vector2 cameraSway = new(1.1f, 0.6f);
    [SerializeField] Vector2 shipBob = new(0.35f, 0.55f);
    [Tooltip("Soft light in the water behind the title: centre and size, world units from the camera. Size 0 = none")]
    [SerializeField] Vector2 titleGlowAt = new(-13f, 5f), titleGlowSize = new(52f, 20f);
    [Tooltip("Join screen only: the card layout")]
    [SerializeField] VisualTreeAsset lobbyLayout;

    static MenuStage current;
    public static bool Active => current != null;
    public static Transform Ship => current != null && current.body != null ? current.body.transform : null;

    Camera cam;
    Rigidbody2D body;
    MovementModule engine;
    readonly List<WeaponFire> turrets = new();
    VolumeProfile profile;
    SpriteRenderer glow;
    Vector3 cameraHome;
    Vector2 shipHome;
    float nextPuff = 3f, puff, time;
    Vector2 puffDir;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => current = null;

    // Called before JuiceCoordinator adds the camera effects, which remember the camera's size
    public static MenuStage Spawn(GameObject prefab, Camera camera, PanelSettings panel) {
        if (current != null || prefab == null || camera == null) return current;
        var stage = Instantiate(prefab).GetComponent<MenuStage>();
        stage.Build(camera, panel);
        return stage;
    }

    void Build(Camera camera, PanelSettings panel) {
        current = this;
        cam = camera;
        cam.tag = "MainCamera"; // the join screen's camera has no tag, and the juice looks for Camera.main
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.012f, 0.05f, 0.075f);
        cam.orthographicSize = cameraSize;
        // JuiceAbyss takes a scene without a goal as 150 units high
        cameraHome = new Vector3(0f, waterHeight * 150f, -10f);
        cam.transform.SetPositionAndRotation(cameraHome, Quaternion.identity);
        transform.position = new Vector3(0f, cameraHome.y, 0f);
        profile = AddBloom(cam, gameObject);
        AddShip();
        AddTitleGlow();
        if (lobbyLayout != null) gameObject.AddComponent<LobbyCards>().Build(panel, lobbyLayout);
    }

    void OnDestroy() {
        if (current == this) current = null;
        if (profile != null) Destroy(profile);
    }

    // For scenes without a Volume. Same Bloom as SampleScene. The caller destroys the profile
    public static VolumeProfile AddBloom(Camera camera, GameObject owner) {
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "MenuStageProfile (runtime)";
        profile.hideFlags = HideFlags.DontSave;
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.value = 1.24f;
        bloom.intensity.value = 0.5f;
        bloom.scatter.value = 0.7f;
        var volume = owner.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
        return profile;
    }

    void AddTitleGlow() {
        if (titleGlowSize.x <= 0f || JuiceVfx.HaloSprite == null) return;
        glow = new GameObject("TitleGlow").AddComponent<SpriteRenderer>();
        glow.transform.SetParent(transform, false);
        glow.transform.localPosition = titleGlowAt;
        glow.transform.localScale = new Vector3(titleGlowSize.x, titleGlowSize.y, 1f);
        glow.sprite = JuiceVfx.HaloSprite;
        glow.sharedMaterial = JuiceVfx.SpriteMaterial;
        glow.sortingOrder = -80; // in front of the water, behind the rocks
    }

    // The ship of the levels, minus what needs a level. Parts are removed before anything wakes up
    void AddShip() {
        if (shipPrefab == null || shipAnchor == null) return;
        var holder = new GameObject("ShipHolder");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);
        var ship = Instantiate(shipPrefab, shipAnchor.position, Quaternion.identity, holder.transform);
        DestroyImmediate(ship.GetComponent<ShipCrashDetector>());
        DestroyImmediate(ship.GetComponent<FailLevelOnDeath>());
        foreach (var eye in ship.GetComponentsInChildren<VisionConeSource>(true)) DestroyImmediate(eye.gameObject); // no darkness here

        body = ship.GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic; // hovers, nothing can push it
        engine = ship.GetComponentInChildren<MovementModule>(true);
        turrets.AddRange(ship.GetComponentsInChildren<WeaponFire>(true));
        shipHome = shipAnchor.position;
        ship.transform.SetParent(transform, true);
        Destroy(holder);
    }

    // Idle life: the ship hovers and corrects with short puffs, and the turrets look around
    void FixedUpdate() {
        if (body == null) return;
        time += Time.fixedDeltaTime;
        Vector2 bob = new(Mathf.Sin(time * 0.43f) * shipBob.x, Mathf.Sin(time * 0.8f) * shipBob.y);
        body.MovePosition(shipHome + bob);
        body.linearVelocity = Vector2.zero;
    }

    void Update() {
        float t = Time.time, dt = Time.deltaTime;
        if (glow != null) glow.color = new Color(0.1f, 0.75f, 0.68f, 0.16f + 0.05f * Mathf.Sin(t * 0.9f));
        if (body == null) return;
        nextPuff -= dt;
        if (nextPuff <= 0f) {
            nextPuff = Random.Range(2.5f, 5f);
            puff = Random.Range(0.5f, 0.9f);
            puffDir = new Vector2(Random.value < 0.5f ? -1f : 1f, Random.Range(-0.2f, 0.9f)).normalized;
        }
        puff -= dt;
        if (engine != null) engine.SetMoveInput(puff > 0f ? puffDir * 0.55f : Vector2.zero);
        for (int i = 0; i < turrets.Count; i++) {
            // Outward, swinging: the turret clamps the angle itself
            Vector2 outward = ((Vector2)turrets[i].transform.position - body.position).normalized;
            turrets[i].SetMoveInput(Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.5f + i * 1.9f) * 38f) * outward * (Mathf.PerlinNoise(t * 0.4f, i * 5f) > 0.45f ? 1f : 0f));
        }
    }

    // Before JuiceCamera and the parallax layers
    void LateUpdate() {
        if (cam == null) return;
        float t = Time.unscaledTime;
        cam.transform.position = cameraHome + new Vector3(Mathf.Sin(t * 0.13f) * cameraSway.x, Mathf.Sin(t * 0.19f + 1f) * cameraSway.y, 0f);
    }
}
