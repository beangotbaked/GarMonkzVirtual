using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using UnityEngine;

/// Play Mode: Gorilla locomotion on the bumpy cave rock (Zone 1) - standing, push-off, landing, knuckle-running,
/// wall climbing, hand release - plus the lift carriage staying upright (no sideways roll).
public static class PlayTestCaveLoco
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = GarMonkz.Survival.PlayerHealth.Local; var rb = pl.GetComponent<Rigidbody>();
        var head = pl.headCollider.transform; var L = pl.leftHandTransform; var R = pl.rightHandTransform;
        int mask = pl.locomotionEnabledLayers.value;

        // ---- Zone 1 floor (bumpy rock skin)
        var zone = GameObject.Find("Cave Map").transform.Cast<Transform>().First(t => t.name.StartsWith("Zone 1"));
        var floorR = zone.GetComponentsInChildren<Renderer>(true).First(r => r.name.Contains("Floor"));
        var spot = floorR.bounds.center + Vector3.up * 3f;
        Physics.Raycast(spot, Vector3.down, out var fh, 10f, mask, QueryTriggerInteraction.Ignore);
        hp.TeleportTo(fh.point + Vector3.up * 1.2f); await Secs(1.5f);
        void HandsUp() { L.position = head.position + head.right * -0.25f + Vector3.up * 0.1f; R.position = head.position + head.right * 0.25f + Vector3.up * 0.1f; }
        HandsUp(); await Secs(1f);
        float floorY = Physics.Raycast(head.position, Vector3.down, out var fl, 4f, mask, QueryTriggerInteraction.Ignore) ? fl.point.y : fh.point.y;
        sb.AppendLine($"INFO Zone 1 floor y {floorY:0.00}, collider '{fl.collider?.name}' ({fl.collider?.GetType().Name})");

        // standing still: settled, no jitter
        float y0 = pl.transform.position.y, jitter = 0f;
        for (int i = 0; i < 60; i++) { HandsUp(); await Frames(1); jitter = Mathf.Max(jitter, Mathf.Abs(pl.transform.position.y - y0)); }
        Check(jitter < 0.05f, $"standing on cave rock: settled (max drift {jitter * 1000f:0} mm over 60 frames)");

        // push-off from the bumpy floor
        var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
        Vector3 Floor(Vector3 xz) { Physics.Raycast(new Vector3(xz.x, head.position.y, xz.z), Vector3.down, out var h, 4f, mask, QueryTriggerInteraction.Ignore); return h.point; }
        var lp = Floor(head.position - right * 0.25f + fwd * 0.2f) + Vector3.up * 0.03f; var rp = Floor(head.position + right * 0.25f + fwd * 0.2f) + Vector3.up * 0.03f;
        for (int i = 0; i < 6; i++) { L.position = lp; R.position = rp; await Frames(1); }
        bool planted = pl.wasLeftHandTouching && pl.wasRightHandTouching;
        float ys = pl.transform.position.y;
        for (int i = 0; i < 8; i++) { lp.y -= 0.035f; rp.y -= 0.035f; L.position = lp; R.position = rp; await Frames(1); }
        float vUp = rb.linearVelocity.y, rise = pl.transform.position.y - ys;
        HandsUp(); await Frames(2);
        Check(planted && rise > 0.15f && vUp > 1f, $"push-off from bumpy rock launches you (rose {rise:0.00} m, launch {vUp:0.0} m/s)");
        await Secs(1.5f);

        // landing: no downward shove into the rock
        hp.TeleportTo(fh.point + Vector3.up * 2.4f); await Frames(2);
        float minVy = 0f; int touch = 0;
        for (int i = 0; i < 120; i++) { L.position = head.position + new Vector3(-0.25f, -0.75f, 0.1f); R.position = head.position + new Vector3(0.25f, -0.75f, 0.1f); await Frames(1); if (pl.wasLeftHandTouching || pl.wasRightHandTouching) { touch++; if (touch > 1) minVy = Mathf.Min(minVy, rb.linearVelocity.y); } }
        Check(touch > 0 && minVy > -0.3f, $"landing on bumpy rock: no downward pin (min vy {minVy:0.00} m/s)");
        HandsUp(); await Secs(1.2f);

        // knuckle-running: 6 alternating strokes along the floor should carry you forward, not glue you
        var start = pl.transform.position; int strokes = 0;
        for (int s = 0; s < 6; s++)
        {
            var hand = s % 2 == 0 ? L : R; var other = s % 2 == 0 ? R : L; var side = s % 2 == 0 ? -0.2f : 0.2f;
            var plant = Floor(head.position + right * side + fwd * 0.45f) + Vector3.up * 0.03f;
            for (int i = 0; i < 4; i++) { hand.position = plant + Vector3.up * 0.12f * (1f - i / 3f); other.position = head.position + right * -side + Vector3.up * 0.05f; await Frames(1); }
            for (int i = 0; i < 10; i++) { hand.position = plant - fwd * 0.06f * i; other.position = head.position + right * -side + Vector3.up * 0.05f; await Frames(1); }
            hand.position = head.position + right * side + Vector3.up * 0.1f; await Frames(3);
            strokes++;
        }
        await Secs(0.4f);
        var moved = Vector3.ProjectOnPlane(pl.transform.position - start, Vector3.up);
        Check(Vector3.Dot(moved, fwd) > 1.5f, $"knuckle-running on cave rock: {strokes} strokes carried you {Vector3.Dot(moved, fwd):0.00} m forward (no gluing)");
        // hands come free when lifted
        await Frames(4);
        Check(!pl.wasLeftHandTouching && !pl.wasRightHandTouching, "hands release cleanly when lifted off the rock");

        // wall climb: find the nearest wall, put both hands on it and pull down
        hp.TeleportTo(fh.point + Vector3.up * 1.2f); HandsUp(); await Secs(1.2f);
        Vector3 wallN = Vector3.zero, wallP = Vector3.zero; float best = 99f;
        for (int a = 0; a < 16; a++) { var d = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward; if (Physics.Raycast(head.position, d, out var w, 15f, mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(w.normal.y) < 0.5f && w.distance < best) { best = w.distance; wallN = w.normal; wallP = w.point; } }
        if (best < 99f)
        {
            hp.TeleportTo(wallP + wallN * 0.55f + Vector3.up * 0.1f); HandsUp(); await Secs(1f);
            var wr = Vector3.Cross(Vector3.up, wallN).normalized;
            Vector3 OnWall(Vector3 p) { Physics.Raycast(p + wallN * 0.6f, -wallN, out var h, 1.5f, mask, QueryTriggerInteraction.Ignore); return h.collider != null ? h.point + wallN * 0.03f : p; }
            var l2 = OnWall(head.position + wr * 0.25f + Vector3.up * 0.2f - wallN * 0.4f); var r2 = OnWall(head.position - wr * 0.25f + Vector3.up * 0.2f - wallN * 0.4f);
            for (int i = 0; i < 6; i++) { L.position = l2; R.position = r2; await Frames(1); }
            bool grip = pl.wasLeftHandTouching || pl.wasRightHandTouching;
            float yc = pl.transform.position.y;
            for (int i = 0; i < 12; i++) { l2.y -= 0.04f; r2.y -= 0.04f; L.position = l2; R.position = r2; await Frames(1); }
            float climbed = pl.transform.position.y - yc;
            Check(grip && climbed > 0.3f, $"wall climbing on cave rock ({best:0.0} m wall): hands grip and pulling down lifts you {climbed:0.00} m");
            HandsUp(); await Secs(1f);
        }
        else sb.AppendLine("INFO no wall within 15 m of the Zone 1 floor spot");

        // ---- lift carriage: upright, no sideways roll
        var el = Object.FindFirstObjectByType<ShaftElevator>(); var lc = Object.FindFirstObjectByType<LiftCable>();
        var car = (Transform)typeof(LiftCable).GetField("carriage", NP).GetValue(lc);
        var floors = (System.Array)typeof(ShaftElevator).GetField("floors", NP).GetValue(el);
        ((PhysicalButton)floors.GetValue(5).GetType().GetField("callButton").GetValue(floors.GetValue(5))).Press();
        float rollLevel = 0f, rollRamp = 0f, maxTurn = 0f; int flips = 0, frames = 0; var last = car.rotation; var lastFwd = car.forward; float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 60f && (el.Moving || frames < 30))
        {
            await Frames(1); frames++;
            lc.CableAt(el.CarDistance, out _, out var d);
            var noRoll = Vector3.ProjectOnPlane(Vector3.up, car.forward);
            bool settled = Vector3.Angle(car.forward, d) < 0.5f || Vector3.Angle(car.forward, -d) < 0.5f; // finished turning at the last bend
            if (Mathf.Abs(d.y) < 0.95f && settled)
            {
                float roll = noRoll.sqrMagnitude > 0.01f ? Vector3.Angle(car.up, noRoll.normalized) : 0f;
                if (Mathf.Abs(d.y) > 0.05f) rollRamp = Mathf.Max(rollRamp, roll); else rollLevel = Mathf.Max(rollLevel, roll);
            }
            maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(last, car.rotation)); last = car.rotation;
            if (Vector3.Dot(lastFwd, car.forward) < -0.5f) flips++; lastFwd = car.forward;
        }
        Check(frames > 60 && rollLevel < 1f && rollRamp < 1f && flips == 0,
            $"lift carriage stays upright the whole ride: sideways roll level {rollLevel:0.0}deg / ramps {rollRamp:0.0}deg, never flips (turns at bends max {maxTurn:0.0}deg per frame)");
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
