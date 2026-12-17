using System;
using UnityEngine;

// Something the crew has to do before the exit opens. New kinds only need a subclass: the lock, the HUD and the arrow follow.
// Registers with LevelManager in Start, because the layout exists before LevelManager.Awake
public abstract class LevelObjective : MonoBehaviour {
    public abstract string Title { get; }       // short HUD name, e.g. "BEACONS"
    public abstract bool IsComplete { get; }
    public virtual int Required => 1;
    public virtual int Done => IsComplete ? Required : 0;
    public virtual float NextProgress01 => 0f;  // how far the step in progress is
    public virtual string LockedHint => "COMPLETE OBJECTIVES FIRST"; // shown when the ship touches the locked exit

    public event Action Changed;

    protected void NotifyChanged() {
        Changed?.Invoke();
    }

    // Where the HUD arrow should point from here. Null = nowhere in particular
    public virtual Transform NextTarget(Vector2 from) => null;

    protected virtual void Start() {
        var level = LevelManager.Instance;
        if (level != null) level.Register(this);
    }

    protected virtual void OnDestroy() {
        // Not while the whole scene unloads: an empty list would open the exit
        var level = LevelManager.Instance;
        if (level != null && gameObject.scene.isLoaded) level.Unregister(this);
    }
}
