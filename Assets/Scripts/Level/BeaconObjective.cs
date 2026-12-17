using System;
using UnityEngine;

// Light `required` of the beacons under this object
public class BeaconObjective : LevelObjective {
    [SerializeField] private int required = 1;
    [Tooltip("The arrow only moves on to another beacon when it is this much closer, so it doesn't flip between two")]
    [SerializeField] private float targetStickiness = 6f;

    private Beacon[] beacons = Array.Empty<Beacon>();
    private Beacon target;
    private int litCount;

    public override string Title => "BEACONS";
    public override string LockedHint => "LIGHT THE BEACONS FIRST";
    public override bool IsComplete => litCount >= required;
    public override int Required => required;
    public override int Done => Mathf.Min(litCount, required); // there can be spare beacons

    // The beacon that is closest to being lit
    public override float NextProgress01 {
        get {
            float best = 0f;
            foreach (var beacon in beacons) {
                if (beacon != null && !beacon.IsLit) best = Mathf.Max(best, beacon.Charge01);
            }
            return best;
        }
    }

    void Awake() {
        beacons = GetComponentsInChildren<Beacon>(true);

        if (required < 1 || required > beacons.Length) {
            Debug.LogError($"{name}: BeaconObjective needs between 1 and {beacons.Length} beacons, not {required}", this);
            required = Mathf.Clamp(required, Mathf.Min(1, beacons.Length), beacons.Length);
        }

        foreach (var beacon in beacons) beacon.OnLit += HandleLit;
        Recount();
    }

    protected override void OnDestroy() {
        foreach (var beacon in beacons) {
            if (beacon != null) beacon.OnLit -= HandleLit;
        }
        base.OnDestroy();
    }

    // The nearest unlit beacon
    public override Transform NextTarget(Vector2 from) {
        Beacon nearest = null;
        float best = float.PositiveInfinity;
        foreach (var beacon in beacons) {
            if (beacon == null || beacon.IsLit || !beacon.isActiveAndEnabled) continue;
            float distance = Vector2.Distance(from, beacon.transform.position);
            if (beacon == target) distance -= targetStickiness;
            if (distance < best) { best = distance; nearest = beacon; }
        }
        target = nearest;
        return nearest != null ? nearest.transform : null;
    }

    private void HandleLit(Beacon beacon) {
        Recount();
        NotifyChanged();
    }

    private void Recount() {
        litCount = 0;
        foreach (var beacon in beacons) {
            if (beacon != null && beacon.IsLit) litCount++;
        }
    }
}
