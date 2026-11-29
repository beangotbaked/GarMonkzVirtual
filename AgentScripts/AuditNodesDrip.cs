using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using GarMonkz.Survival; using GarMonkz.Mining;
public static class AuditNodesDrip
{
    public static string Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("scene: " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
        var nodes = Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine("OreNodes: " + nodes.Length);
        foreach (var g in nodes.GroupBy(n => { var p = PrefabUtility.GetCorrespondingObjectFromSource(n.gameObject); return p != null ? AssetDatabase.GetAssetPath(p) : "(no prefab) " + n.name; }))
        {
            var n = g.First();
            var f = n.GetComponentInChildren<NodeFormation>(true);
            int rends = n.GetComponentsInChildren<MeshRenderer>(true).Length;
            int tris = n.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => m.sharedMesh.triangles.Length / 3);
            var meshes = string.Join(",", n.GetComponentsInChildren<MeshFilter>(true).Select(m => m.sharedMesh ? m.sharedMesh.name : "null").Distinct().Take(6));
            sb.AppendLine($"  {g.Key} x{g.Count()} formation={(f != null)} light={(f != null && f.GlowLight != null)} glowLights={n.GetComponentsInChildren<CrystalGlowLight>(true).Length} rends={rends} tris={tris} meshes=[{meshes}] overrides={PrefabUtility.GetObjectOverrides(n.gameObject).Count + PrefabUtility.GetAddedGameObjects(n.gameObject).Count}");
        }
        var geodes = Object.FindObjectsByType<MegaGeode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine("MegaGeodes: " + geodes.Length);
        foreach (var gd in geodes) { var so = new SerializedObject(gd); var body = so.FindProperty("body").objectReferenceValue as GameObject; sb.AppendLine($"  {gd.name} z{gd.Zone} spires={(body != null && body.transform.Find("Infused Crystal Spires") != null)} coreLight={(so.FindProperty("coreLight").objectReferenceValue != null)}"); }

        var drips = Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine("Dripstones: " + drips.Length);
        foreach (var d in drips.OrderBy(x => x.name))
        {
            var bc = d.GetComponent<BoxCollider>();
            var so = new SerializedObject(d);
            float saved = so.FindProperty("floorDistance").floatValue;
            int mask = so.FindProperty("surfaceLayers").intValue;
            bool hit = Physics.Raycast(d.transform.position + Vector3.down * 0.05f, Vector3.down, out var fl, 200f, mask, QueryTriggerInteraction.Ignore);
            bool roof = Physics.Raycast(d.transform.position + Vector3.down * 0.3f, Vector3.up, out var rf, 1f, mask, QueryTriggerInteraction.Ignore);
            var p = PrefabUtility.GetCorrespondingObjectFromSource(d.gameObject);
            sb.AppendLine($"  {d.name} pos={d.transform.position:F1} active={d.gameObject.activeInHierarchy} saved={saved:F1} measured={(hit ? (d.transform.position.y - fl.point.y).ToString("F1") + " on " + fl.collider.name : "NONE")} box c={bc.center.y:F1} s={bc.size.y:F1} trig={bc.isTrigger} roofAbove={roof} mask={mask} layer={d.gameObject.layer} prefab={(p != null)} dmg={d.MinDamage}-{d.MaxDamage} zoneB={d.RoofBounds.center:F0}/{d.RoofBounds.size:F0}");
        }
        return sb.ToString();
    }
}
