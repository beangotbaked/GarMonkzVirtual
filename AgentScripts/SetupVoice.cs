using System.Linq;
using System.Text;
using Fusion;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;
using Photon.Voice.Unity.UtilityScripts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Photon Voice for Fusion setup. Run Build(), then Save().
/// Runner object (scene "FusionConnectionManager"): Recorder (the mic) + MicrophonePermission + FusionVoiceClient
/// (PrimaryRecorder = that Recorder). NetworkPlayerPrefab: VoiceNetworkObject on the root, Speaker on Head (next to the
/// existing 3D voice AudioSource), so each player's voice plays from their head.
public static class SetupVoice
{
    const string PrefabPath = "Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";

    static T Ensure<T>(GameObject go) where T : Component => go.GetComponent<T>() ?? go.AddComponent<T>();

    public static string Build()
    {
        var sb = new StringBuilder();

        // ---------------------------------------------------------------- runner object in the scene
        var fcm = Object.FindFirstObjectByType<GarMonkz.Networking.FusionConnectionManager>(FindObjectsInactive.Include);
        var go = fcm.gameObject;
        // component order matters for the room-switch clone: Recorder, permission helper, then the voice client
        var rec = Ensure<Recorder>(go);
        var perm = Ensure<MicrophonePermission>(go);
        var fvc = Ensure<FusionVoiceClient>(go);

        var so = new SerializedObject(rec);
        void Set(SerializedObject o, string prop, System.Action<SerializedProperty> a) { var p = o.FindProperty(prop); if (p == null) sb.AppendLine("  (missing property " + prop + ")"); else a(p); }
        Set(so, "transmitEnabled", p => p.boolValue = true);         // open mic, Gorilla-style
        Set(so, "voiceDetection", p => p.boolValue = true);          // only send while you're actually talking (cuts hiss + bandwidth)
        Set(so, "voiceDetectionThreshold", p => p.floatValue = 0.01f);
        Set(so, "voiceDetectionDelayMs", p => p.intValue = 500);
        Set(so, "recordingEnabled", p => p.boolValue = false);       // MicrophonePermission turns it on once the mic is allowed
        Set(so, "recordWhenJoined", p => p.boolValue = true);
        Set(so, "stopRecordingWhenPaused", p => p.boolValue = true); // headset off / app paused: stop the mic
        Set(so, "samplingRate", p => p.intValue = 48000);           // Quest / PC mics run at 48 kHz: no resampling
        so.ApplyModifiedPropertiesWithoutUndo();

        var po = new SerializedObject(perm); Set(po, "autoStart", p => p.boolValue = true); po.ApplyModifiedPropertiesWithoutUndo();

        var vo = new SerializedObject(fvc);
        Set(vo, "primaryRecorder", p => p.objectReferenceValue = rec);
        Set(vo, "usePrimaryRecorder", p => p.boolValue = false);     // VoiceNetworkObject on the avatar picks the primary recorder up
        vo.ApplyModifiedPropertiesWithoutUndo();
        fvc.UseFusionAppSettings = true;      // same AppId settings / region as Fusion
        fvc.UseFusionAuthValues = true;       // same UserId in voice as in Fusion
        fvc.AutoConnectAndJoin = true;        // follows the runner into its session's "<name>_voice" room
        fvc.ApplyDontDestroyOnLoad = false;   // the runner object stays in the scene (room switches rebuild it)
        EditorUtility.SetDirty(rec); EditorUtility.SetDirty(perm); EditorUtility.SetDirty(fvc);
        EditorSceneManager.MarkSceneDirty(go.scene);
        sb.AppendLine("runner object: " + string.Join(", ", go.GetComponents<Component>().Select(c => c.GetType().Name)));
        sb.AppendLine($"  FusionVoiceClient primary={fvc.PrimaryRecorder?.name} usePrimary={fvc.UsePrimaryRecorder} fusionSettings={fvc.UseFusionAppSettings} ddol={fvc.ApplyDontDestroyOnLoad}");

        // ---------------------------------------------------------------- player prefab
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        var head = root.transform.Find("Head");
        var src = head.GetComponent<AudioSource>();
        var speaker = Ensure<Speaker>(head.gameObject);
        var vno = Ensure<VoiceNetworkObject>(root);
        src.playOnAwake = false; src.loop = false;
        sb.AppendLine($"prefab: VoiceNetworkObject on root, Speaker on Head (AudioSource spatialBlend={src.spatialBlend} minDist={src.minDistance} maxDist={src.maxDistance} rolloff={src.rolloffMode})");
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);

        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var no = asset.GetComponent<NetworkObject>();
        sb.AppendLine("baked NetworkedBehaviours: " + string.Join(", ", no.NetworkedBehaviours.Select(b => b != null ? b.GetType().Name : "null")));
        return sb.ToString();
    }

    public static string Save()
    {
        AssetDatabase.SaveAssets();
        var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        return "saved " + s.path + " " + EditorSceneManager.SaveScene(s);
    }
}
