using UnityEngine;

// Counts lit beacons under this object.
public class BeaconObjective : LevelObjective {
    [SerializeField] private int required = 1;

    private Beacon[] beacons = new Beacon[0];
    private int litCount;

    public override string Description => $"Relight the beacons {litCount}/{required}";
    public override bool IsComplete => litCount >= required;
    public override float Progress01 => required > 0 ? Mathf.Clamp01((float)litCount / required) : 1f;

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
