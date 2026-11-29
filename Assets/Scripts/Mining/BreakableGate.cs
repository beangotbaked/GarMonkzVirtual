namespace GarMonkz.Mining
{
    using System.Collections;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// A tier-gated barrier (e.g. the Reinforced Crystal Barrier). Pickaxe hits only do damage when the player's
    /// PickaxeTier meets the requirement; weaker pickaxes bounce off with a "Pickaxe Too Weak!" popup.
    /// It's a per-player progression gate: each player breaks their own, and it stays open for them (saved in PlayerPrefs).
    /// </summary>
    public class BreakableGate : MonoBehaviour, IMineable
    {
        [SerializeField] private int maxHealth = 10;
        [SerializeField] private int requiredPickaxeTier = 2;

        [Header("Visuals")]
        [Tooltip("Transform that is scale-punched on each damaging hit.")]
        [SerializeField] private Transform visual;
        [SerializeField] private float punchAmount = 0.04f;
        [SerializeField] private float punchDuration = 0.15f;
        [Tooltip("Floating sign; its text gains an HP line once damaged. Hidden when broken.")]
        [SerializeField] private TMP_Text signText;
        [SerializeField] private GameObject[] hideWhenBroken;

        [Header("Reward")]
        [SerializeField] private OreChunk rewardPrefab;
        [SerializeField] private int rewardCount = 2;

        [Header("Save")]
        [Tooltip("Remember that this player broke the gate (PlayerPrefs key below).")]
        [SerializeField] private bool persistBroken = true;
        [SerializeField] private string saveKey = "GarMonkz.Gate.DeepCrystalCavern";

        private Renderer[] renderers;
        private Collider[] colliders;
        private Vector3 baseScale;
        private string signBaseText;
        private Coroutine punchRoutine;

        public int Health { get; private set; }
        public bool IsBroken { get; private set; }
        public int RequiredPickaxeTier => requiredPickaxeTier;

        private void Awake()
        {
            if (visual == null) visual = transform;
            baseScale = visual.localScale;
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            signBaseText = signText != null ? signText.text : "";
            Health = maxHealth;

            if (persistBroken && PlayerPrefs.GetInt(saveKey, 0) == 1)
            {
                SetBrokenState(true);
            }
        }

        public bool ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            if (IsBroken)
            {
                return false;
            }

            if (pickaxeTier < requiredPickaxeTier)
            {
                FloatingPopup.Show("Pickaxe Too Weak!", hitPoint + Vector3.up * 0.15f, new Color(1f, 0.35f, 0.3f));
                MiningFeedback.Play(MiningSound.Deny, hitPoint, 0.7f);
                MiningFeedback.HapticBoth(0.8f, 0.15f);
                return false;
            }

            Health = Mathf.Max(0, Health - Mathf.Max(1, damage));
            if (signText != null)
            {
                signText.text = signBaseText + "\n<size=70%><color=#FFD27F>HP " + Health + " / " + maxHealth + "</color></size>";
            }

            if (Health == 0)
            {
                Break(hitPoint);
            }
            else
            {
                FloatingPopup.Show("-" + damage, hitPoint + Vector3.up * 0.1f, new Color(1f, 0.85f, 0.4f), 0.06f, 0.8f);
                if (punchRoutine != null) StopCoroutine(punchRoutine);
                punchRoutine = StartCoroutine(Punch());
            }

            return true;
        }

        [ContextMenu("Reset Gate (unbreak)")]
        public void ResetGate()
        {
            PlayerPrefs.DeleteKey(saveKey);
            Health = maxHealth;
            if (signText != null) signText.text = signBaseText;
            SetBrokenState(false);
        }

        private void Break(Vector3 hitPoint)
        {
            SetBrokenState(true);
            if (persistBroken)
            {
                PlayerPrefs.SetInt(saveKey, 1);
                PlayerPrefs.Save();
            }

            FloatingPopup.Show("Barrier Broken!", hitPoint + Vector3.up * 0.2f, new Color(0.55f, 1f, 0.9f), 0.1f, 1.8f);
            MiningFeedback.Play(MiningSound.Upgrade, hitPoint, 0.9f);
            MiningFeedback.HapticBoth(0.9f, 0.25f);

            if (rewardPrefab != null)
            {
                for (int i = 0; i < rewardCount; i++)
                {
                    var chunk = Instantiate(rewardPrefab, transform.position + Vector3.up * 0.6f + Random.insideUnitSphere * 0.2f, Random.rotation);
                    chunk.GetComponent<Rigidbody>().linearVelocity = (Vector3.up + Random.insideUnitSphere * 0.5f).normalized * 1.5f;
                }
            }
        }

        private void SetBrokenState(bool broken)
        {
            IsBroken = broken;
            visual.localScale = baseScale;
            foreach (var r in renderers) r.enabled = !broken;
            foreach (var c in colliders) c.enabled = !broken;
            if (hideWhenBroken != null)
            {
                foreach (var go in hideWhenBroken) if (go != null) go.SetActive(!broken);
            }
        }

        private IEnumerator Punch()
        {
            for (float t = 0f; t < punchDuration; t += Time.deltaTime)
            {
                visual.localScale = baseScale * (1f + punchAmount * Mathf.Sin(t / punchDuration * Mathf.PI));
                yield return null;
            }
            visual.localScale = baseScale;
            punchRoutine = null;
        }
    }
}
