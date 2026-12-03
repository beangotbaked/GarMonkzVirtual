namespace GarMonkz.Cosmetics
{
    using UnityEngine;

    /// <summary>
    /// The local player's own gorilla, driven straight from the Gorilla Rig (works online and offline). Its hands are
    /// on the normal layer so you see your gorilla hands in first person (they replace the rig's plain hand spheres);
    /// head, torso, arms and hat are on the "LocalAvatar" layer, which the VR camera does not draw but mirror cameras
    /// do - so you can see yourself in a mirror without your own head blocking your view. Fur colour and hat come
    /// straight from <see cref="CosmeticsSave"/>, so changes show instantly.
    /// </summary>
    [RequireComponent(typeof(GorillaAvatarVisual))]
    public class LocalGorillaAvatar : MonoBehaviour
    {
        public const string LayerName = "LocalAvatar";

        [SerializeField] private Renderer[] rigHandRenderers;

        private GorillaAvatarVisual visual;

        public static int Layer => LayerMask.NameToLayer(LayerName);

        private void Awake()
        {
            visual = GetComponent<GorillaAvatarVisual>();
            visual.showNameTag = false;
        }

        private void Start()
        {
            var p = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (p != null)
            {
                visual.headSource = p.headCollider.transform;
                visual.leftHandSource = p.leftHandFollower; visual.rightHandSource = p.rightHandFollower;
                visual.leftRotationSource = p.leftHandTransform; visual.rightRotationSource = p.rightHandTransform;
            }
            foreach (var r in rigHandRenderers) if (r != null) r.enabled = false;

            int layer = Layer;

            // Tell the visual what layer to apply to pet renderers before the first Apply() builds them.
            if (layer >= 0) visual.shoulderPetLayer = layer;

            // This is the LOCAL player's own avatar — its pet is the authoritative simulation that
            // NetworkGorillaAppearance publishes to everyone.
            visual.SetPetOwnerDriven(true);

            // Subscribe to changes and apply first (this builds the pet mesh if one is equipped).
            CosmeticsSave.Changed   += Apply;
            ShoulderPetSave.Changed += Apply;
            Apply();

            // After Apply(), sweep all child renderers for layer assignment (catches pet renderers too).
            if (layer >= 0)
            {
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    bool isHand = System.Array.IndexOf(visual.handRenderers, r) >= 0;
                    r.gameObject.layer = isHand ? 0 : layer;
                }
                var cam = Camera.main;
                if (cam != null) cam.cullingMask &= ~(1 << layer);
            }
        }

        private void OnDestroy()
        {
            CosmeticsSave.Changed   -= Apply;
            ShoulderPetSave.Changed -= Apply;
        }

        private void Apply()
        {
            visual.SetFur(CosmeticsSave.FurColor);
            visual.SetHat(CosmeticsSave.EquippedHat);
            visual.SetPet(ShoulderPetSave.EquippedPet);
        }
    }
}
