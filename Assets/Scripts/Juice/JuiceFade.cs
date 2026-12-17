using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Deep-abyss screen fade, a child of JuiceRoot (created by JuiceCoordinator). Fades IN after every scene load, and
// Out() fades to the abyss before running an action (the sandbox reload). Its own UIDocument on a runtime copy of the
// juice PanelSettings, drawn above every other panel. Never takes input, and its panel is off whenever nothing is fading.
// Unscaled time, so slow-mo and hitstop don't stretch it.
public class JuiceFade : MonoBehaviour {
    const float InTime = 0.35f, OutTime = 0.3f;
    static readonly Color Abyss = new(0.004f, 0.012f, 0.03f);

    static JuiceFade instance;

    UIDocument document;
    PanelSettings panel;
    VisualElement overlay;
    float alpha, target, speed;
    int holdFrames; // the frames right after a load are slow: stay dark until it's running
    Action whenDark;

    public static float Alpha => instance != null ? instance.alpha : 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static void Create(Transform root, PanelSettings source) {
        if (instance != null || source == null) return;
        var go = new GameObject("JuiceFade");
        go.transform.SetParent(root, false);
        instance = go.AddComponent<JuiceFade>();
        instance.Build(source);
    }

    // Fade to the abyss, then run `then` (right away if fades are off). Ignored while already fading out.
    public static void Out(Action then) {
        if (instance == null || !JuiceCoordinator.SceneFadeOn) { then?.Invoke(); return; }
        if (instance.whenDark != null) return;
        instance.whenDark = then ?? (() => { });
        instance.holdFrames = 0;
        instance.Show(instance.alpha, 1f, OutTime);
    }

    void Build(PanelSettings source) {
        panel = Instantiate(source);
        panel.name = "JuiceFadePanel (runtime)";
        panel.sortingOrder = 1000f;
        var go = new GameObject("Overlay");
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        document = go.AddComponent<UIDocument>();
        document.panelSettings = panel;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
        if (panel != null) Destroy(panel);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
        if (mode == LoadSceneMode.Additive) return;
        whenDark = null;
        if (!JuiceCoordinator.SceneFadeOn) { Hide(); return; }
        Show(1f, 0f, InTime);
        holdFrames = 2;
    }

    void Show(float from, float to, float duration) {
        alpha = from;
        target = to;
        speed = 1f / Mathf.Max(0.01f, duration);
        if (!document.gameObject.activeSelf) document.gameObject.SetActive(true);
        Apply();
    }

    void Hide() {
        alpha = target = 0f;
        overlay = null;
        document.gameObject.SetActive(false);
    }

    void Update() {
        if (document == null || !document.gameObject.activeSelf) return;
        if (holdFrames > 0) { holdFrames--; Apply(); return; }
        alpha = Mathf.MoveTowards(alpha, target, Mathf.Min(Time.unscaledDeltaTime, 0.05f) * speed);
        Apply();
        if (!Mathf.Approximately(alpha, target)) return;

        if (target > 0f) {
            var then = whenDark;
            whenDark = null;
            target = 0f; // if the action doesn't load a scene after all, never leave the screen dark
            speed = 1f / InTime;
            holdFrames = 2;
            then?.Invoke();
        } else {
            Hide();
        }
    }

    void Apply() {
        var root = document.rootVisualElement;
        if (root == null) return;
        if (overlay == null || overlay.parent != root) { // the document rebuilds its root each time it turns on
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
            overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            overlay.style.position = Position.Absolute;
            overlay.style.left = overlay.style.top = overlay.style.right = overlay.style.bottom = 0f;
            overlay.style.backgroundColor = Abyss;
            root.Add(overlay);
        }
        overlay.style.opacity = alpha * alpha * (3f - 2f * alpha);
    }
}
