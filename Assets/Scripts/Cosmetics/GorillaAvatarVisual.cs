namespace GarMonkz.Cosmetics
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Stylized low-poly gorilla body posed from three tracked points (head + two hands): the head follows the head,
    /// the barrel torso hangs below it (yaw only), and each arm is a two-bone chain (upper arm + forearm) solved from the
    /// shoulder to the hand with the elbow bending out and down. Also applies the fur colour (MaterialPropertyBlock on
    /// the fur renderers), shows one hat, and billboards a name tag. Used by the networked avatar (remote players) and
    /// the local first-person avatar (mirror only, except the hands).
    /// </summary>
    public class GorillaAvatarVisual : MonoBehaviour
    {
        [Header("Tracked sources")]
        public Transform headSource;
        public Transform leftHandSource;
        public Transform rightHandSource;
        [Tooltip("Optional: rotation for the hands (e.g. the controllers when the position comes from hand followers).")]
        public Transform leftRotationSource;
        public Transform rightRotationSource;

        [Header("Parts")]
        public Transform head;
        public Transform torso;
        public Transform upperArmL, foreArmL, handL;
        public Transform upperArmR, foreArmR, handR;
        public GameObject[] hats = new GameObject[6];
        public TMP_Text nameTag;
        public Renderer[] furRenderers;
        public Renderer[] handRenderers;

        [Header("Proportions (m)")]
        public float neckDrop = 0.34f;
        public float shoulderWidth = 0.21f;
        public float shoulderUp = 0.13f;
        public float upperArmLength = 0.3f;
        public float foreArmLength = 0.33f;
        public float nameTagHeight = 0.42f;

        [Header("Smart body offset (pitch compensation)")]
        [Tooltip("Smoothing on the pitch-driven body offset. Higher = snappier. 0 = unfiltered.")]
        [Range(0f, 30f)] public float pitchResponse = 14f;
        [Tooltip("Metres the torso shifts straight back when the player looks fully up (clear the upward sightline).")]
        [Range(0f, 0.5f)] public float lookUpBackShift = 0.14f;
        [Tooltip("Metres the torso drops extra when the player looks fully up (keeps the chest below the chin line).")]
        [Range(0f, 0.3f)] public float lookUpDownShift = 0.09f;
        [Tooltip("Metres the torso shifts straight back when the player looks fully down (unblocks the ground view).")]
        [Range(0f, 0.5f)] public float lookDownBackShift = 0.22f;
        [Tooltip("Degrees the torso tilts backward when the player looks fully down (chest away from the camera's down view).")]
        [Range(0f, 45f)] public float lookDownTiltDeg = 18f;
        [Tooltip("Degrees the torso tilts backward when the player looks fully up (keeps belly out of the straight-up view).")]
        [Range(0f, 30f)] public float lookUpTiltDeg = 10f;

        public bool showNameTag = true;

        // ---- Shoulder pet ----
        private Transform shoulderPetMount;
        private ShoulderPetBehaviour petBehaviour;

        /// <summary>
        /// Layer applied to all shoulder-pet renderers. Set by <see cref="LocalGorillaAvatar"/> before
        /// the first SetPet call so the local-avatar pet stays on the LocalAvatar layer (mirror-only).
        /// </summary>
        public int shoulderPetLayer = 0;

        /// <summary>Current smoothed pitch (sine of the pitch angle), -1 looking straight down, +1 straight up.</summary>
        private float smoothedPitchSin;

        private MaterialPropertyBlock block;
        private Color appliedFur = new Color(-1, -1, -1, -1);
        private int appliedHat = -1;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public Color Fur => appliedFur;
        public int Hat => appliedHat;

        private void Awake()
        {
            var mountGo = new GameObject("ShoulderPetMount");
            mountGo.transform.SetParent(transform, false);
            shoulderPetMount = mountGo.transform;
            petBehaviour = mountGo.AddComponent<ShoulderPetBehaviour>();
            mountGo.SetActive(false); // inactive until a pet is equipped
        }

        public void SetPet(int id)
        {
            if (petBehaviour == null) return;
            petBehaviour.targetLayer = shoulderPetLayer;
            petBehaviour.SetPet(id);
        }

        /// <summary>Marks the pet as owner-driven (authoritative local simulation) vs remote-apply.</summary>
        public void SetPetOwnerDriven(bool owner)
        {
            if (petBehaviour != null) petBehaviour.isOwnerDriven = owner;
        }

        /// <summary>Non-owner clients call this every frame with the replicated pet state/pose.</summary>
        public void ApplyPetNetworkState(ShoulderPetBehaviour.PetState state, Vector3 pos, Quaternion rot, bool dizzy)
        {
            if (petBehaviour != null) petBehaviour.ApplyNetworkState(state, pos, rot, dizzy);
        }

        public void SetFur(Color c)
        {
            if (c == appliedFur) return;
            appliedFur = c;
            if (block == null) block = new MaterialPropertyBlock();
            block.SetColor(BaseColor, c);
            if (furRenderers != null) foreach (var r in furRenderers) if (r != null) r.SetPropertyBlock(block);
        }

        public void SetHat(int index)
        {
            if (index == appliedHat) return;
            appliedHat = index;
            for (int i = 0; i < hats.Length; i++) if (hats[i] != null) hats[i].SetActive(i == index);
        }

        public void SetName(string playerName)
        {
            if (nameTag != null && nameTag.text != playerName) nameTag.text = playerName;
        }

        private void LateUpdate()
        {
            if (headSource == null) return;
            var hp = headSource.position; var hr = headSource.rotation;
            head.SetPositionAndRotation(hp, hr);

            // Head forward on the XZ plane drives the torso's yaw — the avatar never pitches with the chin.
            var headFwd = hr * Vector3.forward;
            var fwd = headFwd; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = hr * Vector3.up * -1f; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            var body = Quaternion.LookRotation(fwd.normalized, Vector3.up);

            // Pitch from the raw camera forward's vertical component: +1 looking up, -1 looking down, 0 level.
            float pitchSin = Mathf.Clamp(headFwd.y, -1f, 1f);
            float t = pitchResponse > 0f ? 1f - Mathf.Exp(-pitchResponse * Mathf.Max(Time.deltaTime, 1e-4f)) : 1f;
            smoothedPitchSin = Mathf.Lerp(smoothedPitchSin, pitchSin, t);

            // Convert the smoothed pitch into back-shift / down-shift / tilt-back deltas. The two halves of the
            // range use their own gains: looking up and looking down block the camera differently, so each gets
            // its own tuning (and never fights the other direction).
            float up = Mathf.Clamp01(smoothedPitchSin);          // 0..1 while looking up
            float down = Mathf.Clamp01(-smoothedPitchSin);        // 0..1 while looking down
            float backShift = up * lookUpBackShift + down * lookDownBackShift;
            float downShift = up * lookUpDownShift; // only looking up pushes the torso a little lower
            float tiltDeg  = up * -lookUpTiltDeg + down * lookDownTiltDeg; // positive = tilt backward (chest away from camera)

            var torsoPos = hp
                - Vector3.up * (neckDrop + downShift)
                - body * Vector3.forward * (0.07f + backShift);
            // Tilt the torso around its own right axis — a positive X rotation leans the chest backward relative to the facing.
            var torsoRot = body * Quaternion.Euler(tiltDeg, 0f, 0f);
            torso.SetPositionAndRotation(torsoPos, torsoRot);

            PoseArm(+1, torsoPos, body, rightHandSource, rightRotationSource, upperArmR, foreArmR, handR);
            PoseArm(-1, torsoPos, body, leftHandSource, leftRotationSource, upperArmL, foreArmL, handL);

            // Position the shoulder-pet mount at the right shoulder — slightly outside and above,
            // facing forward with the body so the pet rides cleanly without blocking peripheral vision.
            if (shoulderPetMount != null)
            {
                var petPos = torsoPos + body * new Vector3(shoulderWidth * 1.2f, shoulderUp + 0.09f, 0.03f);
                shoulderPetMount.SetPositionAndRotation(petPos, body);
            }

            if (nameTag != null)
            {
                bool show = showNameTag && !string.IsNullOrEmpty(nameTag.text);
                if (nameTag.enabled != show) nameTag.enabled = show;
                if (show)
                {
                    nameTag.transform.position = hp + Vector3.up * nameTagHeight;
                    var cam = Camera.main;
                    if (cam != null) nameTag.transform.rotation = Quaternion.LookRotation(nameTag.transform.position - cam.transform.position, Vector3.up);
                }
            }
        }

        private void PoseArm(int side, Vector3 torsoPos, Quaternion body, Transform src, Transform rotSrc, Transform upper, Transform fore, Transform hand)
        {
            if (src == null || upper == null) return;
            var shoulder = torsoPos + body * new Vector3(side * shoulderWidth, shoulderUp, 0f);
            var target = src.position;
            hand.SetPositionAndRotation(target, (rotSrc != null ? rotSrc : src).rotation);

            var d = target - shoulder; float dist = Mathf.Max(0.001f, d.magnitude); var dir = d / dist;
            float l1 = upperArmLength, l2 = foreArmLength;
            Vector3 elbow;
            if (dist >= l1 + l2 - 0.001f) { float k = dist / (l1 + l2); l1 *= k; l2 *= k; elbow = shoulder + dir * l1; }
            else
            {
                float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
                float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
                var pole = body * new Vector3(side * 0.8f, -0.55f, -0.35f);
                var p = pole - dir * Vector3.Dot(pole, dir);
                if (p.sqrMagnitude < 1e-5f) p = body * Vector3.down;
                elbow = shoulder + dir * a + p.normalized * h;
            }
            Segment(upper, shoulder, elbow);
            Segment(fore, elbow, target);
        }

        /// <summary>Segment meshes run along local +Y from 0 to 1; stretch them from a to b.</summary>
        private static void Segment(Transform t, Vector3 a, Vector3 b)
        {
            var v = b - a; float len = v.magnitude;
            t.SetPositionAndRotation(a, len > 1e-4f ? Quaternion.FromToRotation(Vector3.up, v / len) : Quaternion.identity);
            t.localScale = new Vector3(1f, Mathf.Max(0.01f, len), 1f);
        }
    }
}
