namespace GarMonkz.Shop
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Companion mining drone that follows the player once bought. While you swing / move fast it trails behind your
    /// shoulder, out of the way; when you slow down or hold a chunk it glides forward into a clear hover spot beside and
    /// slightly in front of your shoulder (on the side of the hand holding the chunk), always turned to face you.
    /// Hold a chunk close to it and the chunk shrinks; let go while it's shrunk and the drone sucks it into its storage
    /// (capacity shown by a green/red status ring and an "n / 10" screen). The red arrow button on its front (facing
    /// you, within arm's reach) sends it to the Hub's SellStation to cash in everything, then it flies back.
    /// Storage is saved in PlayerPrefs.
    /// </summary>
    public class CompanionDrone : MonoBehaviour
    {
        public enum DroneState { Inactive, Following, FlyingToSell, Dumping, Returning }

        private const string KeyPrefix = "GarMonkz.Drone.Stored.";

        public static CompanionDrone Instance { get; private set; }

        [SerializeField] private int capacity = 10;

        [Header("Follow")]
        [Tooltip("Easy-reach hover spot relative to the head (yaw only; right, up, forward) when slow / holding a chunk.")]
        [SerializeField] private Vector3 presentOffset = new Vector3(0.3f, -0.22f, 0.3f);
        [Tooltip("Out-of-the-way spot behind the shoulder while swinging / moving fast.")]
        [SerializeField] private Vector3 trailOffset = new Vector3(0.42f, 0.02f, -0.45f);
        [Tooltip("Extra distance it hangs back along your motion at full speed.")]
        [SerializeField] private float trailLag = 0.3f;
        [Tooltip("Below this speed (m/s) it comes forward; above fastSpeed it fully trails.")]
        [SerializeField] private float slowSpeed = 1.2f;
        [SerializeField] private float fastSpeed = 3.2f;
        [SerializeField] private float presentSmoothTime = 0.18f;
        [SerializeField] private float trailSmoothTime = 0.32f;
        [SerializeField] private float bobAmplitude = 0.02f;
        [SerializeField] private float bobSpeed = 2.2f;
        [Tooltip("Ignore the deposit button this long after swallowing a chunk (the hand is still moving in).")]
        [SerializeField] private float buttonGraceSeconds = 0.8f;

        [Header("Collecting")]
        [Tooltip("Held chunks closer than this to the drone start shrinking.")]
        [SerializeField] private float shrinkRadius = 0.4f;
        [SerializeField] private float shrinkScale = 0.35f;
        [SerializeField] private float shrinkSpeed = 5f;
        [SerializeField] private float suckSeconds = 0.25f;

        [Header("Deposit")]
        [SerializeField] private SellStation sellStation;
        [SerializeField] private float minFlightSpeed = 4f;
        [Tooltip("Flights are sped up so a trip never takes longer than this.")]
        [SerializeField] private float maxFlightSeconds = 5f;
        [SerializeField] private float dumpSeconds = 1f;

        [Header("Parts")]
        [SerializeField] private GameObject visualRoot;
        [SerializeField] private Renderer statusRing;
        [SerializeField] private Light statusLight;
        [SerializeField] private TMP_Text counterText;
        [SerializeField] private Transform[] rotors;
        [SerializeField] private ParticleSystem dumpBurst;
        [SerializeField] private Color availableColor = new Color(0.2f, 1f, 0.35f);
        [SerializeField] private Color fullColor = new Color(1f, 0.15f, 0.12f);

        private readonly Dictionary<OreChunk, Vector3> shrinking = new Dictionary<OreChunk, Vector3>(); // chunk -> original world scale
        private readonly List<OreChunk> scratch = new List<OreChunk>();
        private int[] stored;
        private readonly int[] storedByZone = new int[6];
        private const string KeyZonePrefix = "GarMonkz.Drone.StoredZone.";
        private Vector3 followVelocity;
        private Vector3 lastHead;
        private bool haveLastHead;
        private Vector3 headVelocity;
        private float present01 = 1f;
        private float side = 1f;
        private float lastSuckTime = float.NegativeInfinity;
        private float flightSpeed;
        private MaterialPropertyBlock block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public DroneState State { get; private set; } = DroneState.Inactive;
        public int Capacity => capacity;
        public int StoredCount { get { int n = 0; foreach (var s in stored) n += s; return n; } }
        public bool IsFull => StoredCount >= capacity;
        public int LastDepositEarned { get; private set; }
        /// <summary>Hovering by the player and accepting chunks.</summary>
        public bool IsCollecting => State == DroneState.Following;
        /// <summary>This chunk is being shrunk toward the drone right now.</summary>
        public bool IsShrinking(OreChunk chunk) => chunk != null && shrinking.ContainsKey(chunk);
        /// <summary>0 = trailing behind, 1 = forward at the easy-reach spot.</summary>
        public float Present01 => present01;

        /// <summary>Visual tier / skin level. Owning client sets this when upgrading the drone;
        /// read by <see cref="GarMonkz.Networking.NetworkedCompanionDrone"/> to replicate the skin
        /// so every player sees the same body/rotor finish on your drone.</summary>
        public int SkinTier { get; set; } = 1;

        /// <summary>True when the drone is pulling / shrinking a chunk — remote clients render the collector beam while this is on.</summary>
        public bool CollectorBeamActive => shrinking.Count > 0;

        /// <summary>Type of the chunk currently being pulled in (or -1). Lets remote drones show a tiny preview chunk mid-collect.</summary>
        public int PreviewCarriedChunkType
        {
            get
            {
                foreach (var k in shrinking.Keys) if (k != null && !k.IsConsumed) return (int)k.Type;
                return -1;
            }
        }

        private void Awake()
        {
            Instance = this;
            stored = new int[ChunkInfo.Count];
            for (int i = 0; i < stored.Length; i++) stored[i] = PlayerPrefs.GetInt(KeyPrefix + (ChunkType)i, 0);
            for (int z = 0; z < storedByZone.Length; z++) storedByZone[z] = PlayerPrefs.GetInt(KeyZonePrefix + (z + 1), 0);
            block = new MaterialPropertyBlock();
            if (visualRoot != null) visualRoot.SetActive(false);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            var econ = PlayerEconomyManager.Instance;
            if (econ != null && econ.HasDrone) Activate(FollowTarget(), silent: true);
            Refresh();
        }

        /// <summary>Boots the drone (from the Drone Core) at a position; it then flies to the player's shoulder.</summary>
        public void Activate(Vector3 from, bool silent = false)
        {
            if (State != DroneState.Inactive) { Recall(from, silent); return; }
            transform.position = from;
            if (visualRoot != null) visualRoot.SetActive(true);
            State = DroneState.Following;
            Refresh();
            if (!silent)
            {
                MiningFeedback.Play(MiningSound.Upgrade, from, 0.9f);
                FloatingPopup.Show("Mining Drone online!", from + Vector3.up * 0.3f, new Color(0.5f, 1f, 0.8f), 0.07f, 1.6f);
            }
        }

        /// <summary>
        /// A replacement Drone Core booted while the drone is already running (e.g. it got stuck somewhere): the drone
        /// reappears at the core and flies back to the player. Stored chunks are kept.
        /// </summary>
        public void Recall(Vector3 from, bool silent = false)
        {
            if (State == DroneState.Inactive) { Activate(from, silent); return; }
            if (State == DroneState.FlyingToSell || State == DroneState.Dumping || State == DroneState.Returning) StopAllCoroutines(); // abort the sell trip
            transform.position = from;
            followVelocity = Vector3.zero;
            if (visualRoot != null) visualRoot.SetActive(true);
            State = DroneState.Following;
            Refresh();
            if (!silent)
            {
                MiningFeedback.Play(MiningSound.Upgrade, from, 0.7f);
                FloatingPopup.Show("Drone recalled!", from + Vector3.up * 0.3f, new Color(0.5f, 1f, 0.8f), 0.07f, 1.4f);
            }
        }

        private void Update()
        {
            if (State == DroneState.Inactive) return;
            foreach (var r in rotors) if (r != null) r.Rotate(0f, 1440f * Time.deltaTime, 0f, Space.Self);

            switch (State)
            {
                case DroneState.Following:
                    UpdateFollowMode();
                    transform.position = Vector3.SmoothDamp(transform.position, FollowTarget(), ref followVelocity, Mathf.Lerp(trailSmoothTime, presentSmoothTime, present01));
                    FacePlayer();
                    HandleChunks();
                    break;
                case DroneState.FlyingToSell:
                    if (FlyTowards(SellPoint())) StartCoroutine(Dump());
                    break;
                case DroneState.Returning:
                    if (FlyTowards(FollowTarget())) { State = DroneState.Following; followVelocity = Vector3.zero; }
                    break;
            }
        }

        // ---------- collecting ----------
        private void HandleChunks()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;

            foreach (var follower in new[] { player.leftHandFollower, player.rightHandFollower })
            {
                var hand = follower != null ? follower.GetComponent<GorillaHand>() : null;
                var chunk = hand != null ? hand.HeldChunk : null;
                if (chunk == null || shrinking.ContainsKey(chunk) || IsFull) continue;
                float toDrone = Vector3.Distance(chunk.transform.position, transform.position);
                if (toDrone >= shrinkRadius) continue;
                // the backpack takes it instead if it's already loading it or the chunk is nearer to the bag's opening
                var bag = BackpackInventory.Local;
                if (bag != null && (bag.IsLoading(chunk) || (bag.CanLoad && Vector3.Distance(chunk.transform.position, bag.MouthPosition) < toDrone))) continue;
                shrinking[chunk] = chunk.BaseWorldScale;
            }

            scratch.Clear();
            scratch.AddRange(shrinking.Keys);
            foreach (var chunk in scratch)
            {
                if (chunk == null || chunk.IsConsumed) { shrinking.Remove(chunk); continue; }
                var original = shrinking[chunk];
                float dist = Vector3.Distance(chunk.transform.position, transform.position);
                float current = chunk.transform.lossyScale.x / Mathf.Max(0.0001f, original.x);

                if (chunk.IsHeld)
                {
                    bool near = dist < shrinkRadius && !IsFull;
                    float target = near ? shrinkScale : 1f;
                    SetWorldScale(chunk.transform, original * Mathf.MoveTowards(current, target, shrinkSpeed * Time.deltaTime));
                    if (!near && Mathf.Approximately(current, 1f)) shrinking.Remove(chunk);
                }
                else if (current < 0.6f && dist < shrinkRadius * 1.6f && !IsFull)
                {
                    shrinking.Remove(chunk);
                    StartCoroutine(SuckIn(chunk));
                }
                else
                {
                    SetWorldScale(chunk.transform, original);
                    shrinking.Remove(chunk);
                }
            }
        }

        private IEnumerator SuckIn(OreChunk chunk)
        {
            lastSuckTime = Time.time;
            chunk.BeginAbsorb();
            var start = chunk.transform.position;
            var startScale = chunk.transform.localScale;
            for (float t = 0f; t < suckSeconds && chunk != null; t += Time.deltaTime)
            {
                float k = t / suckSeconds;
                chunk.transform.position = Vector3.Lerp(start, transform.position, k * k);
                chunk.transform.localScale = startScale * (1f - k);
                yield return null;
            }
            if (chunk == null) yield break;
            stored[(int)chunk.Type]++;
            if (chunk.HarvestZone >= 1 && chunk.HarvestZone <= storedByZone.Length)
                storedByZone[chunk.HarvestZone - 1]++;
            chunk.Consume();
            Save();
            Refresh();
            MiningFeedback.Play(MiningSound.Pop, transform.position, 0.7f);
            MiningFeedback.HapticBoth(0.3f, 0.05f);
            if (IsFull) FloatingPopup.Show("Drone full!", transform.position + Vector3.up * 0.2f, fullColor, 0.05f, 1.2f);
        }

        // ---------- deposit ----------
        /// <summary>Wired to the red arrow button on the drone.</summary>
        public void StartDeposit()
        {
            if (State != DroneState.Following) return;
            if (Time.time - lastSuckTime < buttonGraceSeconds) return; // the hand that just dropped a chunk in brushed it
            if (StoredCount == 0)
            {
                FloatingPopup.Show("Drone is empty", transform.position + Vector3.up * 0.2f, new Color(1f, 0.8f, 0.4f), 0.05f, 1.2f);
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
                return;
            }
            if (sellStation == null) return;

            foreach (var kv in shrinking) if (kv.Key != null) SetWorldScale(kv.Key.transform, kv.Value);
            shrinking.Clear();
            flightSpeed = Mathf.Max(minFlightSpeed, Vector3.Distance(transform.position, SellPoint()) / maxFlightSeconds);
            State = DroneState.FlyingToSell;
            MiningFeedback.Play(MiningSound.Whoosh, transform.position, 0.7f);
        }

        private IEnumerator Dump()
        {
            State = DroneState.Dumping;
            var econ = PlayerEconomyManager.Instance;
            LastDepositEarned = econ != null ? econ.SellCounts(stored) : 0;
            // Hand per-zone counts off to the sold-ore tracker (Kraken-Key quota).
            if (SoldOreTracker.Instance != null)
            {
                for (int z = 0; z < storedByZone.Length; z++)
                    if (storedByZone[z] > 0) SoldOreTracker.Instance.RegisterSold(z + 1, storedByZone[z]);
            }
            System.Array.Clear(stored, 0, stored.Length);
            System.Array.Clear(storedByZone, 0, storedByZone.Length);
            Save();
            Refresh();
            if (dumpBurst != null) dumpBurst.Emit(40);
            MiningFeedback.Play(MiningSound.Cash, transform.position, 1f);
            sellStation.ShowExternalSale(LastDepositEarned);
            FloatingPopup.Show("+$" + LastDepositEarned, transform.position + Vector3.up * 0.3f, new Color(0.5f, 1f, 0.3f), 0.08f, 1.5f);
            yield return new WaitForSeconds(dumpSeconds);
            flightSpeed = Mathf.Max(minFlightSpeed, Vector3.Distance(transform.position, FollowTarget()) / maxFlightSeconds);
            State = DroneState.Returning;
        }

        // ---------- helpers ----------
        /// <summary>Speed + held chunks decide between trailing behind and the easy-reach spot (and which shoulder).</summary>
        private void UpdateFollowMode()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            var head = player.headCollider.transform.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var v = haveLastHead ? (head - lastHead) / dt : Vector3.zero;
            if (v.sqrMagnitude > 400f) v = Vector3.zero;                         // teleport / respawn: ignore
            headVelocity = Vector3.Lerp(headVelocity, v, 1f - Mathf.Exp(-8f * dt));
            lastHead = head; haveLastHead = true;

            var left = player.leftHandFollower != null ? player.leftHandFollower.GetComponent<GorillaHand>() : null;
            var right = player.rightHandFollower != null ? player.rightHandFollower.GetComponent<GorillaHand>() : null;
            bool leftHolds = left != null && left.HeldChunk != null, rightHolds = right != null && right.HeldChunk != null;
            bool holding = (leftHolds || rightHolds) && !IsFull;

            float speed = headVelocity.magnitude;
            float target = holding ? 1f : 1f - Mathf.InverseLerp(slowSpeed, fastSpeed, speed);
            // drop back quickly when you start swinging, come forward a bit more gently
            float rate = target < present01 ? 4f : 2.2f;
            present01 = Mathf.MoveTowards(present01, target, rate * dt);

            // the shoulder on the side of the hand holding a chunk (right by default)
            float wantSide = leftHolds && !rightHolds ? -1f : 1f;
            side = Mathf.MoveTowards(side, wantSide, 3f * dt);
        }

        private Vector3 FollowTarget()
        {
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (player == null) return transform.position;
            var head = player.headCollider.transform;
            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            var present = new Vector3(presentOffset.x * side, presentOffset.y, presentOffset.z);
            var trail = new Vector3(trailOffset.x * side, trailOffset.y, trailOffset.z);
            var offset = yaw * Vector3.Lerp(trail, present, Mathf.SmoothStep(0f, 1f, present01));
            var flatVel = Vector3.ProjectOnPlane(headVelocity, Vector3.up);
            var lag = flatVel.sqrMagnitude > 0.01f ? -flatVel.normalized * trailLag * (1f - present01) * Mathf.InverseLerp(slowSpeed, fastSpeed, flatVel.magnitude) : Vector3.zero;
            return head.position + offset + lag + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        }

        private Vector3 SellPoint() => sellStation.transform.position + Vector3.up * 0.95f;

        private bool FlyTowards(Vector3 target)
        {
            var to = target - transform.position;
            if (to.sqrMagnitude > 0.0004f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(to, Vector3.up).sqrMagnitude > 0.0001f ? Vector3.ProjectOnPlane(to, Vector3.up) : transform.forward), 8f * Time.deltaTime);
            transform.position = Vector3.MoveTowards(transform.position, target, flightSpeed * Time.deltaTime);
            return (transform.position - target).sqrMagnitude < 0.0025f;
        }

        /// <summary>Turns the drone's front (screen + red deposit button) toward the player's face.</summary>
        private void FacePlayer()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            var to = Vector3.ProjectOnPlane(player.headCollider.transform.position - transform.position, Vector3.up);
            if (to.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        private static void SetWorldScale(Transform t, Vector3 world)
        {
            var parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(world.x / parent.x, world.y / parent.y, world.z / parent.z);
        }

        private void Refresh()
        {
            var color = IsFull ? fullColor : availableColor;
            if (statusRing != null)
            {
                statusRing.GetPropertyBlock(block);
                block.SetColor(BaseColorId, color);
                block.SetColor(EmissionId, color * 2.5f);
                statusRing.SetPropertyBlock(block);
            }
            if (statusLight != null) statusLight.color = color;
            if (counterText != null)
            {
                counterText.text = StoredCount + " / " + capacity;
                counterText.color = color;
            }
        }

        private void Save()
        {
            for (int i = 0; i < stored.Length; i++) PlayerPrefs.SetInt(KeyPrefix + (ChunkType)i, stored[i]);
            for (int z = 0; z < storedByZone.Length; z++) PlayerPrefs.SetInt(KeyZonePrefix + (z + 1), storedByZone[z]);
            PlayerPrefs.Save();
        }
    }
}
