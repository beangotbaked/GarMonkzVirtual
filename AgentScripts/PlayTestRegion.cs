using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using GarMonkz.Cosmetics;
using GarMonkz.Networking;
using Photon.Voice.Fusion;
using UnityEngine;

/// Play Mode: region lock (game + voice), scene adopted (no reload) on start + every room switch, public / private
/// session settings, avatar visibility rules, and the live status readouts.
public static class PlayTestRegion
{
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static async Task<bool> Until(System.Func<bool> cond, float timeout) { float end = Time.realtimeSinceStartup + timeout; while (Time.realtimeSinceStartup < end) { if (cond()) return true; await Task.Yield(); } return cond(); }
    static bool Ready() { var f = FusionConnectionManager.Instance; var v = f != null ? f.GetComponent<FusionVoiceClient>() : null; return f != null && !f.Switching && f.IsConnected && v != null && v.Client != null && v.Client.InRoom && Mine() != null; }
    static NetworkPlayerRigSync Mine() => Object.FindObjectsByType<NetworkPlayerRigSync>(FindObjectsSortMode.None).FirstOrDefault(r => r.Object != null && r.HasStateAuthority);

    static void Session(string label, GameObject marker, Vector3 headBefore)
    {
        var fcm = FusionConnectionManager.Instance; var r = fcm.GetComponent<NetworkRunner>(); var si = r.SessionInfo;
        var voice = fcm.GetComponent<FusionVoiceClient>();
        Check(si.Region == "us" && voice.Client.CloudRegion != null && voice.Client.CloudRegion.StartsWith("us"),
            $"[{label}] game region '{si.Region}', voice region '{voice.Client.CloudRegion}' - both locked to US");
        Check(voice.Client.CurrentRoom.Name == si.Name + "_voice", $"[{label}] voice room '{voice.Client.CurrentRoom.Name}' matches session '{si.Name}'");
        Check(marker != null && Vector3.Distance(GorillaLocomotion.Player.Instance.headCollider.transform.position, headBefore) < 1f,
            $"[{label}] Fusion adopted the loaded scene (no reload: runtime marker kept, player didn't move)");
        Check(r.SimulationUnityScene.IsValid() && r.SimulationUnityScene.name == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, $"[{label}] runner's scene = '{r.SimulationUnityScene.name}'");
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var marker = new GameObject("Runtime Marker (must survive)");
        var head = GorillaLocomotion.Player.Instance.headCollider.transform;
        Check(await Until(Ready, 45f), "connected (game + voice) at startup");
        var fcm = FusionConnectionManager.Instance; var si = fcm.GetComponent<NetworkRunner>().SessionInfo;
        Check(fcm.IsPublic && si.IsVisible && si.IsOpen && si.MaxPlayers == 20, $"public lobby: open, visible, 20 players (session '{si.Name}')");
        Session("public", marker, head.position);

        // avatar visibility rules: my own body hidden from me; nothing on the prefab disabled for others
        var mine = Mine();
        Check(mine.transform.position == Vector3.zero && mine.GetComponentsInChildren<Renderer>(true).All(x => !x.enabled), "my avatar: root at the world origin (children sync world poses), its meshes hidden only from me");
        Check(mine.GetComponentsInChildren<NetworkTransform>(true).Length == 3 && (mine.transform.Find("Head").position - head.position).magnitude < 0.01f, "my networked Head sits exactly on my real head (what others see)");

        // live readouts
        var panel = RoomSettingsPanel.Instance; panel.Open(); await Until(() => panel.NetworkReadout.Contains("Connected"), 3f);
        var readout = panel.NetworkReadout;
        Check(readout.Contains("Region <b>US</b>") && readout.Contains("Public #") && readout.Contains("Connected") && readout.Contains("1 player connected") && readout.Contains("voice on"),
            "Trigger+Y panel readout: " + readout.Replace("\n", " | "));
        var lb = Object.FindFirstObjectByType<GarMonkz.Mining.HubLeaderboard>();
        lb.Refresh();
        var title = (TMPro.TMP_Text)typeof(GarMonkz.Mining.HubLeaderboard).GetField("titleText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(lb);
        Check(title.text.Contains("Region <b>US</b>") && title.text.Contains("Connected"), "Hub Leaderboard header shows the same readout");
        panel.Close();

        // private code
        var before = head.position;
        Check(await FusionConnectionManager.JoinPrivate("  abcd ") && await Until(Ready, 45f), "JoinPrivate('  abcd ') connected");
        fcm = FusionConnectionManager.Instance; si = fcm.GetComponent<NetworkRunner>().SessionInfo;
        Check(si.Name == "ABCD" && !si.IsVisible && si.IsOpen && si.MaxPlayers == 20 && fcm.RoomCode == "ABCD", $"private session named exactly 'ABCD', hidden, open, 20 players");
        Check(Object.FindObjectsByType<NetworkRunner>(FindObjectsSortMode.None).Length == 1 && Object.FindObjectsByType<FusionVoiceClient>(FindObjectsSortMode.None).Length == 1, "old runner + voice client fully shut down: exactly one of each");
        Session("private ABCD", marker, before);
        panel.Open(); await Until(() => panel.NetworkReadout.Contains("ABCD"), 3f);
        Check(panel.NetworkReadout.Contains("ABCD (private)"), "panel readout: " + panel.NetworkReadout.Replace("\n", " | "));
        panel.Close();

        // back to public
        before = head.position;
        Check(await FusionConnectionManager.JoinPublic() && await Until(Ready, 45f), "JoinPublic() connected");
        Session("public again", marker, before);
        Object.Destroy(marker);
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
