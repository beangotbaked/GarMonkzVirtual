using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Workshop side room south of the Cave Hub Room, reached through a carved stone archway cut into the Hub's south wall
/// (beside the Overworld portal). All gear/ore stations are moved rigidly out of the Hub into it:
///   south wall  - Tech Shop + dispenser chute & tray (straight ahead of the arch), Sell Bin
///   west wall   - Storage Locker + deposit tray
///   east wall   - Geode Crusher & Forge
/// Everything is on the Default layer (GorillaLocomotion's locomotionEnabledLayers = Default).
/// Run Build(), Relocate(), Verify(), then Save(). Build() is re-runnable; Relocate() only moves stations once.
public static class BuildWorkshop
{
    // interior of the room (world space)
    const float FY = -0.88f, CY = 2.42f, X0 = -4f, X1 = 4f, Z0 = -9f, Z1 = -2.8f, T = 0.4f;
    // archway opening in the Hub's south wall (z -2.8 .. -2.4)
    const float AL = -1.6f, AR = 0.8f, AT = 1.72f;
    const float HubTopY = 2.62f; // Hub ceiling underside

    static StringBuilder sb;
    static Material M(string p) => AssetDatabase.LoadAssetAtPath<Material>(p);
    static Material Stone => M("Assets/Materials/Overworld/Carved Stone.mat");
    static Material StoneAlt => M("Assets/Materials/Overworld/Carved Stone Alt.mat");
    static Material HubStone => M("Assets/Materials/Mining/Hub Stone.mat");
    static Material Wood => M("Assets/Materials/Mining/Hub Wood Beam.mat");
    static Material LanternMat => M("Assets/Materials/Mining/Hub Lantern.mat");

    public static Bounds RoomInterior => new Bounds(new Vector3((X0 + X1) / 2, (FY + CY) / 2, (Z0 + Z1) / 2), new Vector3(X1 - X0, CY - FY, Z1 - Z0));

