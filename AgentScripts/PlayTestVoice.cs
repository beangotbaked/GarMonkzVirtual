using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Networking;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;
using UnityEngine;

/// End-to-end voice check in Play Mode: the voice client joins "<session>_voice", the avatar's VoiceNetworkObject uses
/// the runner's Recorder, and (echo mode + a test tone instead of the mic) audio goes out through the Photon voice
/// cloud and plays back on the avatar's Head Speaker. Repeated after switching to a private code and back to public.
public static class PlayTestVoice
{
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static async Task<bool> Until(System.Func<bool> cond, float timeout)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < end) { if (cond()) return true; await Task.Yield(); }
        return cond();
    }
    static VoiceNetworkObject Mine() => Object.FindObjectsByType<VoiceNetworkObject>(FindObjectsSortMode.None).FirstOrDefault(v => v.Object != null && v.HasStateAuthority);

    static AudioClip tone;
    static AudioClip Tone()
    {
        if (tone != null) return tone;
        const int rate = 24000; var data = new float[rate];
        for (int i = 0; i < data.Length; i++) data[i] = 0.4f * Mathf.Sin(2f * Mathf.PI * 440f * i / rate);
        tone = AudioClip.Create("Voice Test Tone", rate, 1, rate, false); tone.SetData(data, 0);
        return tone;
    }

    static async Task Round(string label)
    {
        var fcm = FusionConnectionManager.Instance;
        Check(await Until(() => FusionConnectionManager.Instance != null && FusionConnectionManager.Instance.IsConnected && !FusionConnectionManager.Instance.Switching && Mine() != null, 40f), $"[{label}] Fusion connected + avatar spawned");
        fcm = FusionConnectionManager.Instance;
        var fvc = fcm.GetComponent<FusionVoiceClient>(); var rec = fcm.GetComponent<Recorder>();
        Check(fvc != null && rec != null && fvc.PrimaryRecorder == rec, $"[{label}] runner object has FusionVoiceClient + its own Recorder as Primary Recorder");
        bool joined = await Until(() => fvc.Client != null && fvc.Client.InRoom, 30f);
        string room = joined ? fvc.Client.CurrentRoom.Name : "(none: " + fvc.ClientState + ")";
        Check(joined && room == fcm.SessionName + "_voice", $"[{label}] voice joined '{room}' = Fusion session '{fcm.SessionName}' + _voice");
        var mine = Mine();
        Check(await Until(() => mine.RecorderInUse == rec, 5f), $"[{label}] your avatar's VoiceNetworkObject records through the runner's Recorder");
        Check(mine.SpeakerInUse != null && mine.SpeakerInUse.transform == mine.transform.Find("Head"), $"[{label}] voice plays from the avatar's Head Speaker");

        // echo test: send a tone (instead of the mic) and hear it come back from the Photon voice server
        rec.VoiceDetection = false; rec.SourceType = Recorder.InputSourceType.AudioClip; rec.AudioClip = Tone(); rec.LoopAudioClip = true;
        rec.DebugEchoMode = true; rec.TransmitEnabled = true; rec.RecordingEnabled = true;
        bool sent = await Until(() => rec.IsCurrentlyTransmitting, 10f);
        bool heard = await Until(() => mine.SpeakerInUse != null && mine.SpeakerInUse.IsPlaying, 15f);
        Check(sent && heard, $"[{label}] round trip through Photon Voice: transmitting={sent}, avatar Speaker playing={heard}");
        rec.DebugEchoMode = false; rec.SourceType = Recorder.InputSourceType.Microphone; rec.VoiceDetection = true;
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        await Round("public");
        Check(await FusionConnectionManager.JoinPrivate(" vxyz "), "switched to private code VXYZ");
        await Round("private VXYZ");
        Check(await FusionConnectionManager.JoinPublic(), "switched back to a public lobby");
        await Round("public again");
        Check(Object.FindObjectsByType<FusionVoiceClient>(FindObjectsSortMode.None).Length == 1 && Object.FindObjectsByType<Recorder>(FindObjectsSortMode.None).Length == 1, "exactly one voice client + one Recorder after switching (no leftovers)");
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
