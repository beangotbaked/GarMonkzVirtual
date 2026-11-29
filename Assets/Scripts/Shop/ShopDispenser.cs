namespace GarMonkz.Shop
{
    using System;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;
    using Object = UnityEngine.Object;

    /// <summary>
    /// The Tech Shop's gear chute. Everything bought (pickaxes, backpacks, headlamps, gadgets, dynamite, the drone core)
    /// appears inside the hopper at the top of the chute and tumbles down the slide into the catch tray, with a
    /// mechanical clunk and a light flash. Nothing is ever put straight onto the player.
    /// Drops are queued a moment apart so items don't spawn inside each other; an item that stops in the chute gets a
    /// nudge (and is set in the tray if it is still stuck), and lost items are returned to the tray.
    /// </summary>
    public class ShopDispenser : MonoBehaviour
    {
        /// <summary>The Tech Shop's chute (also where lost items are returned).</summary>
        public static ShopDispenser Instance { get; private set; }
        private static readonly List<ShopDispenser> all = new List<ShopDispenser>();

        [Tooltip("On for the Tech Shop's chute; off for other chutes (e.g. the Storage Locker's withdraw chute).")]
        [SerializeField] private bool isMainShopDispenser = true;

        [Tooltip("Holographic drop portal: items materialize floating at the spawn point (no chute to fall down).")]
        [SerializeField] private bool hoverAtSpawn;

        [Tooltip("Where items appear (inside the hopper at the top of the chute).")]
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Middle of the catch tray (items that get stuck or lost are put back here).")]
        [SerializeField] private Transform trayPoint;
        [SerializeField] private Light flashLight;
        [SerializeField] private float flashIntensity = 3f;
        [SerializeField] private float flashSeconds = 0.6f;

        [Header("Gear prefabs")]
        [SerializeField] private PickaxeItem pickaxePrefab;
        [SerializeField] private BackpackItem backpackPrefab;
        [SerializeField] private HeadlampItem headlampPrefab;

        [Header("Chute")]
        [Tooltip("World-space volume of the hopper + slide (not the tray).")]
        [SerializeField] private Bounds chuteBounds = new Bounds(Vector3.zero, Vector3.zero);
        [Tooltip("Down-slope direction of the slide (stuck items are nudged this way).")]
        [SerializeField] private Vector3 slideDirection = new Vector3(0f, -0.47f, -0.88f);
        [SerializeField] private float dropSpacing = 0.7f;
        [SerializeField] private float stuckSeconds = 1.0f;
        [SerializeField] private float maxChuteSeconds = 4f;

        private class Pending { public GameObject prefab; public Action<GameObject> setup; public Type kind; public int level; public Quaternion rest; }
        private class Tracked { public GameObject go; public Rigidbody body; public float spawned, still; }

        private readonly Queue<Pending> queue = new Queue<Pending>();
        private readonly List<Tracked> tracked = new List<Tracked>();
        private float flash;
        private float nextDrop;

        public Transform SpawnPoint => spawnPoint;
        public Transform TrayPoint => trayPoint;
        public int DispensedCount { get; private set; }
        public int Queued => queue.Count;

        private void Awake()
        {
            if (isMainShopDispenser) Instance = this;
            if (!all.Contains(this)) all.Add(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            all.Remove(this);
        }

        // ---------------- dispensing ----------------
        // Every item drops in a stable lying pose (plus a small wobble) so it slides cleanly instead of wedging.
        /// <summary>Queues a bought item (gadget, dynamite, drone core) to drop out of the chute.</summary>
        public void Dispense(GameObject prefab) => Dispense(prefab, null);

        /// <summary>Queues a gear item that the shop tracks by type + level while it is still in the queue.</summary>
        public void DispenseTyped(GameObject prefab, Type gearType, int level) => Enqueue(prefab, null, gearType, level, Quaternion.Euler(0f, UnityEngine.Random.Range(-25f, 25f), 0f));

        /// <summary>Queues an item, with a setup step run on the spawned copy (e.g. an ore chunk that must not despawn).</summary>
        public void Dispense(GameObject prefab, Action<GameObject> setup) => Enqueue(prefab, setup, null, 0, Quaternion.Euler(0f, UnityEngine.Random.Range(-25f, 25f), 0f));

        /// <summary>Pickaxe: lying flat, handle along the slide, head first (the spawn point's rotation).</summary>
        public void DispensePickaxe(int tier)
        {
            if (pickaxePrefab != null) Enqueue(pickaxePrefab.gameObject, g => g.GetComponent<PickaxeItem>().SetTier(tier), typeof(PickaxeItem), tier, spawnPoint.rotation);
        }

        /// <summary>Backpack: lying on its back, top toward the tray.</summary>
        public void DispenseBackpack(int level)
        {
            if (backpackPrefab != null) Enqueue(backpackPrefab.gameObject, g => g.GetComponent<BackpackItem>().SetLevel(level), typeof(BackpackItem), level, Quaternion.LookRotation(Vector3.down, -slideFlat));
        }

        /// <summary>Headlamp: flat, lamp facing down the slide.</summary>
        public void DispenseHeadlamp(int level)
        {
            if (headlampPrefab != null) Enqueue(headlampPrefab.gameObject, g => g.GetComponent<HeadlampItem>().SetLevel(level), typeof(HeadlampItem), level, Quaternion.LookRotation(slideFlat, Vector3.up));
        }

        private Vector3 slideFlat
        {
            get { var d = Vector3.ProjectOnPlane(slideDirection, Vector3.up); return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.back; }
        }

        /// <summary>
        /// True if gear of this kind/level still exists anywhere: in the world, in a hand, waiting in any chute's queue,
        /// or stored in the Storage Locker (so the shop never offers a free re-dispense of something you still have).
        /// </summary>
        public bool HasGear<T>(int level) where T : GearItem
        {
            foreach (var d in all)
                foreach (var p in d.queue)
                    if (p.kind == typeof(T) && p.level == level) return true;
            if (GearItem.Exists<T>(level)) return true;
            return StorageLocker.Instance != null && StorageLocker.Instance.HasGear(typeof(T), level);
        }

        /// <summary>A bag taken off the back drops as a physical item (not through the chute).</summary>
        public void DropLooseBackpack(int level, Vector3 position, Vector3 velocity)
        {
            if (backpackPrefab != null) SpawnAt(backpackPrefab.gameObject, g => g.GetComponent<BackpackItem>().SetLevel(level), position, velocity);
        }

        public void DropLooseHeadlamp(int level, Vector3 position, Vector3 velocity)
        {
            if (headlampPrefab != null) SpawnAt(headlampPrefab.gameObject, g => g.GetComponent<HeadlampItem>().SetLevel(level), position, velocity);
        }

        /// <summary>Puts a lost / stuck item back in the catch tray.</summary>
        public void ReturnToTray(GameObject item)
        {
            if (item == null || trayPoint == null) return;
            var rb = item.GetComponent<Rigidbody>();
            var p = trayPoint.position + Vector3.up * 0.15f + new Vector3(UnityEngine.Random.Range(-0.15f, 0.15f), 0f, UnityEngine.Random.Range(-0.08f, 0.08f));
            item.transform.position = p;
            if (rb != null) { rb.position = p; if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } }
            MiningFeedback.Play(MiningSound.Clunk, p, 0.5f);
            flash = Mathf.Max(flash, 0.6f);
        }

        /// <summary>Clunk + light flash without dispensing anything.</summary>
        public void Flash()
        {
            MiningFeedback.Play(MiningSound.Clunk, spawnPoint != null ? spawnPoint.position : transform.position, 0.7f);
            flash = 1f;
        }

        private void Enqueue(GameObject prefab, Action<GameObject> setup, Type kind, int level, Quaternion rest)
        {
            if (prefab == null || spawnPoint == null) return;
            queue.Enqueue(new Pending { prefab = prefab, setup = setup, kind = kind, level = level, rest = rest });
        }

        private GameObject Drop(Pending p)
        {
            var wobble = Quaternion.Euler(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(-8f, 8f), UnityEngine.Random.Range(-6f, 6f));
            var item = SpawnAt(p.prefab, p.setup, spawnPoint.position, Vector3.down * 0.4f, wobble * p.rest);
            // centre the item's solid colliders on the spawn point so long items (pickaxes) start fully inside the
            // hopper instead of overlapping a wall (bounds are only valid after a transform sync on the spawn frame)
            Physics.SyncTransforms();
            Bounds? solid = null;
            foreach (var c in item.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger) continue;
                if (solid == null) solid = c.bounds; else { var b = solid.Value; b.Encapsulate(c.bounds); solid = b; }
            }
            if (solid != null)
            {
                item.transform.position += spawnPoint.position - solid.Value.center;
                var rb0 = item.GetComponent<Rigidbody>();
                if (rb0 != null) rb0.position = item.transform.position;
                Physics.SyncTransforms();
            }
            flash = 1f;
            DispensedCount++;
            var rb = item.GetComponent<Rigidbody>();
            if (hoverAtSpawn)
            {
                // holographic portal: shimmer in and float there, ready to grab
                if (rb != null && !rb.isKinematic) rb.linearVelocity = Vector3.zero;
                PortalHover.Add(item, 30f);
                MiningFeedback.Play(MiningSound.Whoosh, spawnPoint.position, 0.6f, 1.4f);
                MiningFeedback.Play(MiningSound.Chime, spawnPoint.position, 0.45f, 1.5f);
                CaveGlowFX.Burst(spawnPoint.position, new Color(0.35f, 0.95f, 1f), 18, 0f);
                return item;
            }
            MiningFeedback.Play(MiningSound.Clunk, spawnPoint.position, 0.9f);
            if (rb != null) tracked.Add(new Tracked { go = item, body = rb, spawned = Time.time });
            return item;
        }

        private GameObject SpawnAt(GameObject prefab, Action<GameObject> setup, Vector3 position, Vector3 velocity, Quaternion? rotation = null)
        {
            var item = Object.Instantiate(prefab, position, rotation ?? Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            item.AddComponent<DispensedItem>(); // legit: bought
            setup?.Invoke(item);
            var rb = item.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) rb.linearVelocity = velocity;
            return item;
        }

        // ---------------- per frame ----------------
        private void Update()
        {
            if (queue.Count > 0 && Time.time >= nextDrop)
            {
                Drop(queue.Dequeue());
                nextDrop = Time.time + dropSpacing;
            }

            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                var t = tracked[i];
                var grab = t.go != null ? t.go.GetComponent<HandGrabbable>() : null;
                if (t.go == null || (grab != null && grab.IsHeld) || t.body.isKinematic) { tracked.RemoveAt(i); continue; }
                var pos = t.body.position;
                if (chuteBounds.size == Vector3.zero || !chuteBounds.Contains(pos))
                {
                    if (Time.time - t.spawned > 0.5f) tracked.RemoveAt(i); // reached the tray
                    continue;
                }
                t.still = t.body.linearVelocity.magnitude < 0.08f ? t.still + Time.deltaTime : 0f;
                if (Time.time - t.spawned > maxChuteSeconds) { ReturnToTray(t.go); tracked.RemoveAt(i); continue; }
                if (t.still > stuckSeconds)
                {
                    // hop it up off whatever it's caught on and send it down the slide
                    t.still = 0f;
                    t.body.linearVelocity = slideDirection.normalized * 0.8f + Vector3.up * 0.6f;
                    t.body.angularVelocity = UnityEngine.Random.insideUnitSphere * 1.5f;
                }
            }

            if (flashLight == null) return;
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime / flashSeconds);
            flashLight.enabled = flash > 0.001f;
            flashLight.intensity = flashIntensity * flash;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 1f, 1f, 0.5f);
            Gizmos.DrawWireCube(chuteBounds.center, chuteBounds.size);
        }
    }
}
