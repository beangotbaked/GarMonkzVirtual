using GarMonkz.Cosmetics;
using GarMonkz.Shop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Panel hand lasers (scene object) + a mirror in the Workshop facing the Tech Shop. Run Build(), then Save().
public static class BuildPanelLaser
{
    public static string Build()
    {
        var old = GameObject.Find("Panel Hand Lasers"); if (old != null) Object.DestroyImmediate(old);
        var go = new GameObject("Panel Hand Lasers");
        var laser = go.AddComponent<PanelHandLaser>();
        var so = new SerializedObject(laser);
        so.FindProperty("laserMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Wildlife/Critter Glow Trail.mat");
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---- Workshop mirror: copy of the Outpost mirror on the Workshop's north wall, facing the Tech Shop
        var room = GameObject.Find("Cave Map/Workshop Room").transform;
        var oldM = room.Find("Shop Mirror"); if (oldM != null) Object.DestroyImmediate(oldM.gameObject);
        var src = GameObject.Find("Cosmetics Outpost/Cosmetics Pavilion/Mirror");
        var logicSrc = src.GetComponentInChildren<MirrorSurface>().transform;
        var srcCenter = logicSrc.position - logicSrc.forward * 0.031f;
        var copy = Object.Instantiate(src, room); copy.name = "Shop Mirror";
        const float floorY = -0.88f;
        // free-standing dressing mirror ~2.5 m from the Tech Panel, turned toward where you stand to shop
        var shopFront = new Vector3(-0.4f, floorY, -6.4f);
        var target = new Vector3(1.6f, floorY + 1.55f, -3.9f);
        var face = new Vector3(shopFront.x - target.x, 0f, shopFront.z - target.z).normalized;
        var rot = Quaternion.FromToRotation(logicSrc.forward, face);
        foreach (Transform c in copy.transform)
            c.SetPositionAndRotation(target + rot * (c.position - srcCenter), rot * c.rotation);
        // wooden stand (legs + feet) and a solid body so nobody walks through it (Default layer = climbable)
        var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Hub Wood Beam.mat");
        var right = Vector3.Cross(Vector3.up, face);
        var look = Quaternion.LookRotation(face);
        foreach (var sx in new[] { -1f, 1f })
        {
            var leg = GameObject.CreatePrimitive(PrimitiveType.Cube); leg.name = "Stand Leg"; leg.transform.SetParent(copy.transform, false);
            leg.transform.SetPositionAndRotation(new Vector3(target.x, floorY + 0.2f, target.z) + right * sx * 0.92f - face * 0.05f, look); leg.transform.localScale = new Vector3(0.09f, 0.4f, 0.09f);
            leg.GetComponent<Renderer>().sharedMaterial = wood;
            var foot = GameObject.CreatePrimitive(PrimitiveType.Cube); foot.name = "Stand Foot"; foot.transform.SetParent(copy.transform, false);
            foot.transform.SetPositionAndRotation(new Vector3(target.x, floorY + 0.03f, target.z) + right * sx * 0.92f, look); foot.transform.localScale = new Vector3(0.14f, 0.06f, 0.6f);
            foot.GetComponent<Renderer>().sharedMaterial = wood;
        }
        var body = new GameObject("Mirror Body Collider"); body.transform.SetParent(copy.transform, false);
        body.transform.SetPositionAndRotation(new Vector3(target.x, floorY + 1.4f, target.z) - face * 0.03f, look);
        var bc = body.AddComponent<BoxCollider>(); bc.size = new Vector3(1.9f, 2.8f, 0.12f);
        var shop = GameObject.Find("Mining Shop/Upgrade Machine/Tech Panel").transform.position;
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(go.scene);
        var logic = copy.GetComponentInChildren<MirrorSurface>().transform;
        return $"Panel Hand Lasers added; Shop Mirror at {logic.position:0.00} facing {logic.forward:0.0}, {Vector3.Distance(logic.position, shop):0.0} m from the Tech Panel";
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
