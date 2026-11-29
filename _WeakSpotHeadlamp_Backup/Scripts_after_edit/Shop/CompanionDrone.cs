namespace GarMonkz.Shop
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Companion mining drone that hovers beside the player's shoulder once bought. Hold a chunk close to it and the
    /// chunk shrinks; let go while it's shrunk and the drone sucks it into its storage (capacity shown by a
    /// green/red status ring and an "n / 10" screen). Pressing the red arrow button on its side sends it to the
    /// Hub's SellStation to cash in everything, then it flies back. Storage is saved in PlayerPrefs.
    /// </summary>
    public class CompanionDrone : MonoBehaviour
    {
        public enum DroneState { Inactive, Following, FlyingToSell, Dumping, Returning }

        private const string KeyPrefix = "GarMonkz.Drone.Stored.";

        public static CompanionDrone Instance { get; private set; }

        [SerializeField] private int capacity = 10;

        [Header("Follow")]
        [Tooltip("Hover spot relative to the head (yaw only): right, up, forward.")]
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.42f, -0.12f, -0.22f);
        [SerializeField] private float followSmoothTime = 0.25f;
        [SerializeField] private float bobAmplitude = 0.025f;
        [SerializeField] private float bobSpeed = 2.2f;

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
        private Vector3 followVelocity;
        private float flightSpeed;
        private MaterialPropertyBlock block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public DroneState State { get; private set; } = DroneState.Inactive;
        public int Capacity => capacity;
        public int StoredCount { get { int n = 0; foreach (var s in stored) n += s; return n; } }
        public bool IsFull => StoredCount >= capacity;
        public int LastDepositEarned { get; private set; }

        private void Awake()
        {
            Instance = this;
            stored = new int[ChunkInfo.Count];
            for (int i = 0; i < stored.Length; i++) stored[i] = PlayerPrefs.GetInt(KeyPrefix + (ChunkType)i, 0);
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
            if (State != DroneState.Inactive) return;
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

        private void Update()
        {
            if (State == DroneState.Inactive) return;
            foreach (var r in rotors) if (r != null) r.Rotate(0f, 1440f * Time.deltaTime, 0f, Space.Self);

            switch (State)
            {
                case DroneState.Following:
                    transform.position = Vector3.SmoothDamp(transform.position, FollowTarget(), ref followVelocity, followSmoothTime);
                    FacePlayerForward();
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
                if (Vector3.Distance(chunk.transform.position, transform.position) < shrinkRadius) shrinking[chunk] = chunk.transform.lossyScale;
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
            System.Array.Clear(stored, 0, stored.Length);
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
        private Vector3 FollowTarget()
        {
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (player == null) return transform.position;
            var head = player.headCollider.transform;
            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            return head.position + yaw * shoulderOffset + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        }

        private Vector3 SellPoint() => sellStation.transform.position + Vector3.up * 0.95f;

        private bool FlyTowards(Vector3 target)
        {
            var to = target - transform.position;
            if (to.sqrMagnitude > 0.0004f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(to, Vector3.up).sqrMagnitude > 0.0001f ? Vector3.ProjectOnPlane(to, Vector3.up) : transform.forward), 8f * Time.deltaTime);
            transform.position = Vector3.MoveTowards(transform.position, target, flightSpeed * Time.deltaTime);
            return (transform.position - target).sqrMagnitude < 0.0025f;
        }

        private void FacePlayerForward()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            var yaw = Quaternion.Euler(0f, player.headCollider.transform.eulerAngles.y, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, yaw, 6f * Time.deltaTime);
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
            PlayerPrefs.Save();
        }
    }
}
