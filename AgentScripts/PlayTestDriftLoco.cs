using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Cosmetics;
using GarMonkz.Shop;
using UnityEngine;

/// Play Mode checks for: (1) hand lasers never drifting from the raw controller, (2) Gorilla locomotion push-off /
/// landing / body friction. Run(): everything. Expects the Main scene in Play Mode.
public static class PlayTestDriftLoco
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    /// world end of a local-space beam vs. where the controller's exact ray meets the canvas plane
    static float BeamError(LineRenderer line, Transform controller, RectTransform canvas, out float startErr)
    {
        var start = line.transform.TransformPoint(line.GetPosition(0));
        var end = line.transform.TransformPoint(line.GetPosition(1));
        startErr = Vector3.Distance(start, controller.position);
        var ray = new Ray(controller.position, controller.forward);
        if (!new Plane(-canvas.forward, canvas.position).Raycast(ray, out float enter)) return 999f;
        return Vector3.Distance(end, ray.GetPoint(enter));
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = GarMonkz.Survival.PlayerHealth.Local;
        var rb = pl.GetComponent<Rigidbody>();
        var L = pl.leftHandTransform; var Rh = pl.rightHandTransform; var head = pl.headCollider.transform;

        // ------------------------------------------------ setup checks
        Check(rb.interpolation == RigidbodyInterpolation.Interpolate && rb.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic, $"rig Rigidbody: {rb.interpolation} / {rb.collisionDetectionMode}");
        Check(pl.headCollider.sharedMaterial != null && pl.headCollider.sharedMaterial.dynamicFriction == 0f && pl.bodyCollider.sharedMaterial == pl.headCollider.sharedMaterial, "head + body colliders frictionless");
        int mask = pl.locomotionEnabledLayers.value;
        var bad = pl.transform.root.GetComponentsInChildren<Collider>(true).Where(c => c != pl.headCollider && c != pl.bodyCollider && (mask & (1 << c.gameObject.layer)) != 0).Select(c => c.name).ToArray();
        Check(bad.Length == 0, "no rig / hand / tool collider on a climbable layer" + (bad.Length > 0 ? ": " + string.Join(",", bad) : ""));
        var pick = Object.FindObjectsByType<GarMonkz.Mining.PickaxeVisual>(FindObjectsSortMode.None).SelectMany(p => p.GetComponentsInChildren<Collider>(true)).Where(c => (mask & (1 << c.gameObject.layer)) != 0).ToArray();
        Check(pick.Length == 0, "pickaxe colliders not climbable");

        // ------------------------------------------------ laser drift (Tech Shop panel)
        var lasers = PanelHandLaser.Instance; var R = lasers.Right;
        Check(R.line.transform.parent == Rh && !R.line.useWorldSpace, "panel laser beam is parented to the RAW right controller in local space");
        var shop = Object.FindObjectsByType<TechShopPanel>(FindObjectsSortMode.None).First(s => s.transform.parent != null && s.transform.parent.name == "Upgrade Machine");
        var canvas = (RectTransform)shop.GetComponentInChildren<Canvas>().transform;
        var front = canvas.position - canvas.forward * 1.3f; front.y = (GameObject.Find("Mining Shop").transform.position.y + 0.02f) + 0.9f;
        hp.TeleportTo(front); await Secs(1.2f);
        float maxEnd = 0f, maxStart = 0f, maxDot = 0f; int hitFrames = 0;
        var basePos = pl.transform.position;
        for (int i = 0; i < 240; i++)
        {
            // sway the rig (as locomotion would) and wave the hand around the panel every frame
            pl.transform.position = basePos + new Vector3(Mathf.Sin(i * 0.11f) * 0.15f, Mathf.Sin(i * 0.07f) * 0.05f, Mathf.Cos(i * 0.13f) * 0.1f);
            var aim = canvas.position + canvas.right * Mathf.Sin(i * 0.05f) * 0.15f + canvas.up * Mathf.Cos(i * 0.04f) * 0.1f;
            Rh.rotation = Quaternion.LookRotation(aim - Rh.position);
            await Frames(1);
            if (!R.hitting) continue;
            hitFrames++;
            maxEnd = Mathf.Max(maxEnd, BeamError(R.line, Rh, canvas, out float se)); maxStart = Mathf.Max(maxStart, se);
            maxDot = Mathf.Max(maxDot, Vector3.Distance(R.dot.position + canvas.forward * 0.003f, R.line.transform.TransformPoint(R.line.GetPosition(1))));
        }
        Check(hitFrames > 200, $"laser on the panel for {hitFrames}/240 frames while rig + hand moved");
        Check(maxStart < 1e-4f, $"beam origin stays on the controller (max {maxStart * 1000f:0.000} mm)");
        Check(maxEnd < 0.003f, $"beam end stays on the controller's exact ray x panel (max {maxEnd * 1000f:0.00} mm, after 240 moving frames: no drift)");
        Check(maxDot < 0.003f, $"cursor dot stays at the beam end (max {maxDot * 1000f:0.00} mm)");
        pl.transform.position = basePos;
        // fade-out: beam keeps its length along the hand instead of sticking to a stale world point
        Rh.rotation = Quaternion.LookRotation(Vector3.up - canvas.forward); await Frames(1);
        var e0 = R.line.transform.TransformPoint(R.line.GetPosition(1));
        Check(!R.line.enabled || Vector3.Distance(e0, Rh.position + Rh.forward * R.length) < 1e-3f, "while fading out the beam follows the hand (no stale endpoint)");
        await Secs(0.5f);

        // ------------------------------------------------ Room & Settings panel laser
        var panel = RoomSettingsPanel.Instance;
        if (panel != null)
        {
            panel.Open(); await Frames(3);
            var pc = (RectTransform)panel.GetComponentsInChildren<Canvas>(true).First().transform;
            var line = Rh.GetComponentsInChildren<LineRenderer>(true).First(l => l.name == "Panel Laser");
            float mx = 0f, ms = 0f; int hf = 0; var bp = pl.transform.position;
            for (int i = 0; i < 180; i++)
            {
                pl.transform.position = bp + new Vector3(Mathf.Sin(i * 0.1f) * 0.1f, 0f, Mathf.Cos(i * 0.12f) * 0.08f);
                Rh.rotation = Quaternion.LookRotation(pc.position + pc.right * Mathf.Sin(i * 0.06f) * 0.2f - Rh.position);
                await Frames(1);
                if (!panel.LaserVisible || !line.enabled) continue; hf++;
                mx = Mathf.Max(mx, BeamError(line, Rh, pc, out float se)); ms = Mathf.Max(ms, se);
            }
            Check(line.transform.parent == Rh && !line.useWorldSpace, "Room & Settings beam parented to the raw right controller");
            Check(hf > 150 && ms < 1e-4f && mx < 0.003f, $"Room & Settings laser: {hf}/180 frames, origin err {ms * 1000f:0.000} mm, end err {mx * 1000f:0.00} mm");
            pl.transform.position = bp;
            panel.Close(); await Frames(2);
        }

        // ------------------------------------------------ locomotion
        // find the floor under the shop spot
        hp.TeleportTo(front); await Secs(1.5f);
        Physics.Raycast(head.position, Vector3.down, out var floorHit, 5f, mask, QueryTriggerInteraction.Ignore);
        float floorY = floorHit.point.y;
        Vector3 Side(float s) => head.position + Vector3.right * s * 0.25f;

        // push-off jump: plant both hands on the floor and shove them down
        Vector3 lp = Side(-1f), rp = Side(1f); lp.y = rp.y = floorY + 0.04f;
        for (int i = 0; i < 6; i++) { L.position = lp; Rh.position = rp; await Frames(1); }
        Check(pl.wasLeftHandTouching && pl.wasRightHandTouching, "both hands planted on the floor");
        float y0 = pl.transform.position.y;
        for (int i = 0; i < 8; i++) { lp.y -= 0.035f; rp.y -= 0.035f; L.position = lp; Rh.position = rp; await Frames(1); }
        float vUp = rb.linearVelocity.y; float rise = pl.transform.position.y - y0;
        // let go: hands up to the body
        L.position = head.position + Vector3.left * 0.2f; Rh.position = head.position + Vector3.right * 0.2f; await Frames(2);
        Check(rise > 0.15f && vUp > 1f, $"shoving down on the floor launches you up (rose {rise:0.00} m, launch vy {vUp:0.00} m/s)");
        await Secs(1.5f);

        // landing: fall from 1.2 m with hands reaching down; leftover falling speed must not pin you to the ground
        hp.TeleportTo(front + Vector3.up * 1.2f); await Frames(2);
        float minVy = 0f; bool touched = false; int touchFrames = 0;
        for (int i = 0; i < 120; i++)
        {
            L.position = head.position + new Vector3(-0.25f, -0.75f, 0.1f); Rh.position = head.position + new Vector3(0.25f, -0.75f, 0.1f);
            await Frames(1);
            if (pl.wasLeftHandTouching || pl.wasRightHandTouching) { touched = true; touchFrames++; if (touchFrames > 1) minVy = Mathf.Min(minVy, rb.linearVelocity.y); }
        }
        Check(touched, "hands reached the floor while falling");
        Check(minVy > -0.3f, $"after the hands land, no downward launch into the ground (min vy {minVy:0.00} m/s)");

        // body friction: slide the body along the floor - it should glide, not snag
        L.position = head.position + Vector3.left * 0.2f; Rh.position = head.position + Vector3.right * 0.2f;
        hp.TeleportTo(front); await Secs(1.0f);
        rb.linearVelocity = new Vector3(2f, -1.5f, 0f);
        for (int i = 0; i < 25; i++) { L.position = head.position + Vector3.left * 0.2f + Vector3.up * 0.3f; Rh.position = head.position + Vector3.right * 0.2f + Vector3.up * 0.3f; await Frames(1); }
        float vx1 = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        Check(vx1 > 1.6f, $"body slammed onto the floor at 2 m/s sideways glides along the floor without friction snag (2.0 -> {vx1:0.00} m/s, body {pl.transform.position.y - floorY:0.00} m above floor)");
        rb.linearVelocity = Vector3.zero; hp.TeleportTo(front);
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
