using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Cosmetics;
using GarMonkz.Mining;
using GarMonkz.Networking;
using UnityEngine;

public static class PlayTestQuickMenu
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    static void Snap(string file, Vector3 from, Vector3 at, float fov)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = main.cullingMask; cam.fieldOfView = fov; cam.nearClipPlane = 0.01f; cam.farClipPlane = 300f;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    /// Point the right controller at a world point and pull + release the trigger.
    static async Task LaserClick(Transform hand, Vector3 at)
    {
        hand.rotation = Quaternion.LookRotation(at - hand.position); await Frames(2);
        RoomSettingsPanel.SimRightTrigger = 1f; await Frames(2);
        RoomSettingsPanel.SimRightTrigger = 0f; await Frames(2);
    }

    static async Task<bool> WaitSwitch(float timeout)
    {
        float end = Time.realtimeSinceStartup + timeout;
        await Frames(3);
        while (Time.realtimeSinceStartup < end && (FusionConnectionManager.Instance == null || FusionConnectionManager.Instance.Switching)) await Task.Yield();
        await Secs(2f);
        return FusionConnectionManager.Instance != null && !FusionConnectionManager.Instance.Switching;
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var head = pl.headCollider.transform;
        var gesture = Object.FindFirstObjectByType<QuickMenuGesture>(); var panel = RoomSettingsPanel.Instance;
        int uiLayer = LayerMask.NameToLayer(RoomSettingsPanel.LayerName);
        QuickMenuGesture.SimTrigger = false; QuickMenuGesture.SimY = false; RoomSettingsPanel.SimRightTrigger = 0f;
        await Frames(3);

        // ---- gesture
        QuickMenuGesture.SimTrigger = true; await Secs(0.5f);
        Check(gesture.Charge == 0f && !gesture.RingVisible, "left trigger alone: nothing");
        QuickMenuGesture.SimY = true; await Secs(0.4f);
        var tip = Object.FindObjectsByType<GarMonkz.Shop.PokeTip>(FindObjectsSortMode.None).First(t => t.Hand != null && !t.Hand.IsRightHand);
        Check(gesture.Charge > 0.3f && gesture.Charge < 0.8f && gesture.RingVisible && (gesture.RingCenter - tip.Position).magnitude < 0.01f, $"trigger + Y held: ring charging around the left index fingertip ({gesture.Charge:0.00})");
        Snap("quickmenu_ring.png", head.position, gesture.RingCenter, 40f);
        QuickMenuGesture.SimY = false; await Frames(3);
        Check(gesture.Charge == 0f && !gesture.RingVisible && !panel.IsOpen, "released early: charge cancelled, ring hidden, no panel");
        QuickMenuGesture.SimY = true; await Secs(1.0f);
        QuickMenuGesture.SimTrigger = false; QuickMenuGesture.SimY = false; await Frames(3);
        var canvas = panel.transform.Find("Room & Settings Panel");
        float dist = Vector3.Distance(canvas.position, head.position);
        Check(panel.IsOpen && gesture.Opens == 1 && !gesture.RingVisible && dist > 0.5f && dist < 0.9f && Vector3.Dot(canvas.forward, (canvas.position - head.position).normalized) > 0.9f, $"held ~0.8 s: panel opened {dist:0.00} m in front of you, facing you");

        // ---- local only
        Check(panel.GetComponentInParent<Fusion.NetworkObject>() == null && panel.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == uiLayer || t == panel.transform), "panel is a local scene object on the LocalOnlyUI layer (not networked)");
        var mirror = Object.FindFirstObjectByType<MirrorSurface>();
        Check(mirror == null || (new UnityEditor.SerializedObject(mirror).FindProperty("cullingMask").intValue & (1 << uiLayer)) == 0, "mirrors don't show the panel");
        var netPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Network/NetworkPlayerPrefab.prefab");
        Check(netPrefab.GetComponentInChildren<RoomSettingsPanel>(true) == null && netPrefab.GetComponentInChildren<QuickMenuGesture>(true) == null, "nothing of it on NetworkPlayerPrefab");

        // ---- laser pointer typing
        var hand = pl.rightHandTransform;
        hand.rotation = Quaternion.LookRotation(panel.ButtonCenter("G") - hand.position); await Frames(3);
        Check(panel.LaserVisible && (panel.LaserEnd - panel.ButtonCenter("G")).magnitude < 0.01f, "laser beam + dot land on the aimed key");
        Snap("quickmenu_panel.png", head.position - head.forward * 0.15f + Vector3.up * 0.05f, canvas.position, 70f);
        foreach (var k in new[] { "G", "O", "R", "X" }) await LaserClick(hand, panel.ButtonCenter(k));
        Check(panel.Code == "GORX" && panel.Clicks >= 4, $"typed '{panel.Code}' by aiming + pulling the trigger");
        await LaserClick(hand, panel.ButtonCenter("DEL"));
        Check(panel.Code == "GOR", "DEL removes a letter");
        // slider drag
        var track = canvas.GetComponentsInChildren<RectTransform>(true).Where(r => r.name == "Slider Track").ElementAt(1);
        var at = track.TransformPoint(new Vector3(track.rect.xMin + track.rect.width * 0.3f, track.rect.center.y, 0));
        hand.rotation = Quaternion.LookRotation(at - hand.position); await Frames(2);
        RoomSettingsPanel.SimRightTrigger = 1f; await Frames(3);
        var at2 = track.TransformPoint(new Vector3(track.rect.xMin + track.rect.width * 0.45f, track.rect.center.y, 0));
        hand.rotation = Quaternion.LookRotation(at2 - hand.position); await Frames(3);
        RoomSettingsPanel.SimRightTrigger = 0f; await Frames(2);
        Check(Mathf.Abs(panel.SfxVolume - 0.45f) < 0.04f && Mathf.Abs(MiningFeedback.SfxVolume - 0.45f) < 0.04f, $"dragged the SFX slider to {panel.SfxVolume:P0} (sound effects follow)");
        panel.SetSliderValue(0, 0.5f);
        var amb = Object.FindFirstObjectByType<GarMonkz.Wildlife.ProceduralAmbienceManager>();
        Check(amb == null || Mathf.Abs(amb.MasterVolume - 0.5f) < 0.01f, "Music / Ambience slider drives the ambience volume");
        Check(panel.PlayerRowCount >= 1 && panel.StatusText.Contains("Public Lobby"), $"status: '{panel.StatusText}'");

        // ---- rooms
        var fcm = FusionConnectionManager.Instance;
        panel.ClickLabel("CREATE ROOM");
        bool done = await WaitSwitch(30f); fcm = FusionConnectionManager.Instance;
        string created = panel.Code;
        Check(done && fcm.IsConnected && !fcm.IsPublic && fcm.RoomCode == created && created.Length == 4, $"CREATE ROOM -> private room {fcm.RoomCode} ({fcm.SessionName}), connected");
        await Secs(1f);
        var mine = Object.FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None).FirstOrDefault(a => a.Object != null && a.HasStateAuthority);
        Check(mine != null, "your avatar respawned in the new room");
        foreach (var k in new[] { "Q", "Z", "Q", "Z" }) panel.TypeLetter(k[0]);
        while (panel.Code.Length > 4) panel.Backspace();
        // code now = created(4) -> clear first
        for (int i = 0; i < 4; i++) panel.Backspace(); foreach (var k in "QZQZ") panel.TypeLetter(k);
        panel.ClickLabel("JOIN ROOM");
        await WaitSwitch(30f); await Secs(1f); await WaitSwitch(30f); fcm = FusionConnectionManager.Instance;
        Check(fcm.IsConnected && !fcm.IsPublic && fcm.RoomCode == "QZQZ" && panel.StatusText.Contains("QZQZ"), $"JOIN 'QZQZ' (nobody there yet) -> room opened for friends to join ({fcm.SessionName}): '{panel.StatusText}'");
        panel.ClickLabel("CREATE ROOM"); await WaitSwitch(30f);
        panel.ClickLabel("PUBLIC LOBBY"); await WaitSwitch(30f); fcm = FusionConnectionManager.Instance;
        Check(fcm.IsConnected && fcm.IsPublic, "PUBLIC LOBBY quick-join works");

        // ---- close with the laser
        await LaserClick(hand, panel.ButtonCenter("CLOSE  X"));
        Check(!panel.IsOpen && !panel.LaserVisible, "CLOSE via laser: panel + laser gone");
        QuickMenuGesture.SimTrigger = null; QuickMenuGesture.SimY = null; RoomSettingsPanel.SimRightTrigger = null;
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
