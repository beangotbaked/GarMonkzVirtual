using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Cosmetics;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Overworld;
using GarMonkz.Shop;
using GarMonkz.Survival;
using UnityEditor;
using UnityEngine;

public static class PlayTestOutpost
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static string V(Vector3 p) => $"({p.x:0.0},{p.y:0.0},{p.z:0.0})";
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    /// Screenshot like the VR camera (same culling mask: no own head / body).
    static string Snap(string file, Vector3 from, Vector3 at, float fov, int mask)
    {
        var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>();
        cam.cullingMask = mask; cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 600f;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        RenderTexture.active = null; System.IO.Directory.CreateDirectory("Screenshots");
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG());
        cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
        return file;
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = PlayerHealth.Local; var e = PlayerEconomyManager.Instance;
        var mainCam = Camera.main; int localLayer = LayerMask.NameToLayer("LocalAvatar");
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 2000 });

        // ---- local gorilla
        var local = Object.FindFirstObjectByType<LocalGorillaAvatar>(); var lv = local.GetComponent<GorillaAvatarVisual>();
        Check((mainCam.cullingMask & (1 << localLayer)) == 0, $"VR camera does not draw the LocalAvatar layer ({localLayer})");
        Check(lv.head.GetComponentsInChildren<Renderer>().All(r => r.gameObject.layer == localLayer) && lv.torso.GetComponentsInChildren<Renderer>().All(r => r.gameObject.layer == localLayer), "own head + torso hidden from the first-person view (mirror-only layer)");
        Check(lv.handRenderers.All(r => r.gameObject.layer == 0 && r.enabled), "own gorilla hands visible in first person");
        Check(new[] { pl.leftHandFollower, pl.rightHandFollower }.All(f => f.GetComponent<Renderer>() == null || !f.GetComponent<Renderer>().enabled), "plain rig hand spheres replaced by the gorilla hands");
        Check(Vector3.Distance(lv.handR.position, pl.rightHandFollower.position) < 0.01f && Vector3.Distance(lv.head.position, pl.headCollider.transform.position) < 0.01f, "local gorilla follows the head + hands");

        // ---- portal: Overworld Pillar -> Outpost
        var portals = Object.FindObjectsByType<OverworldPortal>(FindObjectsSortMode.None);
        var cosPortal = portals.First(p => p.transform.parent.name == "Portal - COSMETICS");
        Check(!cosPortal.Locked && cosPortal.Destination != null && cosPortal.Destination.name == "Cosmetics Outpost Spawn", "COSMETICS portal on the pillar is active -> Cosmetics Outpost Spawn");
        hp.TeleportTo(GameObject.Find("Overworld/Overworld Plaza Spawn").transform.position); await Secs(1.5f);
        cosPortal.Teleport(); await Secs(1.5f);
        var spawn = cosPortal.Destination.position;
        Check(Vector3.Distance(pl.transform.position, spawn) < 2.5f, $"stepped through -> arrived at the Outpost {V(pl.transform.position)}");
        var atm = Object.FindFirstObjectByType<OverworldAtmosphere>();
        Check(atm.InOverworld, "Outpost gets the open-sky lighting");
        bool grounded = Physics.RaycastAll(pl.transform.position, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore).Any(h => !h.collider.transform.IsChildOf(pl.transform.root));
        Check(grounded, "standing on the island");

        // ---- mirror
        var mirror = Object.FindFirstObjectByType<MirrorSurface>();
        var front = mirror.transform.position + mirror.transform.forward * 1.6f; front.y = spawn.y;
        hp.TeleportTo(front); await Secs(1.2f);
        Check(mirror.Rendering && (mirror.MirrorCamera.cullingMask & (1 << localLayer)) != 0, "mirror camera running and drawing your own gorilla");

        // ---- cosmetics panel: free fur, buy + wear hats
        var panel = Object.FindFirstObjectByType<CosmeticsPanel>();
        Check(panel.RowCount == CosmeticsSave.FurColors.Length + CosmeticsSave.Hats.Length, $"panel lists {CosmeticsSave.FurColors.Length} fur colours + {CosmeticsSave.Hats.Length - 1} hats (+ no hat)");
        int money0 = e.Money;
        panel.Select(6); await Secs(0.3f);
        Check(CosmeticsSave.FurIndex == 6 && lv.Fur == CosmeticsSave.FurColors[6].color && e.Money == money0, "tapped Ruby Red: fur changed for free, mirror gorilla recoloured instantly");
        int topRow = CosmeticsSave.FurColors.Length + 4;
        panel.Select(topRow); panel.Complete(); await Secs(0.3f);
        Check(CosmeticsSave.Owns(4) && CosmeticsSave.EquippedHat == 4 && e.Money == money0 - 600 && lv.Hat == 4 && lv.hats[4].activeSelf, $"bought the Top Hat for $600 (money {money0} -> {e.Money}), wearing it");
        // hold-to-buy with a real poke on the pad
        var holdPad = (PokeZone)typeof(CosmeticsPanel).GetField("holdPad", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(panel);
        var tip = Object.FindObjectsByType<PokeTip>(FindObjectsSortMode.None).First(t => t.Hand != null && t.Hand.IsRightHand);
        panel.Select(CosmeticsSave.FurColors.Length + 2); // Party Hat $250
        int m1 = e.Money;
        holdPad.SimulatePoke(tip, true); await Secs(0.5f);
        Check(!CosmeticsSave.Owns(2) && panel.HoldProgress > 0.2f, $"holding the pad fills the bar ({panel.HoldProgress:0.00})");
        await Secs(0.9f); holdPad.SimulatePoke(tip, false); await Secs(0.2f);
        Check(CosmeticsSave.Owns(2) && CosmeticsSave.EquippedHat == 2 && e.Money == m1 - 250, $"full hold bought + equipped the Party Hat (money {m1} -> {e.Money})");
        panel.Select(CosmeticsSave.FurColors.Length + 5); int m2 = e.Money; typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 100 });
        panel.Complete();
        Check(!CosmeticsSave.Owns(5) && e.Money == 100, "Crystal Crown ($1200) refused with only $100");
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { m2 });
        panel.Select(topRow); panel.Complete(); await Secs(0.2f);
        Check(CosmeticsSave.EquippedHat == 4 && e.Money == m2, "owned Top Hat re-worn for free");

        // ---- network sync
        var app = Object.FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None).FirstOrDefault(a => a.Object != null && a.HasStateAuthority);
        if (app != null)
        {
            await Secs(0.5f);
            var nv = app.GetComponentInChildren<GorillaAvatarVisual>(true);
            Check(app.FurColor == CosmeticsSave.FurColor && app.EquippedHatIndex == 4 && app.PlayerName.ToString() == CosmeticsSave.PlayerName, $"networked FurColor / EquippedHatIndex / PlayerName = Ruby Red / Top Hat / '{app.PlayerName}'");
            Check(nv.Fur == CosmeticsSave.FurColor && nv.Hat == 4 && nv.nameTag.text == CosmeticsSave.PlayerName, "networked avatar shows the same fur, hat and name");
            Check(nv.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled) && !nv.showNameTag, "your own networked avatar stays hidden from you (others see it, with a name tag)");
        }
        else sb.AppendLine("SKIP networked avatar not spawned (offline)");

        // ---- screenshots: what the player sees in the mirror, and a remote player's view of a gorilla
        var eye = mainCam.transform.position;
        Snap("outpost_mirror.png", eye, mirror.transform.position, 75f, mainCam.cullingMask);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatar/Gorilla Avatar.prefab");
        var dummy = Object.Instantiate(prefab); var dv = dummy.GetComponent<GorillaAvatarVisual>();
        var dh = new GameObject("dh").transform; var dl = new GameObject("dl").transform; var dr = new GameObject("dr").transform;
        var basePos = spawn + new Vector3(3f, 0.6f, 2f);
        dh.SetPositionAndRotation(basePos, Quaternion.Euler(0, 200, 0)); dl.position = basePos + dh.rotation * new Vector3(-0.35f, -0.55f, 0.3f); dr.position = basePos + dh.rotation * new Vector3(0.45f, 0.1f, 0.35f);
        dl.rotation = dr.rotation = dh.rotation;
        dv.headSource = dh; dv.leftHandSource = dl; dv.rightHandSource = dr; dv.SetFur(CosmeticsSave.FurColors[7].color); dv.SetHat(5); dv.SetName("RemoteMonke");
        await Secs(0.3f);
        Snap("outpost_remote_gorilla.png", basePos + dh.rotation * new Vector3(0.2f, 0.1f, 1.6f), basePos - Vector3.up * 0.25f, 55f, mainCam.cullingMask);
        Object.Destroy(dummy); Object.Destroy(dh.gameObject); Object.Destroy(dl.gameObject); Object.Destroy(dr.gameObject);
        Snap("outpost_overview.png", spawn + new Vector3(-22f, 14f, -26f), spawn + new Vector3(2f, -2f, 8f), 70f, mainCam.cullingMask);

        // ---- fall catcher + return portal
        hp.TeleportTo(spawn + new Vector3(20f, -35f, 30f)); await Secs(1.5f);
        Check(Vector3.Distance(pl.transform.position, spawn) < 3f, $"fell off the island -> caught and put back at the spawn {V(pl.transform.position)}");
        var ret = portals.First(p => p.transform.parent.name == "Return Portal - OVERWORLD PILLAR");
        ret.Teleport(); await Secs(1.5f);
        Check(Vector3.Distance(pl.transform.position, GameObject.Find("Overworld/Overworld Plaza Spawn").transform.position) < 2.5f, "OVERWORLD PILLAR return portal -> back on the pillar plaza");
        Snap("outpost_pillar_portal.png", cosPortal.transform.position + cosPortal.transform.forward * 5f + Vector3.up * 1.2f, cosPortal.transform.position + Vector3.up * 0.8f, 60f, mainCam.cullingMask);
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
