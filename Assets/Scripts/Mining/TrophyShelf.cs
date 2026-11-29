namespace GarMonkz.Mining
{
    using TMPro;
    using UnityEngine;

    /// <summary>Trophy Wall shelf: 5 pickaxe trophies that light up locally as PlayerProgress unlocks them.</summary>
    public class TrophyShelf : MonoBehaviour
    {
        [System.Serializable]
        public class TrophySlot
        {
            public Renderer[] renderers;
            public Material unlockedMaterial;
            public Light spotlight;
            public TMP_Text label;
            public Transform spinner;
        }

        [SerializeField] private TrophySlot[] slots = new TrophySlot[PlayerProgress.TrophyCount];
        [SerializeField] private Material lockedMaterial;
        [SerializeField] private TMP_Text headerText;

        private PlayerProgress progress;

        private void Start()
        {
            progress = PlayerProgress.Instance;
            if (progress != null) progress.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy() { if (progress != null) progress.Changed -= Refresh; }

        private void Update()
        {
            if (progress == null) return;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].spinner != null && progress.IsUnlocked(i)) slots[i].spinner.Rotate(0f, 30f * Time.deltaTime, 0f, Space.World);
        }

        public void Refresh()
        {
            if (progress == null) return;
            for (int i = 0; i < slots.Length && i < PlayerProgress.TrophyCount; i++)
            {
                var s = slots[i];
                bool on = progress.IsUnlocked(i);
                foreach (var r in s.renderers) if (r != null) r.sharedMaterial = on ? s.unlockedMaterial : lockedMaterial;
                if (s.spotlight != null) s.spotlight.enabled = on;
                if (s.label != null)
                    s.label.text = "<b>" + PlayerProgress.TrophyNames[i] + "</b>\n<size=70%>" + progress.Requirement(i) + "\n" +
                                   (on ? "<color=#FFD24A>UNLOCKED</color>" : "<color=#9AA0AA>" + progress.ProgressText(i) + "</color>") + "</size>";
            }
            if (headerText != null)
                headerText.text = "TROPHY WALL\n<size=55%>" + progress.PlayerName + "  ·  " + progress.UnlockedCount + " / " + PlayerProgress.TrophyCount + " trophies  ·  " + progress.Xp.ToString("N0") + " XP</size>";
        }
    }
}