    static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collide = true, float yaw = 0f)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collide) Object.DestroyImmediate(g.GetComponent<BoxCollider>());
        g.layer = 0; // Default = walkable / climbable for GorillaLocomotion
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        return g;
    }

    static GameObject MinMax(string name, Transform parent, Vector3 min, Vector3 max, Material mat, bool collide = true)
        => Box(name, parent, (min + max) * 0.5f, max - min, mat, collide);

    static Light PointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range;
        l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Realtime;
        g.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
        return l;
    }

    static Material AmberCrystal()
    {
        const string path = "Assets/Materials/Mining/Sconce Amber Crystal.mat";
        var m = M(path);
        if (m == null) { m = new Material(M("Assets/Materials/Mining/Glowing Crystal.mat")); AssetDatabase.CreateAsset(m, path); }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", new Color(1f, 0.62f, 0.3f));
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(2.2f, 1.15f, 0.42f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ sconces
    /// Iron-and-wood wall lantern. wall = point on the wall face, n = into the room.
    static void LanternSconce(Transform parent, string name, Vector3 wall, Vector3 n)
    {
        var g = new GameObject(name).transform; g.SetParent(parent, false);
        float yaw = Quaternion.LookRotation(n).eulerAngles.y;
        Box("Back Plate", g, wall + n * 0.02f, new Vector3(0.16f, 0.32f, 0.04f), Wood, false, yaw);
        Box("Arm", g, wall + n * 0.13f + Vector3.up * 0.1f, new Vector3(0.035f, 0.035f, 0.22f), Wood, false, yaw);
        var c = wall + n * 0.25f;
        Box("Lantern Cap", g, c + Vector3.up * 0.02f, new Vector3(0.17f, 0.03f, 0.17f), Wood, false, yaw + 45f);
        Box("Lantern", g, c - Vector3.up * 0.1f, new Vector3(0.13f, 0.19f, 0.13f), LanternMat, false, yaw + 45f);
        Box("Lantern Base", g, c - Vector3.up * 0.21f, new Vector3(0.15f, 0.03f, 0.15f), Wood, false, yaw + 45f);
        PointLight("Sconce Light", g, c - Vector3.up * 0.1f + n * 0.08f, new Color(1f, 0.72f, 0.45f), 1.3f, 4.2f);
    }

    /// Carved stone shelf holding a cluster of warm glowing crystals.
    static void CrystalSconce(Transform parent, string name, Vector3 wall, Vector3 n, Material amber)
    {
        var g = new GameObject(name).transform; g.SetParent(parent, false);
        float yaw = Quaternion.LookRotation(n).eulerAngles.y;
        Box("Shelf", g, wall + n * 0.11f, new Vector3(0.36f, 0.06f, 0.22f), StoneAlt, false, yaw);
        Box("Shelf Bracket", g, wall + n * 0.06f - Vector3.up * 0.09f, new Vector3(0.12f, 0.14f, 0.12f), StoneAlt, false, yaw);
        var right = Vector3.Cross(Vector3.up, n);
        var basePos = wall + n * 0.12f + Vector3.up * 0.03f;
        var shards = new (Vector3 off, Vector3 size, Vector3 tilt)[]
        {
            (Vector3.zero, new Vector3(0.06f, 0.24f, 0.06f), new Vector3(0, 0, 4)),
            (right * 0.08f, new Vector3(0.045f, 0.16f, 0.045f), new Vector3(10, 0, -22)),
            (-right * 0.07f, new Vector3(0.05f, 0.18f, 0.05f), new Vector3(-8, 0, 24)),
            (n * 0.05f + right * 0.02f, new Vector3(0.035f, 0.11f, 0.035f), new Vector3(20, 0, -8)),
        };
        foreach (var s in shards)
        {
            var sh = Box("Amber Crystal", g, basePos + s.off + Vector3.up * s.size.y * 0.45f, s.size, amber, false);
            sh.transform.rotation = Quaternion.Euler(0f, yaw + 45f, 0f) * Quaternion.Euler(s.tilt);
        }
        PointLight("Crystal Light", g, basePos + Vector3.up * 0.2f + n * 0.12f, new Color(1f, 0.66f, 0.4f), 1.0f, 3.6f);
    }

    // ------------------------------------------------------------------ build
    public static string Build()
    {
        sb = new StringBuilder();
        var map = GameObject.Find("Cave Map").transform;
        var hub = map.Find("Hub Room");
        var old = map.Find("Workshop Room");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var root = new GameObject("Workshop Room").transform; root.SetParent(map, false);
        var amber = AmberCrystal();

        // ---- shell (0.4 m thick, Default layer, box colliders like the Hub)
        var shell = new GameObject("Shell").transform; shell.SetParent(root, false);
        MinMax("Floor", shell, new Vector3(X0 - T, FY - T, Z0 - T), new Vector3(X1 + T, FY, Z1), HubStone);
        MinMax("Ceiling", shell, new Vector3(X0 - T, CY, Z0 - T), new Vector3(X1 + T, CY + T, Z1), HubStone);
        MinMax("Wall W", shell, new Vector3(X0 - T, FY, Z0 - T), new Vector3(X0, CY, Z1), Stone);
        MinMax("Wall E", shell, new Vector3(X1, FY, Z0 - T), new Vector3(X1 + T, CY, Z1), Stone);
        MinMax("Wall S", shell, new Vector3(X0, FY, Z0 - T), new Vector3(X1, CY, Z0), Stone);
        // the room is wider than the Hub on the west: close the strip west of the Hub's south wall
        MinMax("Wall N (West of Hub)", shell, new Vector3(X0 - T, FY, Z1), new Vector3(-2.8f, HubTopY, Z1 + T), Stone);
        MinMax("Ceiling Seal (West of Hub)", shell, new Vector3(X0 - T, CY, Z1), new Vector3(-2.8f, HubTopY + T, Z1 + T), HubStone);

        // ---- cut the archway into the Hub's south wall (done once; the R piece keeps the original object)
        var wallS = hub.Find("Wall S");
        if (wallS != null)
        {
            wallS.name = "Wall S (Arch R)";
            wallS.position = new Vector3((AR + 6.0f) / 2f, wallS.position.y, wallS.position.z);
            wallS.localScale = new Vector3(6.0f - AR, wallS.localScale.y, wallS.localScale.z);
            var mat = wallS.GetComponent<Renderer>().sharedMaterial;
            var l = MinMax("Wall S (Arch L)", hub, new Vector3(-2.8f, FY, -2.8f), new Vector3(AL, HubTopY, -2.4f), mat);
            var a = MinMax("Wall S (Arch Above)", hub, new Vector3(AL, AT, -2.8f), new Vector3(AR, HubTopY, -2.4f), mat);
            l.transform.SetSiblingIndex(wallS.GetSiblingIndex() + 1); a.transform.SetSiblingIndex(wallS.GetSiblingIndex() + 2);
            sb.AppendLine("Hub south wall: archway cut (x " + AL + " .. " + AR + ", up to y " + AT + ")");
        }
        else sb.AppendLine("Hub south wall: archway already cut");

        // ---- carved stone archway trim on both faces
        var arch = new GameObject("Archway").transform; arch.SetParent(root, false);
        foreach (var (side, z) in new[] { ("Hub Side", -2.25f), ("Workshop Side", -2.95f) })
        {
            Box("Arch Post W (" + side + ")", arch, new Vector3(AL - 0.15f, (FY + AT) / 2f, z), new Vector3(0.3f, AT - FY, 0.3f), StoneAlt);
            Box("Arch Post E (" + side + ")", arch, new Vector3(AR + 0.15f, (FY + AT) / 2f, z), new Vector3(0.3f, AT - FY, 0.3f), StoneAlt);
            Box("Arch Lintel (" + side + ")", arch, new Vector3((AL + AR) / 2f, AT + 0.15f, z), new Vector3(AR - AL + 0.6f, 0.3f, 0.3f), StoneAlt);
            Box("Arch Keystone (" + side + ")", arch, new Vector3((AL + AR) / 2f, AT + 0.17f, z + (z > -2.6f ? 0.04f : -0.04f)), new Vector3(0.28f, 0.38f, 0.3f), Stone);
        }
        Box("Threshold", arch, new Vector3((AL + AR) / 2f, FY + 0.01f, -2.6f), new Vector3(AR - AL, 0.02f, 0.5f), StoneAlt, false);

        // ---- signs (clones of the Hub's cave entrance sign: same font + warm colour)
        var src = hub.Find("Cave Entrance Sign");
        var hubSign = Object.Instantiate(src.gameObject, arch).transform; hubSign.name = "Workshop Sign";
        hubSign.SetPositionAndRotation(new Vector3((AL + AR) / 2f, 2.3f, -2.38f), Quaternion.Euler(0f, 180f, 0f));
        hubSign.GetComponent<TextMeshPro>().text = "WORKSHOP\n<size=55%>Shop · Sell Bin · Storage · Forge</size>";
        var roomSign = Object.Instantiate(src.gameObject, arch).transform; roomSign.name = "Hub Sign";
        roomSign.SetPositionAndRotation(new Vector3((AL + AR) / 2f, 2.16f, -3.11f), Quaternion.identity);
        roomSign.GetComponent<TextMeshPro>().text = "HUB  →  <size=70%>Portal · Leaderboard · Mines</size>";
        foreach (var s in new[] { hubSign, roomSign }) { var t = s.GetComponent<TextMeshPro>(); t.rectTransform.sizeDelta = new Vector2(2.4f, 0.44f); t.enableAutoSizing = true; t.fontSizeMin = 0.3f; t.fontSizeMax = 1.75f; }

        // ---- decor: corner pillars, ceiling beams, baseboards, wall ribs
        var decor = new GameObject("Decor").transform; decor.SetParent(root, false);
        float h = CY - FY, my = (FY + CY) / 2f;
        foreach (var (x, z) in new[] { (X0 + 0.15f, Z0 + 0.15f), (X1 - 0.15f, Z0 + 0.15f), (X0 + 0.15f, Z1 - 0.15f), (X1 - 0.15f, Z1 - 0.15f) })
            Box("Corner Pillar", decor, new Vector3(x, my, z), new Vector3(0.3f, h, 0.3f), StoneAlt);
        foreach (var x in new[] { -2f, 0f, 2f })
            Box("Ceiling Beam", decor, new Vector3(x, CY - 0.125f, (Z0 + Z1) / 2f), new Vector3(0.24f, 0.25f, Z1 - Z0), Wood);
        Box("Cross Beam", decor, new Vector3(0f, CY - 0.3f, (Z0 + Z1) / 2f), new Vector3(X1 - X0, 0.12f, 0.2f), Wood);
        Box("Baseboard W", decor, new Vector3(X0 + 0.05f, FY + 0.075f, (Z0 + Z1) / 2f), new Vector3(0.1f, 0.15f, Z1 - Z0), Wood);
        Box("Baseboard E", decor, new Vector3(X1 - 0.05f, FY + 0.075f, (Z0 + Z1) / 2f), new Vector3(0.1f, 0.15f, Z1 - Z0), Wood);
        Box("Baseboard S", decor, new Vector3(0f, FY + 0.075f, Z0 + 0.05f), new Vector3(X1 - X0, 0.15f, 0.1f), Wood);
        // carved stone ribs between the stations break up the long walls
        foreach (var z in new[] { -4.4f, -7.6f })
        {
            Box("Wall Rib W", decor, new Vector3(X0 + 0.08f, my, z), new Vector3(0.16f, h, 0.24f), StoneAlt);
            Box("Wall Rib E", decor, new Vector3(X1 - 0.08f, my, z), new Vector3(0.16f, h, 0.24f), StoneAlt);
        }
        foreach (var x in new[] { -1.9f, 2.7f })
            Box("Wall Rib S", decor, new Vector3(x, my, Z0 + 0.08f), new Vector3(0.24f, h, 0.16f), StoneAlt);

        // ---- lighting: one hanging lantern in the middle + warm sconces on the walls
        var lights = new GameObject("Lights").transform; lights.SetParent(root, false);
        var c = new Vector3(0f, 0f, (Z0 + Z1) / 2f);
        Box("Lantern Chain", lights, new Vector3(c.x, (CY - 0.25f + 2.02f) / 2f, c.z), new Vector3(0.025f, CY - 0.25f - 2.02f, 0.025f), Wood, false);
        Box("Hanging Lantern Cap", lights, new Vector3(c.x, 2.02f, c.z), new Vector3(0.26f, 0.04f, 0.26f), Wood, false, 45f);
        Box("Hanging Lantern", lights, new Vector3(c.x, 1.86f, c.z), new Vector3(0.22f, 0.28f, 0.22f), LanternMat, false, 45f);
        Box("Hanging Lantern Base", lights, new Vector3(c.x, 1.7f, c.z), new Vector3(0.24f, 0.04f, 0.24f), Wood, false, 45f);
        PointLight("Lantern Light", lights, new Vector3(c.x, 1.72f, c.z), new Color(1f, 0.74f, 0.48f), 2.0f, 7f);
        LanternSconce(lights, "Wall Lantern (S, west)", new Vector3(-2.75f, 1.35f, Z0), Vector3.forward);
        LanternSconce(lights, "Wall Lantern (S, east)", new Vector3(3.15f, 1.35f, Z0), Vector3.forward);
        CrystalSconce(lights, "Crystal Sconce (W, north)", new Vector3(X0, 1.3f, -3.7f), Vector3.right, amber);
        CrystalSconce(lights, "Crystal Sconce (W, south)", new Vector3(X0, 1.3f, -8.2f), Vector3.right, amber);
        CrystalSconce(lights, "Crystal Sconce (E, north)", new Vector3(X1, 1.3f, -3.7f), Vector3.left, amber);
        CrystalSconce(lights, "Crystal Sconce (E, south)", new Vector3(X1, 1.3f, -8.0f), Vector3.left, amber);

        // ---- stone-room acoustics
        var rv = new GameObject("Stone Room Reverb"); rv.transform.SetParent(root, false);
        rv.transform.position = new Vector3(0f, 0.8f, (Z0 + Z1) / 2f);
        var zone = rv.AddComponent<AudioReverbZone>();
        zone.reverbPreset = AudioReverbPreset.Stoneroom; zone.minDistance = 3.4f; zone.maxDistance = 5.2f;

        // ---- the Hub's warm "safe room" lighting profile covers the workshop too
        sb.AppendLine(ExtendHubZone());

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        sb.AppendLine($"Workshop Room built: interior {X1 - X0:0.0} x {Z1 - Z0:0.0} m, {CY - FY:0.0} m high (Hub: 8.0 x 8.0 m, 3.5 m high)");
        sb.AppendLine($"lights: {root.GetComponentsInChildren<Light>().Length}, colliders: {root.GetComponentsInChildren<Collider>().Length}, reverb {zone.reverbPreset}");
        return sb.ToString();
    }

    static string ExtendHubZone()
    {
        var hl = Object.FindFirstObjectByType<HeadlampController>(FindObjectsInactive.Include);
        if (hl == null) return "no HeadlampController";
        var so = new SerializedObject(hl);
        var zones = so.FindProperty("zones");
        for (int i = 0; i < zones.arraySize; i++)
        {
            var z = zones.GetArrayElementAtIndex(i);
            if (z.FindPropertyRelative("name").stringValue != "Hub Room") continue;
            var bp = z.FindPropertyRelative("bounds");
            var b = bp.boundsValue;
            b.Encapsulate(new Vector3(X0 - T, FY - T, Z0 - T));
            b.Encapsulate(new Vector3(X1 + T, CY + T, Z1));
            bp.boundsValue = b;
            so.ApplyModifiedPropertiesWithoutUndo();
            return "headlamp zone 'Hub Room' now " + b.min + " .. " + b.max;
        }
        return "no 'Hub Room' zone found";
    }

    // ------------------------------------------------------------------ relocate
    struct Move { public string path; public Vector3 pivot; public float yaw; public Vector3 target; }

    static readonly Move[] Moves =
    {
        // Tech Shop + dispenser chute & tray: back of the hopper (Hub north wall, z 5.6) -> south wall, straight ahead of the arch
        new Move { path = "Mining Shop/Upgrade Machine", pivot = new Vector3(3.35f, FY, 5.6f), yaw = 180f, target = new Vector3(-0.4f, FY, Z0) },
        // the (unbought) drone parks by the shop tray, same transform as the shop
        new Move { path = "Companion Drone", pivot = new Vector3(3.35f, FY, 5.6f), yaw = 180f, target = new Vector3(-0.4f, FY, Z0) },
        // Sell Bin: its back sign board -> south wall, east of the shop with a clear gap
        new Move { path = "Mining Shop/Sell Bin", pivot = new Vector3(4.45f, FY, 4.86f), yaw = 180f, target = new Vector3(1.75f, FY, Z0 + 0.04f) },
        // Storage Locker: Hub north wall -> west wall, facing east
        new Move { path = "Mining Shop/Storage Locker", pivot = new Vector3(-1.0f, FY, 5.6f), yaw = -90f, target = new Vector3(X0, FY, -6.0f) },
        // Geode Crusher & Forge: Hub east wall -> workshop east wall (same facing)
        new Move { path = "Mining Shop/Geode Crusher & Forge", pivot = new Vector3(5.6f, FY, 2.95f), yaw = 0f, target = new Vector3(X1, FY, -5.6f) },
    };

    public static string Relocate()
    {
        sb = new StringBuilder();
        var disp = GameObject.Find("Mining Shop/Upgrade Machine/Dispenser");
        if (RoomInterior.Contains(disp.transform.position)) return "stations already in the Workshop Room - nothing moved";
        foreach (var mv in Moves)
        {
            var t = GameObject.Find(mv.path).transform;
            var R = Quaternion.Euler(0f, mv.yaw, 0f);
            // world-space chute data on dispensers must follow the move
            foreach (var d in t.GetComponentsInChildren<ShopDispenser>(true))
            {
                var so = new SerializedObject(d);
                var bp = so.FindProperty("chuteBounds"); var b = bp.boundsValue;
                if (b.size != Vector3.zero)
                {
                    var e = R * b.extents;
                    bp.boundsValue = new Bounds(mv.target + R * (b.center - mv.pivot), 2f * new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z)));
                }
                var sp = so.FindProperty("slideDirection"); sp.vector3Value = R * sp.vector3Value;
                so.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine($"  {d.name}: chute bounds -> {bp.boundsValue.center}, slide -> {sp.vector3Value}");
            }
            var from = t.position;
            t.SetPositionAndRotation(mv.target + R * (t.position - mv.pivot), R * t.rotation);
            EditorUtility.SetDirty(t);
            sb.AppendLine($"{mv.path}: {from} -> {t.position}, yaw {t.eulerAngles.y:0}");
        }
        EditorSceneManager.MarkSceneDirty(disp.scene);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ verify
    static Bounds RB(Transform t)
    {
        Bounds b = default; bool f = false;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.bounds.size == Vector3.zero) continue;
            if (!f) { b = r.bounds; f = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static bool ok;
    static void Check(bool cond, string what) { ok &= cond; sb.AppendLine((cond ? "PASS " : "FAIL ") + what); }
    static T F<T>(object o, string name) => (T)o.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(o);

    public static string Verify()
    {
        sb = new StringBuilder(); ok = true; Physics.SyncTransforms();
        var room = RoomInterior; var roomPad = room; roomPad.Expand(0.02f);
        var hub = new Bounds(new Vector3(1.6f, 0.87f, 1.6f), new Vector3(8f, 3.5f, 8f));
        var names = new[] { "Mining Shop/Upgrade Machine", "Mining Shop/Sell Bin", "Mining Shop/Storage Locker", "Mining Shop/Geode Crusher & Forge" };
        var bs = names.Select(n => RB(GameObject.Find(n).transform)).ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            Check(roomPad.Contains(bs[i].min) && roomPad.Contains(bs[i].max), $"{names[i].Substring(12)} inside the workshop ({bs[i].min.ToString("0.00")} .. {bs[i].max.ToString("0.00")})");
            Check(!bs[i].Intersects(hub), $"{names[i].Substring(12)} out of the Hub");
        }
        for (int i = 0; i < names.Length; i++)
            for (int j = i + 1; j < names.Length; j++)
            {
                var a = bs[i]; var b = bs[j];
                float gap = Mathf.Max(Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x), Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
                Check(gap >= 0.5f, $"clear space {names[i].Substring(12)} <-> {names[j].Substring(12)}: {gap:0.00} m");
            }
        // walkway from the arch into the middle of the room stays open
        var lane = new Bounds(new Vector3((AL + AR) / 2f, 0.4f, -4.6f), new Vector3(1.8f, 2.2f, 3.4f));
        Check(!bs.Any(b => b.Intersects(lane)), "open floor from the archway to the middle of the room");

        // references
        var main = ShopDispenser.Instance != null ? ShopDispenser.Instance : Object.FindObjectsByType<ShopDispenser>(FindObjectsSortMode.None).First(d => F<bool>(d, "isMainShopDispenser"));
        var panel = Object.FindFirstObjectByType<TechShopPanel>();
        Check(F<ShopDispenser>(panel, "dispenser") == main, "TechShopPanel -> main ShopDispenser");
        foreach (var d in new[] { main, StorageLockerOrFind().Chute })
        {
            var sp = d.SpawnPoint; var tp = d.TrayPoint; var cb = F<Bounds>(d, "chuteBounds");
            Check(room.Contains(sp.position) && room.Contains(tp.position), $"{d.transform.parent.name}/{d.name}: spawn {sp.position.ToString("0.00")} + tray {tp.position.ToString("0.00")} in the workshop");
            Check(cb.Contains(sp.position) && !cb.Contains(tp.position + Vector3.up * 0.1f), $"{d.name}: chute bounds hold the spawn point, not the tray");
            var slide = F<Vector3>(d, "slideDirection");
            Check(Vector3.Dot(slide, (tp.position - sp.position).normalized) > 0.5f, $"{d.name}: slide direction {slide} points down the chute to the tray");
        }
        var locker = StorageLockerOrFind();
        foreach (var ds in Object.FindObjectsByType<DepositSlot>(FindObjectsSortMode.None))
        {
            var lk = F<StorageLocker>(ds, "locker");
            Check(lk == null || lk == locker, "DepositSlot -> Storage Locker");
            Check(room.Contains(ds.transform.position), $"deposit tray trigger in the workshop {ds.transform.position.ToString("0.00")}");
        }
        var sell = GameObject.Find("Mining Shop/Sell Bin").GetComponent<SellStation>();
        var drone = Object.FindFirstObjectByType<CompanionDrone>(FindObjectsInactive.Include);
        Check(drone != null && F<SellStation>(drone, "sellStation") == sell, "CompanionDrone sell target -> relocated Sell Bin");
        Check(room.Contains(sell.transform.position + Vector3.up * 0.95f), "drone sell point is inside the workshop");
        var sm = Object.FindFirstObjectByType<GeodeSmelter>();
        var intake = F<Transform>(sm, "intakePoint"); var cs = F<Transform>(sm, "chuteSpawn");
        Check(room.Contains(intake.position) && room.Contains(cs.position), "crusher intake + output chute in the workshop");
        var outDir = cs.TransformDirection(F<Vector3>(sm, "chuteVelocity"));
        Check(room.Contains(cs.position + outDir.normalized * 0.6f), $"crusher output flies into the room ({outDir.ToString("0.0")})");
        var sellTrig = sell.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? sell.GetComponentsInChildren<Collider>().First(c => c.isTrigger);
        Check(room.Contains(sellTrig.bounds.center), "sell bin trigger in the workshop");
        var omni = OmniWatchStation.Local != null ? OmniWatchStation.Local : Object.FindFirstObjectByType<OmniWatchStation>(FindObjectsInactive.Include);
        if (omni != null) Check(omni.Portal != main && omni.Portal != locker.Chute, "OMNI watch keeps its own drop portal");

        // canvases still face into the room (poke side) - they face the opposite way of their wall's normal
        foreach (var (n, want) in new[] { ("Mining Shop/Upgrade Machine/Tech Panel", Vector3.forward), ("Mining Shop/Storage Locker/Storage Panel", Vector3.right) })
        {
            var t = GameObject.Find(n).transform;
            var cv = t.GetComponentInChildren<Canvas>(true);
            var fwd = cv.transform.forward; fwd.y = 0;
            Check(Vector3.Dot(-fwd.normalized, want) > 0.9f, $"{t.name} canvas faces into the room");
        }

        // shell + locomotion layer
        var player = Object.FindFirstObjectByType<GorillaLocomotion.Player>();
        int mask = player.locomotionEnabledLayers.value;
        var shellCols = GameObject.Find("Cave Map/Workshop Room").GetComponentsInChildren<Collider>();
        Check(shellCols.All(c => (mask & (1 << c.gameObject.layer)) != 0), $"all {shellCols.Length} workshop colliders on a GorillaLocomotion layer (mask {mask})");
        var probes = new[] { new Vector3(0, FY + 1f, -6f), new Vector3(X0 + 0.5f, FY + 1f, -3.3f), new Vector3(X1 - 0.5f, FY + 1f, Z0 + 0.5f) };
        foreach (var p in probes)
        {
            Check(Physics.Raycast(p, Vector3.down, 1.5f, mask), $"floor below {p}");
            Check(Physics.Raycast(p, Vector3.up, 3f, mask), $"ceiling above {p}");
        }
        foreach (var d in new[] { Vector3.left, Vector3.right, Vector3.back })
            Check(Physics.Raycast(new Vector3(-0.4f, 0.5f, -6f), d, 6f, mask), $"wall to the {d}");
        Check(!Physics.Raycast(new Vector3(-0.4f, 0.2f, -1.0f), Vector3.back, 3.0f, mask), "archway open between Hub and workshop");
        Check(Physics.Raycast(new Vector3(-0.4f, 2.1f, -1.0f), Vector3.back, 3.0f, mask), "wall above the archway");

        var hl = Object.FindFirstObjectByType<HeadlampController>(FindObjectsInactive.Include);
        var zonesObj = (System.Collections.IList)hl.GetType().GetField("zones", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(hl);
        var hubZone = zonesObj.Cast<object>().First(z => (string)z.GetType().GetField("name").GetValue(z) == "Hub Room");
        var hb = (Bounds)hubZone.GetType().GetField("bounds").GetValue(hubZone);
        Check(hb.Contains(room.center) && hb.Contains(room.min + Vector3.one * 0.1f), "workshop uses the Hub's warm lighting profile");
        var rz = Object.FindObjectsByType<AudioReverbZone>(FindObjectsSortMode.None).FirstOrDefault();
        Check(rz != null && rz.reverbPreset == AudioReverbPreset.Stoneroom && room.Contains(rz.transform.position), "AudioReverbZone = StoneRoom in the workshop");

        // the Hub keeps its landmarks
        foreach (var n in new[] { "Cave Map/Hub Room/Overworld Return Portal", "Cave Map/Hub Room/Hub Leaderboard", "Cave Map/Hub Room/Trophy Wall", "Cave Map/Hub Room/Cave Entrance Sign" })
            Check(hub.Contains(GameObject.Find(n).transform.position), n.Substring(18) + " still in the Hub");
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }

    static StorageLocker StorageLockerOrFind() => StorageLocker.Instance != null ? StorageLocker.Instance : Object.FindFirstObjectByType<StorageLocker>();

    public static string Save()
    {
        var s = EditorSceneManager.GetActiveScene();
        return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}";
    }
}
