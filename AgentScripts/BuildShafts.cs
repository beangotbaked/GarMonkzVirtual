using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Turns the open zipline network into enclosed, hand-dug dirt lift shafts:
///  - every zipline now starts in its zone's lift station (handle waits there) and carries you back up to the Hub,
///  - each cable runs inside a jagged dirt tube built from rotated, overlapping, unevenly scaled dirt/rock chunks
///    (all on the Default layer = GorillaLocomotion walkable/climbable, with box colliders), plus invisible backing
///    walls so nobody can fall out of the map,
///  - each zone's landing ledge becomes a dirt station chamber behind a heavy ShaftAutoDoor,
///  - the Hub balcony becomes an enclosed arrival hall behind a big ShaftAutoDoor arrival gate,
///  - zone labels, lock barriers, railings and invisible blockers of the old open design are removed.
/// Does not save (call Save()).
public static class BuildShafts
{
    // ------------------------------------------------------------------ volumes
    abstract class Vol { public abstract bool Inside(Vector3 p, float grow); }

    class BoxVol : Vol
    {
        public Vector3 c; public Quaternion r; public Vector3 h;
        public BoxVol(Vector3 c, Quaternion r, Vector3 h) { this.c = c; this.r = r; this.h = h; }
        public override bool Inside(Vector3 p, float g)
        {
            var l = Quaternion.Inverse(r) * (p - c);
            return Mathf.Abs(l.x) < h.x + g && Mathf.Abs(l.y) < h.y + g && Mathf.Abs(l.z) < h.z + g;
        }
    }

    class TubeVol : Vol
    {
        public Vector3 a, d, right, up; public float len, W, H;
        public TubeVol(Vector3 cableA, Vector3 cableB, float w, float h, float drop)
        {
            d = (cableB - cableA).normalized; len = (cableB - cableA).magnitude;
            right = Vector3.Cross(Vector3.up, d).normalized; if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            up = Vector3.Cross(d, right).normalized;
            a = cableA - up * drop; W = w; H = h;
        }
        public Vector3 Center(float s) => a + d * s;
        public override bool Inside(Vector3 p, float g)
        {
            float t = Vector3.Dot(p - a, d);
            if (t < -g || t > len + g) return false;
            var q = p - (a + d * Mathf.Clamp(t, 0f, len));
            return Mathf.Abs(Vector3.Dot(q, right)) < W + g && Mathf.Abs(Vector3.Dot(q, up)) < H + g;
        }
    }

    // tube cross-section around the cable: rider hangs up to ~1.9 m below it
    const float TubeW = 1.05f, TubeH = 1.6f, TubeDrop = 0.9f;
    const float TunnelW = 2.2f, Ledge = 3.2f;

    static readonly List<Vol> shaftVols = new List<Vol>();     // tubes, chambers, hall (merge into one another)
    static readonly List<Vol> roomVols = new List<Vol>();      // existing rooms/tunnels (dirt must never poke into these)
    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
    static Transform shaftRoot;
    static Material[] dirtMats; static Material rootMat, pebbleMat, timber, iron, lanternMat;
    static int chunks, skipped, backing;

    static Transform Map => GameObject.Find("Cave Map").transform;

