namespace GarMonkz.KingOfTheHill
{
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Mini return portal inside the KOTH arena: step into it to teleport back to the Overworld hub (or the
    /// player's last known safe spawn). Built visually as a stone archway with a cyan swirl — distinct from
    /// the KOTH-themed main portal so it reads as "home" from across the arena.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KothReturnPortal : MonoBehaviour
    {
        private static readonly Color CyanAccent = new Color(0.25f, 0.85f, 1f);
        private static readonly Color Stone = new Color(0.35f, 0.37f, 0.44f);
        private static float nextUseTime;

        private Transform swirl;

        private void Awake()
        {
            // A tall, narrow archway.
            MakePrim(PrimitiveType.Cube, transform, new Vector3(-0.9f, 0.9f, 0f), Quaternion.identity,
                new Vector3(0.2f, 1.8f, 0.4f), Stone);
            MakePrim(PrimitiveType.Cube, transform, new Vector3( 0.9f, 0.9f, 0f), Quaternion.identity,
                new Vector3(0.2f, 1.8f, 0.4f), Stone);
            MakePrim(PrimitiveType.Cube, transform, new Vector3( 0.0f, 1.9f, 0f), Quaternion.identity,
                new Vector3(2.0f, 0.2f, 0.4f), Stone);

            // Swirl disc.
            var swirlGo = MakePrim(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.9f, 0f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(1.5f, 0.1f, 1.5f), CyanAccent);
            MakeEmissive(swirlGo, CyanAccent, 1.8f);
            swirl = swirlGo.transform;

            // Floating label.
            var lbl = new GameObject("Label");
            lbl.transform.SetParent(transform, false);
            lbl.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var tm = lbl.AddComponent<TextMesh>();
            tm.text = "↩ RETURN TO OVERWORLD";
            tm.characterSize = 0.07f;
            tm.fontSize = 72;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = CyanAccent;

            var box = GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2.0f, 2.0f, 1.0f);
            box.center = new Vector3(0f, 1.0f, 0f);
        }

        private void Update()
        {
            if (swirl != null) swirl.Rotate(0f, 0f, 180f * Time.deltaTime, Space.Self);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (Time.time < nextUseTime) return;
            nextUseTime = Time.time + 2.0f;

            // Teleport to a safe overworld point. Prefer PlayerHealth's respawnPoint; failing that, world origin.
            var health = PlayerHealth.Local;
            if (health != null && !health.IsDead)
            {
                var respawn = ResolveRespawnTransform(health);
                var target = respawn != null ? respawn.position : Vector3.up * 1.5f;
                health.TeleportTo(target);
                MiningFeedback.Play(MiningSound.Whoosh, target, 0.85f);
                MiningFeedback.Play(MiningSound.Chime, target, 0.5f);
                MiningFeedback.HapticBoth(0.5f, 0.2f);
            }
        }

        private static Transform ResolveRespawnTransform(PlayerHealth health)
        {
            var f = typeof(PlayerHealth).GetField("respawnPoint",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return f != null ? f.GetValue(health) as Transform : null;
        }

        private static GameObject MakePrim(PrimitiveType type, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     color);
                mat.color = color; r.sharedMaterial = mat;
            }
            return go;
        }

        private static void MakeEmissive(GameObject go, Color color, float strength)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            var mat = r.sharedMaterial;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * strength);
            mat.EnableKeyword("_EMISSION");
        }
    }
}
