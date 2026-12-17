using System;
using System.Collections.Generic;
using UnityEngine;

// Remembers which shots the shield has thrown back, so anything can reward that. Nothing in DamageInfo says it, and the impact event
// (raised right after the damage) is the only moment that knows both the shot and what it hit.
public static class ReflectedShots {
    static readonly HashSet<Projectile> shots = new();
    static event Action<Projectile, Collider2D> Hit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        shots.Clear();
        Hit = null;
    }

    // hit = a reflected shot struck something (shot, collider). Pair with Ignore in OnDisable
    public static void Listen(Action<Projectile, Collider2D> hit) {
        if (Hit == null) {
            ShieldModule.AnyReflected += Remember;
            Projectile.AnyImpact += HandleImpact;
        }
        Hit += hit;
    }

    public static void Ignore(Action<Projectile, Collider2D> hit) {
        if (Hit == null) return;
        Hit -= hit;
        if (Hit != null) return;
        ShieldModule.AnyReflected -= Remember;
        Projectile.AnyImpact -= HandleImpact;
        shots.Clear();
    }

    static void Remember(ShieldModule shield, Projectile shot, Vector2 point) {
        shots.RemoveWhere(s => s == null);
        shots.Add(shot);
    }

    static void HandleImpact(Projectile shot, Collider2D other) {
        if (other != null && shots.Remove(shot)) Hit?.Invoke(shot, other);
    }
}
