using System;
using UnityEngine;

// Plays looping sprite frames on one or more SpriteRenderers in lockstep (e.g. body + glow mask + hit-flash silhouette).
// Every instance starts at a random point in the loop, so a group doesn't pulse in unison. Freezes during hitstop.
public class SpriteFrameCycler : MonoBehaviour {
    [Serializable]
    public class Layer {
        public SpriteRenderer renderer;
        public Sprite[] frames;
    }

    [SerializeField] private Layer[] layers = new Layer[0];
    [SerializeField] private float fps = 10f;
    [SerializeField] private bool randomStart = true;

    private float time;
    private int shown = -1;

    void OnEnable() {
        time = randomStart ? UnityEngine.Random.value * 100f : 0f;
        shown = -1;
        Show();
    }

    void OnValidate() {
        fps = Mathf.Max(0f, fps);
    }

    void Update() {
        time += Time.deltaTime * fps;
        Show();
    }

    private void Show() {
        int frame = (int)time;
        if (frame == shown) return;
        shown = frame;
        foreach (var layer in layers) {
            if (layer.renderer == null || layer.frames == null || layer.frames.Length == 0) continue;
            layer.renderer.sprite = layer.frames[frame % layer.frames.Length];
        }
    }
}
