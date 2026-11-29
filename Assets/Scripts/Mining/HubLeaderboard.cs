namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using GarMonkz.Events;
    using GarMonkz.Networking;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Hub wall leaderboard: ranks every connected player by Money in real time (from NetworkPlayerStats),
    /// highlights the local player, and shows the cave-event countdowns. Offline it shows just the local player.
    /// </summary>
    public class HubLeaderboard : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text rowsText;
        [SerializeField] private TMP_Text footerText;
        [SerializeField] private int maxRows = 8;
        [SerializeField] private float refreshSeconds = 0.5f;

        private float nextRefresh;
        private readonly StringBuilder sb = new StringBuilder();

        public int LastRowCount { get; private set; }
        public string LastRows => rowsText != null ? rowsText.text : "";

        private void Update()
        {
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + refreshSeconds;
            Refresh();
        }

        public void Refresh()
        {
            var entries = new List<(string name, int money, int tier, bool local)>();
            foreach (var s in FindObjectsByType<NetworkPlayerStats>(FindObjectsSortMode.None))
            {
                if (s.Object == null || !s.Object.IsValid) continue;
                var name = s.PlayerName.ToString();
                entries.Add((string.IsNullOrEmpty(name) ? "Monke" : name, s.Money, Mathf.Max(1, s.PickaxeTier), s.IsLocalPlayer));
            }

            bool online = entries.Count > 0;
            if (!online)
            {
                var econ = PlayerEconomyManager.Instance;
                var progress = PlayerProgress.Instance;
                if (econ != null) entries.Add((progress != null ? progress.PlayerName : "You", econ.Money, econ.PickaxeTier, true));
            }

            sb.Clear();
            int rank = 0;
            foreach (var e in entries.OrderByDescending(e => e.money).ThenBy(e => e.name).Take(maxRows))
            {
                rank++;
                string medal = rank == 1 ? "<color=#FFD24A>" : rank == 2 ? "<color=#D8DDE6>" : rank == 3 ? "<color=#E39A5B>" : "<color=#FFFFFF>";
                sb.Append(e.local ? "<mark=#3CFF7A30>" : "")
                  .Append(medal).Append('#').Append(rank).Append("</color>  ")
                  .Append(e.local ? "<b>" : "").Append(e.name).Append(e.local ? " (you)</b>" : "")
                  .Append("<pos=58%><color=#7CFC00>$").Append(e.money.ToString("N0")).Append("</color>")
                  .Append("<pos=84%>T").Append(e.tier)
                  .Append(e.local ? "</mark>" : "").Append('\n');
            }
            LastRowCount = rank;
            if (rowsText != null) rowsText.text = rank > 0 ? sb.ToString() : "<color=#9AA0AA>Waiting for players...</color>";
            if (titleText != null) titleText.text = "HUB LEADERBOARD\n<size=50%>" + (online ? entries.Count + " monke" + (entries.Count == 1 ? "" : "s") + " online · ranked by Money" : "offline · local player") + "</size>"
                + (GarMonkz.Networking.FusionConnectionManager.Instance != null ? "\n<size=38%><color=#8FE3C8>" + GarMonkz.Networking.FusionConnectionManager.Instance.StatusReadout.Replace("\n", " · ") + "</color></size>" : "");
            if (footerText != null && CaveEventManager.Instance != null) footerText.text = CaveEventManager.Instance.StatusLine();
        }
    }
}
