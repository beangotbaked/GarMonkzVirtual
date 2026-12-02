namespace GarMonkz.Mining
{
    using System.Collections;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Sealed door at the far end of Zone 6. Opens permanently when the local player has:
    ///   - Completed the Zone 1-6 Mining Mastery quotas (all 6 zones), AND
    ///   - Helped destroy 10 or more Co-op Resonance Nodes in Zone 6.
    ///
    /// Place this on a GameObject that has a BoxCollider trigger (the player walks up to unlock it).
    /// Assign <see cref="doorMesh"/> to the visual door Transform that slides away.
    /// </summary>
    public class KrakenCavesDoor : MonoBehaviour
    {
        public const int CoopRequirement = 10;

        [Header("Door visual")]
        [SerializeField] private Transform doorMesh;
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 5f, 0f);
        [SerializeField] private float openDuration = 2.8f;

        [Header("UI")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text progressText;

        [Header("Audio")]
        [SerializeField] private AudioSource doorAudio;
        [SerializeField] private AudioClip unlockClip;
        [SerializeField] private AudioClip lockedClip;
        [SerializeField] private float lockedHintCooldown = 3f;

        private const string KeyOpen = "GarMonkz.KrakenCaves.DoorOpen";

        private bool isOpen;
        private Vector3 closedPosition;
        private Vector3 openPosition;
        private float lastLockedHint = float.NegativeInfinity;

        private void Start()
        {
            closedPosition = doorMesh != null ? doorMesh.localPosition : Vector3.zero;
            openPosition   = closedPosition + openOffset;

            isOpen = PlayerPrefs.GetInt(KeyOpen, 0) == 1;
            if (isOpen) SnapOpen();

            if (MiningMasteryTracker.Instance != null)
                MiningMasteryTracker.Instance.Changed += RefreshStatus;

            RefreshStatus();
        }

        private void OnDestroy()
        {
            if (MiningMasteryTracker.Instance != null)
                MiningMasteryTracker.Instance.Changed -= RefreshStatus;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (isOpen) return;

            var tracker = MiningMasteryTracker.Instance;
            if (tracker != null && tracker.AllQuotasMet
                && tracker.CoopNodesDestroyed >= CoopRequirement)
            {
                Unlock();
            }
            else
            {
                if (Time.time - lastLockedHint > lockedHintCooldown)
                {
                    lastLockedHint = Time.time;
                    ShowLockedHint();
                }
            }
        }

        private void Unlock()
        {
            isOpen = true;
            PlayerPrefs.SetInt(KeyOpen, 1);
            PlayerPrefs.Save();

            if (doorAudio != null && unlockClip != null)
            {
                doorAudio.clip = unlockClip;
                doorAudio.Play();
            }

            MiningFeedback.Play(MiningSound.Chime,   transform.position, 1f);
            MiningFeedback.Play(MiningSound.Upgrade,  transform.position, 0.9f);

            FloatingPopup.Show(
                "<color=#FF6B00>THE KRAKEN CAVES OPEN!</color>",
                transform.position + Vector3.up * 1f,
                new Color(1f, 0.42f, 0f), 0.12f, 4f);

            StartCoroutine(OpenAnimation());
            RefreshStatus();
        }

        private IEnumerator OpenAnimation()
        {
            if (doorMesh == null) yield break;
            float elapsed = 0f;
            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;
                doorMesh.localPosition = Vector3.Lerp(closedPosition, openPosition,
                    Mathf.SmoothStep(0f, 1f, elapsed / openDuration));
                yield return null;
            }
            doorMesh.localPosition = openPosition;
        }

        private void SnapOpen()
        {
            if (doorMesh != null)
                doorMesh.localPosition = openPosition;
        }

        private void ShowLockedHint()
        {
            if (doorAudio != null && lockedClip != null)
            {
                doorAudio.clip = lockedClip;
                doorAudio.Play();
            }

            var tracker = MiningMasteryTracker.Instance;
            string hint;
            if (tracker == null)
            {
                hint = "???";
            }
            else
            {
                bool masteryDone = tracker.AllQuotasMet;
                int coopDone     = tracker.CoopNodesDestroyed;
                hint = (!masteryDone ? "Complete Zone 1-6 Mining Mastery\n" : "")
                     + (coopDone < CoopRequirement
                         ? "Destroy " + (CoopRequirement - coopDone) + " more Co-op Nodes in Zone 6"
                         : "");
                if (string.IsNullOrEmpty(hint)) hint = "Requirements met — step closer!";
            }

            FloatingPopup.Show(
                "<color=#FF4444>SEALED</color>\n<size=70%>" + hint + "</size>",
                transform.position + Vector3.up * 0.6f,
                new Color(1f, 0.3f, 0.2f), 0.08f, 3f);
        }

        private void RefreshStatus()
        {
            if (isOpen)
            {
                if (statusText   != null) statusText.text   = "<color=#7CFC00>OPEN</color>";
                if (progressText != null) progressText.text = "";
                return;
            }

            var tracker = MiningMasteryTracker.Instance;
            if (tracker == null) return;

            bool masteryDone = tracker.AllQuotasMet;
            int coopDone     = tracker.CoopNodesDestroyed;

            if (statusText != null)
                statusText.text = (masteryDone && coopDone >= CoopRequirement)
                    ? "<color=#FFD700>Walk up to unlock!</color>"
                    : "<color=#FF5555>LOCKED</color>";

            if (progressText != null)
            {
                string m = masteryDone
                    ? "<color=#7CFC00>✓ Mining Mastery</color>"
                    : "<color=#FF8A7A>✗ Mining Mastery (incomplete)</color>";
                string c = coopDone >= CoopRequirement
                    ? "<color=#7CFC00>✓ Co-op Nodes (" + coopDone + "/10)</color>"
                    : "<color=#FF8A7A>✗ Co-op Nodes (" + coopDone + "/10)</color>";
                progressText.text = m + "\n" + c;
            }
        }
    }
}
