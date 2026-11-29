using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using GarMonkz.Networking;
using UnityEngine;

/// Play Mode checks: public random matchmaking, private code normalization + hidden rooms, runner rebuild keeping the
/// runner object's other components (stand-in for FusionVoiceClient / Recorder), voice room name, owner avatar sync.
public static class PlayTestNetFix
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    static async Task<bool> WaitConnected(float timeout)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < end)
        {
            var f = FusionConnectionManager.Instance;
            if (f != null && !f.Switching && f.IsConnected && Mine() != null) return true;
            await Task.Yield();
        }
        return false;
    }
    static NetworkPlayerRigSync Mine() => Object.FindObjectsByType<NetworkPlayerRigSync>(FindObjectsSortMode.None).FirstOrDefault(r => r.Object != null && r.HasStateAuthority);
    static NetworkRunner Runner() => FusionConnectionManager.Instance.GetComponent<NetworkRunner>();

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        Check(await WaitConnected(40f), "connected at startup");
        var fcm = FusionConnectionManager.Instance; var r = Runner(); var si = r.SessionInfo;
        Check(fcm.IsPublic && si.Name != "GarMonkzPublic" && si.Name.Length > 8, $"startup = public matchmaking into session '{si.Name}' (no hardcoded name)");
        Check(si.IsOpen && si.IsVisible && si.MaxPlayers == FusionConnectionManager.MaxPlayers, $"public lobby open={si.IsOpen} visible={si.IsVisible} max={si.MaxPlayers}");
        Check(si.Properties != null && si.Properties.TryGetValue("gm", out var gm) && (string)gm == "pub", "public lobby tagged gm=pub (matchmaking only joins GarMonkz public lobbies)");
        Check(fcm.VoiceRoomName == si.Name + "_voice", $"voice room for this session: '{fcm.VoiceRoomName}'");
        sb.AppendLine($"INFO tick rate {r.TickRate} Hz, players {fcm.PlayerCount}");

        // stand-in for FusionVoiceClient / Recorder: a component on the runner object with a non-default value
        var surface = fcm.gameObject.AddComponent<GorillaLocomotion.Surface>(); surface.slipPercentage = 0.42f;
        var t = typeof(FusionConnectionManager);
        var tpl = t.GetMethod("CaptureComponents", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { fcm.gameObject });
        var savedField = t.GetField("savedComponents", BindingFlags.NonPublic | BindingFlags.Static); var prevTpl = savedField.GetValue(null);
        savedField.SetValue(null, tpl);

        // private room: sloppy code is normalized
        Check(FusionConnectionManager.NormalizeCode("  qzab ") == "QZAB" && FusionConnectionManager.NormalizeCode("QZ A") == "" && FusionConnectionManager.NormalizeCode("QZABC") == "", "codes normalized: '  qzab ' -> QZAB, invalid codes rejected");
        var oldGo = fcm.gameObject;
        bool joined = await FusionConnectionManager.JoinPrivate("  qzab ");
        Check(joined && await WaitConnected(40f), "JoinPrivate('  qzab ') connected");
        fcm = FusionConnectionManager.Instance; r = Runner(); si = r.SessionInfo;
        Check(oldGo == null && Object.FindObjectsByType<NetworkRunner>(FindObjectsSortMode.None).Length == 1, "old runner shut down + destroyed, exactly one fresh runner");
        Check(si.Name == "QZAB" && fcm.RoomCode == "QZAB" && !fcm.IsPublic, $"exact private session '{si.Name}'");
        Check(!si.IsVisible && si.IsOpen && si.MaxPlayers == FusionConnectionManager.MaxPlayers, $"private room hidden from matchmaking (visible={si.IsVisible}, open={si.IsOpen}, max={si.MaxPlayers})");
        var copy = fcm.GetComponent<GorillaLocomotion.Surface>();
        Check(copy != null && Mathf.Approximately(copy.slipPercentage, 0.42f), "runner object's other components rebuilt with their settings (FusionVoiceClient / Recorder ride along)");
        Check(fcm.VoiceRoomName == "QZAB_voice", $"voice room follows the private session: '{fcm.VoiceRoomName}'");
        Check(Mine() != null && Mine().Object.InputAuthority == r.LocalPlayer, "your avatar respawned in the private room");

        // owner avatar: the networked head must sit exactly on the rig head every frame (no interpolation overwrite)
        var mine = Mine(); var pl = GorillaLocomotion.Player.Instance;
        var head = mine.transform.Find("Head"); float maxErr = 0f; var basePos = pl.transform.position;
        for (int i = 0; i < 90; i++)
        {
            pl.transform.position = basePos + new Vector3(Mathf.Sin(i * 0.15f) * 0.3f, 0f, Mathf.Cos(i * 0.1f) * 0.3f);
            await Frames(1);
            maxErr = Mathf.Max(maxErr, Vector3.Distance(head.position, pl.headCollider.transform.position));
        }
        pl.transform.position = basePos;
        Check(maxErr < 0.005f, $"owner's networked Head tracks the moving rig exactly (max {maxErr * 1000f:0.0} mm over 90 frames)");
        var nts = mine.GetComponentsInChildren<NetworkTransform>(true);
        Check(nts.Length == 3 && nts.All(n => (n.ConfigFlags & NetworkTransform.NetworkTransformFlags.DisableSharedModeInterpolation) != 0) && mine.Object.GetComponent<NetworkObject>().EnableInterpolation,
            "Head / Left Hand / Right Hand NetworkTransforms: owner writes untouched, remote copies snapshot-interpolated");

        // back to a public lobby via matchmaking
        bool pub = await FusionConnectionManager.JoinPublic();
        Check(pub && await WaitConnected(40f), "JoinPublic() connected");
        fcm = FusionConnectionManager.Instance; si = Runner().SessionInfo;
        Check(fcm.IsPublic && si.IsVisible && si.Name != "GarMonkzPublic" && si.Name.Length > 8, $"back in public lobby '{si.Name}'");

        Object.Destroy(fcm.GetComponent<GorillaLocomotion.Surface>());
        savedField.SetValue(null, prevTpl);
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
