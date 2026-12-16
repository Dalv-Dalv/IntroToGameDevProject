using System;
using UnityEngine;

// Registers with LevelManager in Start because the layout exists before LevelManager.Awake.
public abstract class LevelObjective : MonoBehaviour {
    public abstract string Description { get; }   // e.g. "Relight the beacons 1/2"
    public abstract bool IsComplete { get; }
    public virtual float Progress01 => IsComplete ? 1f : 0f;

    public event Action Changed;

    protected void NotifyChanged() {
        Changed?.Invoke();
    }

    protected virtual void Start() {
        var level = LevelManager.Instance;
        if (level != null) level.Register(this);
    }

    protected virtual void OnDestroy() {
        var level = LevelManager.Instance;
        if (level != null) level.Unregister(this);
    }
}
