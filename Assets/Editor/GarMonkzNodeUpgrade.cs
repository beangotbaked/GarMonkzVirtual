namespace GarMonkz.EditorTools
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEditor;
    using UnityEditor.SceneManagement;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// One-click upgrade (menu: GarMonkz > Upgrade Nodes + Fix Dripstones):
    ///  1. backs up the original node meshes (Assets/Meshes/Nodes/PreUpgradeBackup), then regenerates every mineable
    ///     ore / crystal node mesh and the Mega-Geode spire meshes IN PLACE with the high-detail infused formations
    ///     (same asset files = same GUIDs, so every prefab and scene reference picks them up automatically);
    ///  2. gives the crystal / metal materials richer emissive + metallic PBR settings;
    ///  3. makes sure every crystal node prefab has its zone-coloured shimmering Point Light wired into NodeFormation
    ///     (which turns it, the glow and the sparkles off while broken and fades them back on respawn);
    ///  4. opens Main.unity, re-measures every FallingDripstone's roof-to-floor drop and refits its trigger column in
    ///     world space so it reaches the floor of the 3x taller caves;
    ///  5. saves the prefabs, assets and scene, verifies everything and reports the Console error count.
    /// "Restore Original Node Meshes" puts the backed-up meshes back.
    /// </summary>
    public static class GarMonkzNodeUpgrade
    {
        private const string MeshFolder = "Assets/Meshes/Nodes";
        private const string BackupFolder = "Assets/Meshes/Nodes/PreUpgradeBackup";
        private const string PrefabFolder = "Assets/Prefabs/Mining";
        private const string MainScene = "Assets/Scenes/Main.unity";
        private const string Title = "GarMonkz Node Upgrade";

        private static readonly string[] NodePrefabs =
        {
            "OreNode", "CrystalNode", "DeepCrystalNode", "EmeraldClusterNode", "RubyMagmaCoreNode", "VoidObsidianNode", "PrismaticStarCoreNode",
        };

        // ------------------------------------------------------------------------------------------------------------
        [MenuItem("GarMonkz/Upgrade Nodes + Fix Dripstones (Run All)", priority = 0)]
        public static void RunAll()
        {
            if (!CanRun()) return;
            int choice = EditorUtility.DisplayDialogComplex(Title,
                "This will:\n" +
                "- back up and regenerate all ore / crystal node + Mega-Geode meshes with high-detail infused formations\n" +
                "- upgrade the crystal / metal materials and node Point Lights\n" +
                "- refit every FallingDripstone trigger column to the real cave floor\n" +
                "- save the prefabs and Main.unity\n\n" +
                "Detail level? (Ultra = about 10x the old triangle count. High = about 4x, lighter on Quest.)",
                "Ultra (10x)", "Cancel", "High (4x)");
            if (choice == 1) return;
            int detail = choice == 0 ? 3 : 2;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var log = new StringBuilder("[GarMonkz] Node + dripstone upgrade\n");
            ClearConsole();
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Backing up meshes...", 0.05f);
                BackupMeshes(log);
                EditorUtility.DisplayProgressBar(Title, "Regenerating node meshes...", 0.2f);
                RegenerateMeshes(detail, log);
                EditorUtility.DisplayProgressBar(Title, "Upgrading node prefabs + lights...", 0.5f);
                var materials = UpgradeNodePrefabs(log);
                EditorUtility.DisplayProgressBar(Title, "Upgrading scene (dripstones, Mega-Geodes)...", 0.65f);
                UpgradeScene(materials, log);
                EditorUtility.DisplayProgressBar(Title, "Snapping nodes onto floor surfaces...", 0.78f);
                SnapNodes(log);
                EditorUtility.DisplayProgressBar(Title, "Upgrading materials...", 0.88f);
                UpgradeMaterials(materials, log);
                AssetDatabase.SaveAssets();
                EditorUtility.DisplayProgressBar(Title, "Verifying...", 0.95f);
                Verify(log);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("FAILED: " + e.Message);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Debug.Log(log.ToString());
            int errors = ConsoleErrorCount();
            EditorUtility.DisplayDialog(Title, errors == 0
                ? "Done. Scene and prefabs saved, 0 Console errors.\nDetails are in the Console log."
                : "Done, but the Console shows " + errors + " error(s). Check the Console log.", "OK");
        }

        [MenuItem("GarMonkz/Snap Nodes to Floor (All Zones)", priority = 2)]
        public static void SnapNodesToFloor()
        {
            if (!CanRun() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new StringBuilder("[GarMonkz] Snap nodes to floor\n");
            int snapped = SnapNodes(log);
            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log(log.ToString());
            EditorUtility.DisplayDialog(Title, snapped + " node(s) snapped flush onto floor surfaces. Scene saved.", "OK");
        }

        // Raycast downward from above each OreNode and shift it so its mesh base sits on the hit surface.
        private static int SnapNodes(StringBuilder log)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != MainScene) scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // Exclude IgnoreRaycast (layer 2) and Water (layer 4); never hit triggers.
            int mask = ~((1 << 2) | (1 << 4));
            const float surfacePad = 0.06f; // 6 cm clear of the floor surface

            var nodes = UnityEngine.Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int snapped = 0, noFloor = 0;
            foreach (var node in nodes)
            {
                var t = node.transform;
                // Distance from pivot to the bottom of the mesh (can be non-zero when pivot is centred).
                var nodeRenderers = node.GetComponentsInChildren<Renderer>(true);
                float baseOffset = 0f;
                if (nodeRenderers.Length > 0)
                {
                    var b = nodeRenderers[0].bounds;
                    foreach (var r in nodeRenderers) b.Encapsulate(r.bounds);
                    baseOffset = t.position.y - b.min.y;
                }

                var origin = t.position + Vector3.up * 10f;
                if (Physics.Raycast(origin, Vector3.down, out var hit, 25f, mask, QueryTriggerInteraction.Ignore))
                {
                    float newY = hit.point.y + baseOffset + surfacePad;
                    if (Mathf.Abs(t.position.y - newY) > 0.005f)
                    {
                        Undo.RecordObject(t, "Snap node to floor");
                        t.position = new Vector3(t.position.x, newY, t.position.z);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                        snapped++;
                    }
                }
                else
                {
                    log.AppendLine("  WARNING: no floor under " + node.name + " at " + t.position + " (unchanged)");
                    noFloor++;
                }
            }
            log.AppendLine("Node snap: " + snapped + " moved, " + noFloor + " no-floor (unchanged), " + (nodes.Length - snapped - noFloor) + " already on surface.");
            return snapped;
        }

        [MenuItem("GarMonkz/Fix Dripstone Columns Only", priority = 1)]
        public static void FixDripstonesOnly()
        {
            if (!CanRun() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new StringBuilder("[GarMonkz] Dripstone columns\n");
            UpgradeScene(new Dictionary<Material, NodeMeshGenerator.Kind>(), log);
            Debug.Log(log.ToString());
        }

        [MenuItem("GarMonkz/Restore Original Node Meshes", priority = 20)]
        public static void RestoreMeshes()
        {
            if (!CanRun()) return;
            if (!AssetDatabase.IsValidFolder(BackupFolder)) { EditorUtility.DisplayDialog(Title, "No backup found.", "OK"); return; }
            int restored = 0;
            foreach (var path in MeshPaths())
            {
                var backup = AssetDatabase.LoadAssetAtPath<Mesh>(BackupPath(path));
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (backup == null || mesh == null) continue;
                EditorUtility.CopySerialized(backup, mesh);
                mesh.name = Path.GetFileNameWithoutExtension(path);
                EditorUtility.SetDirty(mesh);
                restored++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[GarMonkz] Restored " + restored + " node meshes from " + BackupFolder);
        }

        private static bool CanRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Leave Play mode first.", "OK");
                return false;
            }
            return true;
        }

        // ---------- 1. meshes ---------------------------------------------------------------------------------------
        private static IEnumerable<string> MeshPaths()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(BackupFolder) || !path.EndsWith(".asset")) continue;
                if (NodeMeshGenerator.Classify(Path.GetFileNameWithoutExtension(path)) == NodeMeshGenerator.Kind.Skip) continue;
                yield return path;
            }
        }

        private static string BackupPath(string path) => BackupFolder + "/" + Path.GetFileName(path);

        private static void BackupMeshes(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(BackupFolder)) AssetDatabase.CreateFolder(MeshFolder, "PreUpgradeBackup");
            int n = 0;
            foreach (var path in MeshPaths().ToList())
            {
                var dst = BackupPath(path);
                if (File.Exists(dst)) continue; // keep the very first originals
                if (AssetDatabase.CopyAsset(path, dst)) n++;
            }
            log.AppendLine("Backed up " + n + " original meshes to " + BackupFolder + " (existing backups kept).");
        }

        private static void RegenerateMeshes(int detail, StringBuilder log)
        {
            var paths = MeshPaths().ToList();
            // how many spire meshes share a node / geode (the spire total is split between them)
            var spireMeshes = new Dictionary<string, int>();
            foreach (var p in paths)
            {
                var name = Path.GetFileNameWithoutExtension(p);
                var kind = NodeMeshGenerator.Classify(name);
                if (kind != NodeMeshGenerator.Kind.SpireCluster && kind != NodeMeshGenerator.Kind.GeodeRing) continue;
                var group = Group(name);
                spireMeshes[group] = spireMeshes.TryGetValue(group, out int c) ? c + 1 : 1;
            }

            int oldTris = 0, newTris = 0, count = 0;
            foreach (var path in paths)
            {
                var name = Path.GetFileNameWithoutExtension(path);
                var kind = NodeMeshGenerator.Classify(name);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null) continue;
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(BackupPath(path)) ?? mesh;
                var target = original.bounds;
                oldTris += TriCount(original);

                spireMeshes.TryGetValue(Group(name), out int groupSpires);
                int total = kind == NodeMeshGenerator.Kind.GeodeRing ? 14 : 12;
                int spires = Mathf.Clamp(Mathf.RoundToInt(total / (float)Mathf.Max(1, groupSpires)), 2, 14);

                var built = NodeMeshGenerator.Build(kind, name, target, NodeMeshGenerator.StableSeed(name), detail, spires, name.StartsWith("OreNode"));
                if (built == null) continue;

                mesh.Clear();
                mesh.indexFormat = built.indexFormat;
                mesh.SetVertices(built.vertices);
                mesh.SetNormals(built.normals);
                mesh.SetTangents(built.tangents);
                mesh.SetUVs(0, new List<Vector2>(built.uv));
                mesh.SetTriangles(built.triangles, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
                EditorUtility.SetDirty(mesh);
                UnityEngine.Object.DestroyImmediate(built);
                newTris += TriCount(mesh);
                count++;
            }
            AssetDatabase.SaveAssets();
            log.AppendLine("Regenerated " + count + " node meshes (detail " + detail + "): " + oldTris + " -> " + newTris + " triangles (" +
                           (oldTris > 0 ? (newTris / (float)oldTris).ToString("0.0") : "?") + "x).");
        }

        private static string Group(string meshName)
        {
            int i = meshName.IndexOf(" Parts ", StringComparison.Ordinal);
            if (i < 0) i = meshName.IndexOf(" Spires ", StringComparison.Ordinal);
            return i < 0 ? meshName : meshName.Substring(0, i);
        }

        private static int TriCount(Mesh m)
        {
            int n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3;
            return n;
        }

        // ---------- 2/3. prefabs + lights -----------------------------------------------------------------------------
        private static Dictionary<Material, NodeMeshGenerator.Kind> UpgradeNodePrefabs(StringBuilder log)
        {
            var materials = new Dictionary<Material, NodeMeshGenerator.Kind>();
            foreach (var prefabName in NodePrefabs)
            {
                var path = PrefabFolder + "/" + prefabName + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { log.AppendLine("  missing prefab " + path); continue; }
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    CollectMaterials(root, materials);
                    var node = root.GetComponent<OreNode>();
                    var formation = root.GetComponentInChildren<NodeFormation>(true);
                    if (formation == null) { log.AppendLine("  " + prefabName + ": no NodeFormation (skipped)"); continue; }

                    bool crystal = root.GetComponentsInChildren<MeshFilter>(true)
                        .Any(f => f.sharedMesh != null && f.sharedMesh.name.Contains("Spire"));
                    var so = new SerializedObject(formation);
                    var lightProp = so.FindProperty("glowLight");
                    var light = lightProp.objectReferenceValue as Light;
                    if (crystal)
                    {
                        var colour = node != null ? CaveGlowFX.ColorFor(node.DropType) : Color.white;
                        if (light == null)
                        {
                            var go = new GameObject("Crystal Light");
                            go.transform.SetParent(formation.transform, false);
                            go.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                            light = go.AddComponent<Light>();
                            light.color = colour;
                            lightProp.objectReferenceValue = light;
                        }
                        light.type = LightType.Point;
                        light.shadows = LightShadows.None;
                        light.renderMode = LightRenderMode.Auto;
                        if (light.color.maxColorComponent < 0.05f || light.color == Color.white) light.color = colour;
                        // reach the surrounding bumpy walls + floor, with a gentle shimmer
                        Raise(so, "lightRange", 4.5f);
                        Raise(so, "lightIntensity", 1.8f);
                        Raise(so, "shimmer", 0.22f);
                        if (so.FindProperty("sparkles").objectReferenceValue == null)
                        {
                            var ps = formation.GetComponentsInChildren<ParticleSystem>(true).FirstOrDefault(p => p.name.Contains("Sparkle"));
                            if (ps != null) so.FindProperty("sparkles").objectReferenceValue = ps;
                        }
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    log.AppendLine("  " + prefabName + ": " + (crystal ? "crystal node, Point Light " + ColorUtility.ToHtmlStringRGB(light.color) + " range 4.5 (off while broken)" : "ore node (no glow light)"));
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            return materials;
        }

        private static void Raise(SerializedObject so, string prop, float min)
        {
            var p = so.FindProperty(prop);
            if (p != null && p.floatValue < min) p.floatValue = min;
        }

        private static void CollectMaterials(GameObject root, Dictionary<Material, NodeMeshGenerator.Kind> into)
        {
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                var kind = NodeMeshGenerator.Classify(f.sharedMesh.name);
                if (kind == NodeMeshGenerator.Kind.Skip) continue;
                var r = f.GetComponent<MeshRenderer>();
                if (r == null) continue;
                foreach (var m in r.sharedMaterials) if (m != null && !into.ContainsKey(m)) into[m] = kind;
            }
        }

        // ---------- 4. scene ----------------------------------------------------------------------------------------
        private static void UpgradeScene(Dictionary<Material, NodeMeshGenerator.Kind> materials, StringBuilder log)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != MainScene) scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // Mega-Geode materials (their spire meshes live in the scene, not in a prefab)
            foreach (var root in scene.GetRootGameObjects()) CollectMaterials(root, materials);

            var drips = UnityEngine.Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int ok = 0;
            float minH = float.MaxValue, maxH = 0f;
            foreach (var d in drips)
            {
                var box = d.GetComponent<BoxCollider>();
                Undo.RecordObjects(new UnityEngine.Object[] { d, box }, "Refit dripstone column");
                if (d.RefreshColumn())
                {
                    ok++;
                    minH = Mathf.Min(minH, d.FloorDistance);
                    maxH = Mathf.Max(maxH, d.FloorDistance);
                }
                else log.AppendLine("  WARNING: no floor found under " + d.name + " (it keeps its saved height)");
                PrefabUtility.RecordPrefabInstancePropertyModifications(d);
                PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("Dripstones: " + drips.Length + " found, " + ok + " columns refitted to the floor" +
                           (ok > 0 ? " (drops " + minH.ToString("0.0") + "-" + maxH.ToString("0.0") + " m)" : "") + ". Scene saved.");
        }

        // ---------- 2. materials ------------------------------------------------------------------------------------
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int SmoothId = Shader.PropertyToID("_Smoothness");

        private static void UpgradeMaterials(Dictionary<Material, NodeMeshGenerator.Kind> materials, StringBuilder log)
        {
            int crystals = 0, metals = 0;
            foreach (var pair in materials)
            {
                var m = pair.Key;
                if (!AssetDatabase.Contains(m)) continue;
                switch (pair.Value)
                {
                    case NodeMeshGenerator.Kind.SpireCluster:
                    case NodeMeshGenerator.Kind.GeodeRing:
                    case NodeMeshGenerator.Kind.GeodeGlow:
                    case NodeMeshGenerator.Kind.CoreCluster:
                        Undo.RecordObject(m, "Upgrade crystal material");
                        AtLeast(m, MetallicId, 0.2f);
                        AtLeast(m, SmoothId, 0.9f);
                        if (m.HasProperty(EmissionId))
                        {
                            var e = m.GetColor(EmissionId);
                            if (e.maxColorComponent < 0.05f && m.HasProperty(BaseColorId))
                            {
                                var c = m.GetColor(BaseColorId);
                                m.SetColor(EmissionId, new Color(c.r, c.g, c.b) * (pair.Value == NodeMeshGenerator.Kind.CoreCluster || pair.Value == NodeMeshGenerator.Kind.GeodeGlow ? 2f : 0.9f));
                            }
                            m.EnableKeyword("_EMISSION");
                            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                        }
                        EditorUtility.SetDirty(m);
                        crystals++;
                        break;
                    case NodeMeshGenerator.Kind.MetalChunks:
                        Undo.RecordObject(m, "Upgrade metal material");
                        AtLeast(m, MetallicId, 0.85f);
                        AtLeast(m, SmoothId, 0.6f);
                        EditorUtility.SetDirty(m);
                        metals++;
                        break;
                    // rock materials are shared with the cave walls: left untouched
                }
            }
            log.AppendLine("Materials: " + crystals + " crystal (emissive, metallic 0.2+, smoothness 0.9+), " + metals + " ore metal (metallic 0.85+). Rock materials untouched.");
        }

        private static void AtLeast(Material m, int id, float v)
        {
            if (m.HasProperty(id) && m.GetFloat(id) < v) m.SetFloat(id, v);
        }

        // ---------- 5. verify ---------------------------------------------------------------------------------------
        private static void Verify(StringBuilder log)
        {
            int problems = 0;
            foreach (var path in MeshPaths())
            {
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (m == null || m.vertexCount == 0) { problems++; Debug.LogError("[GarMonkz] Empty node mesh: " + path); }
            }
            foreach (var prefabName in NodePrefabs)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + prefabName + ".prefab");
                if (go == null) continue;
                var f = go.GetComponentInChildren<NodeFormation>(true);
                bool crystal = go.GetComponentsInChildren<MeshFilter>(true).Any(x => x.sharedMesh != null && x.sharedMesh.name.Contains("Spire"));
                if (crystal && (f == null || f.GlowLight == null)) { problems++; Debug.LogError("[GarMonkz] " + prefabName + " has no glow light.", go); }
            }
            foreach (var d in UnityEngine.Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var box = d.GetComponent<BoxCollider>();
                float worldHeight = box.size.y * Mathf.Abs(d.transform.lossyScale.y);
                if (worldHeight + 0.01f < d.FloorDistance) { problems++; Debug.LogError("[GarMonkz] Dripstone column too short: " + d.name, d); }
            }
            log.AppendLine(problems == 0 ? "Verify: all node meshes, glow lights and dripstone columns OK." : "Verify: " + problems + " problem(s), see errors.");
            log.AppendLine("Console errors: " + ConsoleErrorCount());
        }

        private static void ClearConsole()
        {
            var t = Type.GetType("UnityEditor.LogEntries, UnityEditor");
            t?.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
        }

        private static int ConsoleErrorCount()
        {
            var t = Type.GetType("UnityEditor.LogEntries, UnityEditor");
            var m = t?.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public);
            if (m == null) return 0;
            var args = new object[] { 0, 0, 0 };
            m.Invoke(null, args);
            return (int)args[0];
        }
    }
}