    // ------------------------------------------------------------------ helpers
    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool collider, bool isStatic = true)
    {
        var go = GameObject.CreatePrimitive(t);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = isStatic;
        return go;
    }

    static bool IntrudesRoom(Vector3 c, Quaternion r, Vector3 half)
    {
        for (int i = 0; i < 9; i++)
        {
            var o = i == 0 ? Vector3.zero : new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            var p = c + r * Vector3.Scale(o, half * 0.8f);
            foreach (var v in roomVols) if (v.Inside(p, 0f)) return true;
        }
        return false;
    }

    static bool InOtherShaft(Vector3 p, Vol self, float grow)
    {
        foreach (var v in shaftVols) if (v != self && v.Inside(p, grow)) return true;
        return false;
    }

    /// One dirt chunk: a rotated, unevenly scaled cube on the walkable layer with a box collider.
    static void Chunk(Transform parent, Vector3 c, Quaternion r, Vector3 size, Vol self)
    {
        if (InOtherShaft(c, self, 0.15f) || IntrudesRoom(c, r, size * 0.5f)) { skipped++; return; }
        Prim(PrimitiveType.Cube, "Dirt Chunk", parent, c, r, size, dirtMats[rnd.Next(dirtMats.Length)], true);
        chunks++;
    }

    static void Backing(Transform parent, Vector3 c, Quaternion r, Vector3 size, Vol self)
    {
        if (InOtherShaft(c, self, 0.6f) || IntrudesRoom(c, r, size * 0.5f)) return;
        var go = Prim(PrimitiveType.Cube, "Shaft Backing (invisible)", parent, c, r, size, dirtMats[0], true);
        Object.DestroyImmediate(go.GetComponent<MeshRenderer>()); Object.DestroyImmediate(go.GetComponent<MeshFilter>());
        backing++;
    }

    static Quaternion Jitter(Quaternion frame, float deg) => frame * Quaternion.Euler(R(-deg, deg), R(-deg, deg), R(-deg, deg));

    /// Dirt surface over one face of a box room: face given by its local normal axis (0=x,1=y,2=z) and sign.
    static void BoxFace(Transform parent, BoxVol v, int axis, float sign, Vol self)
    {
        int ua = (axis + 1) % 3, va = (axis + 2) % 3;
        float uh = v.h[ua] + 0.45f, vh = v.h[va] + 0.45f;
        for (float u = -uh; u <= uh + 0.01f; u += 1.1f)
            for (float w = -vh; w <= vh + 0.01f; w += 1.1f)
            {
                float th = R(0.7f, 1.0f);
                var l = new Vector3(); l[axis] = sign * (v.h[axis] + th * 0.5f + 0.05f); l[ua] = u + R(-0.15f, 0.15f); l[va] = w + R(-0.15f, 0.15f);
                var size = new Vector3(); size[axis] = th; size[ua] = R(1.3f, 1.65f); size[va] = R(1.3f, 1.65f);
                Chunk(parent, v.c + v.r * l, Jitter(v.r, 9f), size, self);
            }
    }

    static void Lantern(Transform parent, Vector3 pos, Quaternion rot)
    {
        Prim(PrimitiveType.Cube, "Shaft Lantern", parent, pos, rot, new Vector3(0.12f, 0.16f, 0.12f), lanternMat, false);
        Prim(PrimitiveType.Cube, "Lantern Bracket", parent, pos + Vector3.up * 0.1f, rot, new Vector3(0.04f, 0.04f, 0.2f), iron, false);
        var lg = new GameObject("Shaft Light"); lg.transform.SetParent(parent, false); lg.transform.position = pos;
        var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.68f, 0.38f); l.range = 5.5f; l.intensity = 0.9f; l.shadows = LightShadows.None;
    }

    // ------------------------------------------------------------------ materials
    static Material Mat(string name, Color c, float smooth, Texture tex, float metal = 0f)
    {
        var path = "Assets/Materials/Shaft/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        if (tex != null) m.SetTexture("_BaseMap", tex);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Texture2D DirtTexture()
    {
        const string path = "Assets/Textures/Dirt Noise.png";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (t != null) return t;
        if (!AssetDatabase.IsValidFolder("Assets/Textures")) AssetDatabase.CreateFolder("Assets", "Textures");
        const int n = 256; var tex = new Texture2D(n, n, TextureFormat.RGB24, false);
        var rng = new System.Random(77);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = 0f, amp = 0.55f, f = 4f / n;
                for (int o = 0; o < 4; o++) { v += Mathf.PerlinNoise(x * f + 13.1f * o, y * f + 7.7f * o) * amp; amp *= 0.5f; f *= 2.1f; }
                float speck = rng.NextDouble() < 0.025 ? (float)rng.NextDouble() * 0.35f : 0f;   // grit / tiny stones
                float c = Mathf.Clamp01(0.55f + (v - 0.5f) * 0.9f + speck);
                tex.SetPixel(x, y, new Color(c, c * 0.96f, c * 0.9f));
            }
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static string Save()
    {
        AssetDatabase.SaveAssets();
        var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(sc);
        return "Saved: " + EditorSceneManager.SaveScene(sc);
    }

    // ------------------------------------------------------------------ build
    public static string Build()
    {
        var sb = new StringBuilder();
        var net = GameObject.Find("Zipline Network").transform;
        if (net.Find("Lift Shafts") != null) return "Already built.";
        rnd = new System.Random(9001); chunks = skipped = backing = 0;
        shaftVols.Clear(); roomVols.Clear();

        if (!AssetDatabase.IsValidFolder("Assets/Materials/Shaft")) AssetDatabase.CreateFolder("Assets/Materials", "Shaft");
        var tex = DirtTexture();
        dirtMats = new[]
        {
            Mat("Dirt Soil", new Color(0.46f, 0.32f, 0.2f), 0.12f, tex), Mat("Dirt Loam Dark", new Color(0.3f, 0.2f, 0.13f), 0.1f, tex),
            Mat("Clay Rock", new Color(0.5f, 0.43f, 0.36f), 0.18f, tex), Mat("Dirt Soil Red", new Color(0.48f, 0.28f, 0.17f), 0.12f, tex),
        };
        rootMat = Mat("Root Wood", new Color(0.32f, 0.21f, 0.12f), 0.2f, null);
        pebbleMat = Mat("Pebble Stone", new Color(0.55f, 0.53f, 0.5f), 0.3f, tex);
        timber = Mat("Mine Timber", new Color(0.45f, 0.3f, 0.16f), 0.15f, tex);
        iron = Mat("Door Iron", new Color(0.24f, 0.24f, 0.26f), 0.45f, null, 0.85f);
        lanternMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Hub Lantern.mat") ?? timber;

        // ---------- existing rooms the dirt must never poke into ----------
        var pp = Object.FindFirstObjectByType<PlayerProgress>();
        var zb = new SerializedObject(pp).FindProperty("zoneBounds");
        for (int i = 0; i < zb.arraySize; i++) { var b = zb.GetArrayElementAtIndex(i).boundsValue; roomVols.Add(new BoxVol(b.center, Quaternion.identity, b.extents)); }
        roomVols.Add(new BoxVol(new Vector3(1.6f, 0.87f, 1.6f), Quaternion.identity, new Vector3(4.0f, 1.75f, 4.0f)));          // Hub interior
        foreach (Transform t in Map)
            if (t.name.StartsWith("Tunnel"))
            {
                var rs = t.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                roomVols.Add(new BoxVol(b.center, Quaternion.identity, b.extents - Vector3.one * 0.4f));
            }

        shaftRoot = new GameObject("Lift Shafts").transform; shaftRoot.SetParent(net, false);

        // ---------- the Hub arrival hall (old balcony) ----------
        var station = net.Find("Zipline Station");
        foreach (Transform c in station.Cast<Transform>().ToArray())
            if (c.name.StartsWith("Balcony Rail") || c.name == "Balcony Curb" || c.name.StartsWith("Balcony Blocker")) Object.DestroyImmediate(c.gameObject);
        var signText = station.Find("Station Sign Text").GetComponent<TMP_Text>();
        signText.text = "ZIPLINE ARRIVALS\n<size=55%>Lifts from every zone come up here</size>";
        var hubFloorMat = Map.Find("Hub Room/Floor").GetComponent<MeshRenderer>().sharedMaterial;
        Prim(PrimitiveType.Cube, "Hall Floor Extension", station, new Vector3(10.1f, -1.08f, 1.45f), Quaternion.identity, new Vector3(1.0f, 0.4f, 8.5f), hubFloorMat, true);
        var hall = new BoxVol(new Vector3(8.125f, 1.06f, 1.45f), Quaternion.identity, new Vector3(2.125f, 1.94f, 3.85f));
        shaftVols.Add(hall);

        // ---------- per zipline: reverse it, clean up, collect its chamber + tube ----------
        var lines = net.GetComponentsInChildren<CaveZipline>().OrderBy(z => z.Zone).ToArray();
        var info = new List<(CaveZipline zip, Transform landing, Vector3 lc, Quaternion rot, Vector3 n, float T, float tH, float floorY, BoxVol chamber, TubeVol tube, Vector3 start, Vector3 end)>();
        foreach (var zip in lines)
        {
            var zl = zip.transform;
            foreach (var n in new[] { "Zone Label Board", "Zone Label", "Locked Barrier" }) { var t = zl.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
            var landing = zl.Cast<Transform>().First(t => t.name.StartsWith("Landing"));
            foreach (Transform c in landing.Cast<Transform>().ToArray())
                if (c.name == "Rail" || c.name == "Rail Post" || c.name.Contains("Blocker")) Object.DestroyImmediate(c.gameObject);

            var hubAnchor = zl.Find("Top Anchor"); var zoneAnchor = zl.Find("Bottom Anchor");
            hubAnchor.name = "End Anchor (Hub)"; zoneAnchor.name = "Start Anchor (Zone)";
            var so = new SerializedObject(zip);
            so.FindProperty("startAnchor").objectReferenceValue = zoneAnchor;
            so.FindProperty("endAnchor").objectReferenceValue = hubAnchor;
            so.FindProperty("requireDiscovery").boolValue = false;
            so.FindProperty("lockedBarrier").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
            var start = zoneAnchor.position; var end = hubAnchor.position; var dir = (end - start).normalized; var flat = new Vector3(dir.x, 0, dir.z).normalized;
            var pulley = zl.Find("Pulley");
            pulley.SetPositionAndRotation(start + dir * 0.45f, Quaternion.LookRotation(dir));
            pulley.Find("Zipline Handle").rotation = Quaternion.LookRotation(flat);
            var stopper = landing.Find("Cable Stopper"); if (stopper != null) { stopper.SetParent(zl, true); stopper.SetPositionAndRotation(end - dir * 0.62f, Quaternion.LookRotation(dir)); stopper.name = "End Bumper"; }
            var sign = landing.Find("Landing Sign"); if (sign != null) sign.GetComponent<TMP_Text>().text = "GRAB THE HANDLE\n<size=60%>Lift back to the Hub</size>";
            var beacon = landing.Find("Landing Beacon"); if (beacon != null) { beacon.name = "Station Lamp"; var l = beacon.GetComponent<Light>(); l.color = new Color(1f, 0.7f, 0.4f); l.intensity = 1.2f; }

            var slab = landing.Find("Ledge Slab");
            var rot = slab.rotation; var nrm = rot * Vector3.forward;
            float floorY = slab.position.y + 0.25f;
            var lc = slab.position + Vector3.up * 0.25f;
            var tunFloor = landing.Find("Connector Tunnel/Floor");
            float T = tunFloor.localScale.z;
            float tH = landing.Find("Connector Tunnel/Ceiling").position.y - 0.2f - floorY;
            var doorOuter = lc - nrm * (T + Ledge * 0.5f);
            // connector tunnel interior counts as a room (dirt must not block it)
            roomVols.Add(new BoxVol(doorOuter + nrm * (T * 0.5f) + Vector3.up * (tH * 0.5f), rot, new Vector3(TunnelW * 0.5f, tH * 0.5f, T * 0.5f + 0.05f)));
            float n0 = T < 1.5f ? 0f : T - 0.1f, n1 = T + Ledge + 0.2f;
            var chamber = new BoxVol(doorOuter + nrm * ((n0 + n1) * 0.5f) + Vector3.up * 2.15f, rot, new Vector3(1.8f, 2.15f, (n1 - n0) * 0.5f));
            var tube = new TubeVol(start, end, TubeW, TubeH, TubeDrop);
            shaftVols.Add(chamber); shaftVols.Add(tube);
            info.Add((zip, landing, lc, rot, nrm, T, tH, floorY, chamber, tube, start, end));
        }

        // ---------- dirt: hall ----------
        var hallT = new GameObject("Arrival Hall Dirt").transform; hallT.SetParent(shaftRoot, false);
        BoxFace(hallT, hall, 2, 1f, hall); BoxFace(hallT, hall, 2, -1f, hall); BoxFace(hallT, hall, 1, 1f, hall); BoxFace(hallT, hall, 0, 1f, hall);
        // mine timbers holding up the hall ceiling
        foreach (var x in new[] { 6.9f, 8.6f })
        {
            Prim(PrimitiveType.Cube, "Ceiling Timber", hallT, new Vector3(x, 2.85f, 1.45f), Quaternion.identity, new Vector3(0.22f, 0.22f, 7.8f), timber, false);
            foreach (var z in new[] { -2.3f, 5.2f }) Prim(PrimitiveType.Cube, "Timber Post", hallT, new Vector3(x, 0.98f, z), Quaternion.identity, new Vector3(0.22f, 3.8f, 0.22f), timber, true);
        }

        // ---------- dirt: chambers + tubes ----------
        foreach (var it in info)
        {
            var root = new GameObject("Lift Shaft - Zone " + it.zip.Zone).transform; root.SetParent(shaftRoot, false);
            var ch = new GameObject("Station Chamber").transform; ch.SetParent(root, false);
            BoxFace(ch, it.chamber, 0, 1f, it.chamber); BoxFace(ch, it.chamber, 0, -1f, it.chamber);
            BoxFace(ch, it.chamber, 1, 1f, it.chamber); BoxFace(ch, it.chamber, 1, -1f, it.chamber);
            BoxFace(ch, it.chamber, 2, 1f, it.chamber); BoxFace(ch, it.chamber, 2, -1f, it.chamber);
            // support timbers at the chamber mouth
            var mouth = it.lc - it.n * (Ledge * 0.5f) + it.n * 0.3f;
            foreach (var s in new[] { -1f, 1f }) Prim(PrimitiveType.Cube, "Timber Post", ch, mouth + it.rot * new Vector3(s * 1.65f, 2.1f, 0f), it.rot, new Vector3(0.22f, 4.2f, 0.22f), timber, true);
            Prim(PrimitiveType.Cube, "Timber Lintel", ch, mouth + it.rot * new Vector3(0, 4.1f, 0f), it.rot, new Vector3(3.6f, 0.24f, 0.24f), timber, false);

            var tb = new GameObject("Dirt Tube").transform; tb.SetParent(root, false);
            var t = it.tube; var frame = Quaternion.LookRotation(t.d, t.up);
            int ring = 0;
            for (float s = -0.6f; s <= t.len + 0.6f; s += 1.0f, ring++)
            {
                var c = t.Center(s);
                // floor + ceiling
                for (float x = -TubeW - 0.45f; x <= TubeW + 0.46f; x += 1.0f)
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        float th = R(0.7f, 1.0f);
                        var p = c + t.right * (x + R(-0.12f, 0.12f)) + t.up * sgn * (TubeH + th * 0.5f + 0.05f) + t.d * R(-0.15f, 0.15f);
                        Chunk(tb, p, Jitter(frame, 10f), new Vector3(R(1.2f, 1.55f), th, R(1.3f, 1.65f)), t);
                    }
                // side walls
                for (float y = -TubeH + 0.2f; y <= TubeH - 0.19f; y += 1.0f)
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        float th = R(0.7f, 1.0f);
                        var p = c + t.right * sgn * (TubeW + th * 0.5f + 0.05f) + t.up * (y + R(-0.12f, 0.12f)) + t.d * R(-0.15f, 0.15f);
                        Chunk(tb, p, Jitter(frame, 10f), new Vector3(th, R(1.2f, 1.55f), R(1.3f, 1.65f)), t);
                    }
                // invisible backing every 2 m: nothing can slip between chunks and fall out of the map
                if (ring % 2 == 0)
                {
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        Backing(tb, c + t.right * sgn * (TubeW + 1.2f), frame, new Vector3(0.3f, 2f * TubeH + 2.8f, 2.3f), t);
                        Backing(tb, c + t.up * sgn * (TubeH + 1.2f), frame, new Vector3(2f * TubeW + 2.8f, 0.3f, 2.3f), t);
                    }
                }
                // pebbles on the floor, roots poking out of the ceiling / walls
                if (!InOtherShaft(c, t, 0f) && s > 0.5f && s < t.len - 0.5f)
                {
                    for (int k = 0; k < 2; k++)
                        Prim(PrimitiveType.Sphere, "Pebble", tb, c + t.right * R(-0.8f, 0.8f) - t.up * (TubeH - 0.05f) + t.d * R(-0.5f, 0.5f), Random.rotation, new Vector3(R(0.08f, 0.2f), R(0.06f, 0.14f), R(0.08f, 0.2f)), pebbleMat, false);
                    if (ring % 2 == 1)
                    {
                        float side = rnd.NextDouble() < 0.5 ? -1f : 1f;
                        var basePt = c + t.up * (TubeH - 0.05f) + t.right * side * R(0.4f, 0.95f);
                        var tip = basePt - t.up * R(0.25f, 0.5f) + t.d * R(-0.3f, 0.3f) - t.right * side * R(0.05f, 0.2f);
                        var root2 = Prim(PrimitiveType.Cylinder, "Root", tb, (basePt + tip) * 0.5f, Quaternion.FromToRotation(Vector3.up, tip - basePt), new Vector3(R(0.025f, 0.05f), (tip - basePt).magnitude * 0.5f, R(0.025f, 0.05f)), rootMat, false);
                    }
                    if (ring % 9 == 4) Lantern(tb, c + t.right * (TubeW - 0.25f) + t.up * (TubeH - 0.35f), frame);
                }
            }

            // ---------- entrance door (zone side of the connector tunnel) ----------
            var doorOuter = it.lc - it.n * (it.T + Ledge * 0.5f);
            var doorPlane = doorOuter + it.n * Mathf.Min(0.25f, it.T * 0.5f);
            var door = new GameObject("Shaft Entrance Door").transform; door.SetParent(root, false);
            door.SetPositionAndRotation(new Vector3(doorPlane.x, it.floorY, doorPlane.z), it.rot);
            float dh = it.tH;
            foreach (var s in new[] { -1f, 1f })
            {
                Prim(PrimitiveType.Cube, "Door Post", door, door.TransformPoint(new Vector3(s * 0.98f, dh * 0.5f, 0)), it.rot, new Vector3(0.24f, dh, 0.34f), timber, true);
                Prim(PrimitiveType.Cube, "Post Strap", door, door.TransformPoint(new Vector3(s * 0.98f, dh * 0.5f, -0.175f)), it.rot, new Vector3(0.26f, dh * 0.9f, 0.02f), iron, false);
            }
            Prim(PrimitiveType.Cube, "Door Header", door, door.TransformPoint(new Vector3(0, dh - 0.12f, 0)), it.rot, new Vector3(2.2f, 0.26f, 0.36f), timber, true);
            var leaf = new GameObject("Door Leaf").transform; leaf.SetParent(door, false); leaf.localPosition = new Vector3(0, (dh - 0.25f) * 0.5f, 0.06f);
            var leafCol = leaf.gameObject.AddComponent<BoxCollider>(); leafCol.size = new Vector3(1.75f, dh - 0.25f, 0.14f);
            for (int p = 0; p < 4; p++)
                Prim(PrimitiveType.Cube, "Leaf Plank", leaf, leaf.TransformPoint(new Vector3(-0.66f + p * 0.44f, 0, 0)), it.rot, new Vector3(0.42f, dh - 0.27f, 0.12f), timber, false, false);
            foreach (var y in new[] { -0.32f, 0f, 0.32f })
                Prim(PrimitiveType.Cube, "Leaf Iron Band", leaf, leaf.TransformPoint(new Vector3(0, y * (dh - 0.25f), -0.07f)), it.rot, new Vector3(1.78f, 0.1f, 0.02f), iron, false, false);
            Prim(PrimitiveType.Cube, "Leaf Kick Plate", leaf, leaf.TransformPoint(new Vector3(0, -(dh - 0.25f) * 0.5f + 0.1f, -0.07f)), it.rot, new Vector3(1.78f, 0.2f, 0.02f), iron, false, false);
            var signT = new GameObject("Lift Sign"); signT.transform.SetParent(door, false);
            signT.transform.localPosition = new Vector3(1.55f, 1.75f, -0.68f);
            var signTmp = signT.AddComponent<TextMeshPro>(); signTmp.text = "ZIPLINE LIFT\n<size=60%>Back to the Hub</size>"; signTmp.fontSize = 0.9f; signTmp.alignment = TextAlignmentOptions.Center; signTmp.color = new Color(1f, 0.8f, 0.45f); signTmp.fontStyle = FontStyles.Bold; signTmp.rectTransform.sizeDelta = new Vector2(1.1f, 0.4f);
            var signBoard = Prim(PrimitiveType.Cube, "Lift Sign Board", door, door.TransformPoint(new Vector3(1.55f, 1.75f, -0.66f)), it.rot, new Vector3(1.15f, 0.42f, 0.03f), timber, false);
            BoxCollider Zone(string name, Vector3 c, Vector3 size)
            {
                var g = new GameObject(name); g.transform.SetParent(door, false); g.transform.localPosition = c; g.layer = 2;
                var bc = g.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = size; return bc;
            }
            float zFar = it.T - Mathf.Min(0.25f, it.T * 0.5f) + Ledge + 0.2f;
            var doorway = Zone("Doorway Zone (trigger)", new Vector3(0, dh * 0.5f, 0), new Vector3(TunnelW, dh, 0.7f));
            var exitZ = Zone("Exit Zone (trigger)", new Vector3(0, dh * 0.5f, 0.85f), new Vector3(TunnelW + 0.4f, dh, 1.0f));
            var insideZ = Zone("Shaft Threshold Zone (trigger)", new Vector3(0, 2.15f, (1.35f + zFar) * 0.5f), new Vector3(3.6f, 4.3f, zFar - 1.35f));
            var safe = new GameObject("Glide Target (at handle)").transform; safe.SetParent(door, false);
            var grip = it.start + (it.end - it.start).normalized * 0.45f + Vector3.down * 0.6f;
            var flatDir = new Vector3(it.end.x - it.start.x, 0, it.end.z - it.start.z).normalized;
            safe.position = new Vector3(grip.x, it.floorY + 1.4f, grip.z) - flatDir * 0.5f;
            if (!it.chamber.Inside(safe.position, -0.4f)) safe.position = it.lc + Vector3.up * 1.4f;
            var dust = MakeDust(door, dh);
            var sad = door.gameObject.AddComponent<ShaftAutoDoor>();
            var dso = new SerializedObject(sad);
            dso.FindProperty("mode").enumValueIndex = (int)ShaftAutoDoor.Mode.Entrance;
            var zl2 = dso.FindProperty("ziplines"); zl2.arraySize = 1; zl2.GetArrayElementAtIndex(0).objectReferenceValue = it.zip;
            dso.FindProperty("leaf").objectReferenceValue = leaf; dso.FindProperty("openOffset").vector3Value = new Vector3(0, dh - 0.2f, 0);
            dso.FindProperty("dust").objectReferenceValue = dust;
            dso.FindProperty("insideZone").objectReferenceValue = insideZ; dso.FindProperty("exitZone").objectReferenceValue = exitZ; dso.FindProperty("doorwayZone").objectReferenceValue = doorway;
            dso.FindProperty("safePoint").objectReferenceValue = safe;
            dso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"Zone {it.zip.Zone}: tube {t.len:0.0} m, door at {door.position.ToString("0.0")}");
        }

        // ---------- Hub arrival gate ----------
        var gate = new GameObject("Arrival Gate").transform; gate.SetParent(shaftRoot, false);
        gate.SetPositionAndRotation(new Vector3(10.3f, -0.88f, 1.45f), Quaternion.LookRotation(Vector3.right));
        foreach (var s in new[] { -1f, 1f }) Prim(PrimitiveType.Cube, "Gate Post", gate, gate.TransformPoint(new Vector3(s * 4.0f, 1.95f, 0)), gate.rotation, new Vector3(0.35f, 3.9f, 0.4f), timber, true);
        Prim(PrimitiveType.Cube, "Gate Header", gate, gate.TransformPoint(new Vector3(0, 3.75f, 0)), gate.rotation, new Vector3(8.4f, 0.4f, 0.45f), timber, true);
        var gleaf = new GameObject("Gate Leaf").transform; gleaf.SetParent(gate, false); gleaf.localPosition = new Vector3(0, 1.8f, 0.05f);
        var gcol = gleaf.gameObject.AddComponent<BoxCollider>(); gcol.size = new Vector3(7.7f, 3.6f, 0.16f);
        for (float y = -1.6f; y <= 1.61f; y += 0.8f) Prim(PrimitiveType.Cube, "Gate Beam", gleaf, gleaf.TransformPoint(new Vector3(0, y, 0)), gate.rotation, new Vector3(7.7f, 0.22f, 0.16f), timber, false, false);
        for (float x = -3.6f; x <= 3.61f; x += 0.6f) Prim(PrimitiveType.Cube, "Gate Bar", gleaf, gleaf.TransformPoint(new Vector3(x, 0, -0.09f)), gate.rotation, new Vector3(0.06f, 3.6f, 0.05f), iron, false, false);
        var gSign = new GameObject("Gate Sign"); gSign.transform.SetParent(gate, false); gSign.transform.position = new Vector3(10.05f, 3.2f, 1.45f); gSign.transform.rotation = Quaternion.Euler(0, 90, 0);
        var gTmp = gSign.AddComponent<TextMeshPro>(); gTmp.text = "LIFT ARRIVALS\n<size=55%>Ride the lift in any zone to come back here</size>"; gTmp.fontSize = 1.1f; gTmp.alignment = TextAlignmentOptions.Center; gTmp.color = new Color(1f, 0.8f, 0.45f); gTmp.fontStyle = FontStyles.Bold; gTmp.rectTransform.sizeDelta = new Vector2(4f, 0.5f);
        BoxCollider GZone(string name, Vector3 c, Vector3 size)
        {
            var g = new GameObject(name); g.transform.SetParent(gate, false); g.transform.localPosition = c; g.layer = 2;
            var bc = g.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = size; return bc;
        }
        var gDoorway = GZone("Doorway Zone (trigger)", new Vector3(0, 1.9f, 0), new Vector3(7.8f, 3.8f, 0.8f));
        var gInside = GZone("Shaft Side Zone (trigger)", new Vector3(0, 1.9f, 3.0f), new Vector3(10f, 6f, 5.2f));
        var gSafe = new GameObject("Glide Target (hall)").transform; gSafe.SetParent(gate, false); gSafe.position = new Vector3(7.6f, 0.6f, 1.45f);
        var gDust = MakeDust(gate, 3.8f, 7.6f);
        var gad = gate.gameObject.AddComponent<ShaftAutoDoor>();
        var gso = new SerializedObject(gad);
        gso.FindProperty("mode").enumValueIndex = (int)ShaftAutoDoor.Mode.ArrivalGate;
        var gz = gso.FindProperty("ziplines"); gz.arraySize = lines.Length; for (int i = 0; i < lines.Length; i++) gz.GetArrayElementAtIndex(i).objectReferenceValue = lines[i];
        gso.FindProperty("leaf").objectReferenceValue = gleaf; gso.FindProperty("openOffset").vector3Value = new Vector3(0, 3.9f, 0);
        gso.FindProperty("closeSeconds").floatValue = 2.2f; gso.FindProperty("openSeconds").floatValue = 1.4f;
        gso.FindProperty("dust").objectReferenceValue = gDust;
        gso.FindProperty("insideZone").objectReferenceValue = gInside; gso.FindProperty("doorwayZone").objectReferenceValue = gDoorway;
        gso.FindProperty("safePoint").objectReferenceValue = gSafe;
        gso.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine($"dirt chunks: {chunks} (skipped {skipped} that would poke into rooms/other shafts), invisible backing walls: {backing}");
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    static ParticleSystem MakeDust(Transform parent, float h, float width = 2.0f)
    {
        var g = new GameObject("Door Dust"); g.transform.SetParent(parent, false); g.transform.localPosition = new Vector3(0, 0.05f, 0);
        var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.playOnAwake = false; main.loop = false; main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f); main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.43f, 0.3f, 0.55f), new Color(0.4f, 0.3f, 0.2f, 0.4f)); main.gravityModifier = -0.02f; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(width, 0.1f, 0.4f);
        var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) }); col.color = gr;
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
        g.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Ambient Particles (Alpha).mat");
        return ps;
    }
}
