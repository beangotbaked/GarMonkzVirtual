namespace GarMonkz.Mining
{
    using GarMonkz.Networking;
    using UnityEngine;

    /// <summary>
    /// Glowing exposed weak-point crystal on a stunned Kraken tentacle. Implements <see cref="IMineable"/>
    /// so any pickaxe hit routes damage to the <see cref="KrakenBossDirector"/> (or applies it locally
    /// in offline mode). Only live while <see cref="IsExposed"/> is true.
    /// </summary>
    public class KrakenWeakPoint : MonoBehaviour, IMineable
    {
        [SerializeField] private float baseDamageMultiplier = 6f;

        private KrakenTentacle owner;
        private Renderer rend;
        private Collider col;
        private Light coreLight;

        public bool IsExposed { get; private set; }

        public void BindOwner(KrakenTentacle tentacle) => owner = tentacle;

        private void Awake()
        {
            rend = GetComponent<Renderer>();
            col  = GetComponent<Collider>();
            coreLight = GetComponentInChildren<Light>();
            SetExposed(false);
        }

        public void SetExposed(bool exposed)
        {
            IsExposed = exposed;
            if (rend != null) rend.enabled = exposed;
            if (col  != null) col.enabled  = exposed;
            if (coreLight != null) coreLight.enabled = exposed;
        }

        bool IMineable.ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            if (!IsExposed || damage <= 0) return false;
            int boosted = Mathf.CeilToInt(damage * baseDamageMultiplier);

            var director = KrakenBossDirector.Instance;
            if (director != null && owner != null)
            {
                director.RPC_HitWeakPoint(owner.Index, boosted);
            }
            else if (owner != null && owner.Boss != null)
            {
                owner.Boss.LocalDamage(boosted);
            }

            MiningFeedback.Play(MiningSound.Crit, hitPoint, 1f);
            MiningFeedback.HapticBoth(0.8f, 0.14f);
            CaveGlowFX.Burst(hitPoint, new Color(1f, 0.55f, 0.95f), 32, 3f);

            // Weak-point stays for the rest of the stun window — the tentacle controls that timing.
            return true;
        }
    }
}
