namespace GarMonkz.Events
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The big event crystal (Golden Meteor / Prismatic Rift Core). Its HP is shared over the network by the
    /// CaveEventDirector; pickaxe hits are forwarded to the CaveEventManager, which also pays out the drops.
    /// </summary>
    public class EventCrystalNode : MonoBehaviour, IMineable
    {
        [SerializeField] private CaveEventKind kind;
        [SerializeField] private GameObject visualRoot;
        [SerializeField] private Transform punchTarget;
        [SerializeField] private TMP_Text hpLabel;
        [SerializeField] private ParticleSystem[] loopSystems;
        [SerializeField] private ParticleSystem shatterBurst;
        [SerializeField] private Transform[] spinners;
        [SerializeField] private float spinSpeed = 40f;

        private Collider[] colliders;
        private Vector3 baseScale = Vector3.one;
        private float punch;

        public CaveEventKind Kind => kind;
        public bool IsVisible => visualRoot != null && visualRoot.activeSelf;

        private void Awake()
        {
            colliders = GetComponentsInChildren<Collider>(true);
            if (punchTarget != null) baseScale = punchTarget.localScale;
            SetVisible(false);
        }

        public void Show(Transform point)
        {
            transform.SetPositionAndRotation(point.position, point.rotation);
            SetVisible(true);
            foreach (var s in loopSystems) if (s != null) s.Play(true);
        }

        public void Hide(bool shattered)
        {
            if (shattered && shatterBurst != null && IsVisible)
            {
                shatterBurst.transform.position = punchTarget != null ? punchTarget.position : transform.position;
                shatterBurst.Emit(90);
            }
            foreach (var s in loopSystems) if (s != null) s.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            SetVisible(false);
        }

        public void SetHP(int hp, int max)
        {
            if (hpLabel != null) hpLabel.text = hp + " / " + max;
        }

        public void Punch()
        {
            punch = 1f;
            if (weakSpot == null) weakSpot = GetComponent<WeakSpotTarget>();
            if (weakSpot != null) weakSpot.NotifyHit();
        }

        private WeakSpotTarget weakSpot;

        bool IMineable.ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            return CaveEventManager.Instance != null && CaveEventManager.Instance.Hit(kind, damage, hitPoint);
        }

        private void SetVisible(bool visible)
        {
            if (visualRoot != null) visualRoot.SetActive(visible);
            if (colliders != null) foreach (var c in colliders) c.enabled = visible;
        }

        private void Update()
        {
            if (!IsVisible) return;
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 6f);
            if (punchTarget != null) punchTarget.localScale = baseScale * (1f + 0.06f * Mathf.Sin(punch * Mathf.PI));
            foreach (var s in spinners) if (s != null) s.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
            var player = GorillaLocomotion.Player.Instance;
            if (hpLabel != null && player != null)
            {
                var dir = hpLabel.transform.position - player.headCollider.transform.position;
                if (dir.sqrMagnitude > 0.001f) hpLabel.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
        }
    }
}
