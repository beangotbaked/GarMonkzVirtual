namespace GarMonkz.Cosmetics
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The Cosmetics Outpost's dark-glass VR panel (same look + finger-poke interaction as the Tech Shop / Storage
    /// panels). The list holds every FUR COLOUR (tap one: it's free and applied instantly) and every HAT. Selecting a
    /// hat shows its details; the HOLD pad (translucent fill bar, ~1 s) buys it with mining money or wears it.
    /// Changes show immediately in the mirror and on your networked avatar.
    /// </summary>
    public class CosmeticsPanel : MonoBehaviour
    {
        private class Row
        {
            public bool fur; public bool pet; public int index;
            public RectTransform rect; public UnityEngine.UI.Image highlight, accent, badge; public TMP_Text badgeLabel, name, stats, price;
        }

        [Header("List")]
        [SerializeField] private UnityEngine.UI.ScrollRect scrollRect;
        [SerializeField] private RectTransform listViewport;
        [SerializeField] private RectTransform listContent;
        [SerializeField] private RectTransform rowTemplate;
        [SerializeField] private PokeZone listZone;
        [SerializeField] private PokeZone scrollUpPad;
        [SerializeField] private PokeZone scrollDownPad;
        [SerializeField] private UnityEngine.UI.Image scrollUpGlow;
        [SerializeField] private UnityEngine.UI.Image scrollDownGlow;

        [Header("Details")]
        [SerializeField] private UnityEngine.UI.Image detailBadge;
        [SerializeField] private TMP_Text detailBadgeLabel;
        [SerializeField] private TMP_Text detailName;
        [SerializeField] private TMP_Text detailStats;
        [SerializeField] private TMP_Text detailPrice;
        [SerializeField] private TMP_Text detailStatus;
        [SerializeField] private TMP_Text moneyText;

        [Header("Hold to buy / wear")]
        [SerializeField] private PokeZone holdPad;
        [SerializeField] private UnityEngine.UI.Image holdBackground;
        [SerializeField] private RectTransform holdFill;
        [SerializeField] private TMP_Text holdLabel;
        [SerializeField] private AudioSource holdAudio;
        [SerializeField] private float holdSeconds = 1.0f;
        [SerializeField] private float drainSeconds = 0.4f;

        [Header("Scrolling")]
        [SerializeField] private float padScrollSpeed = 320f;
        [SerializeField] private float dragThreshold = 15f;

        private static readonly Color Pink = new Color(1f, 0.45f, 0.8f);
        private static readonly Color Cyan = new Color(0.25f, 0.9f, 1f);

        private readonly List<Row> rows = new List<Row>();
        private int selected = -1;
        private float holdProgress;
        private bool needRelease;
        private float nextHaptic;
        private float lastDeny = float.NegativeInfinity;
        private float statusFlashUntil;
        private string statusFlash;

        private PokeTip listTip;
        private Vector3 lastTouchWorld;
        private Vector3 touchStartLocal;
        private float touchStartScroll;
        private bool dragging;

        public int RowCount => rows.Count;
        public float HoldProgress => holdProgress;
        public int Purchases { get; private set; }
        public float ScrollOffset => listContent != null ? listContent.anchoredPosition.y : 0f;
        public float MaxScroll => Mathf.Max(0f, listContent.rect.height - listViewport.rect.height);

        private void Start()
        {
            rowTemplate.gameObject.SetActive(false);
            for (int i = 0; i < CosmeticsSave.FurColors.Length; i++) AddRow(true, false, i);
            for (int i = 0; i < CosmeticsSave.Hats.Length; i++) AddRow(false, false, i);
            for (int i = 0; i < ShoulderPetSave.Pets.Length; i++) AddRow(false, true, i);
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);
            selected = CosmeticsSave.FurColors.Length + CosmeticsSave.EquippedHat;
            CosmeticsSave.Changed   += RefreshAll;
            ShoulderPetSave.Changed += RefreshAll;
            var e = PlayerEconomyManager.Instance; if (e != null) e.Changed += RefreshAll;
            RefreshAll();
        }

        private void OnDestroy()
        {
            CosmeticsSave.Changed   -= RefreshAll;
            ShoulderPetSave.Changed -= RefreshAll;
            var e = PlayerEconomyManager.Instance; if (e != null) e.Changed -= RefreshAll;
        }

        private void AddRow(bool fur, bool pet, int index)
        {
            string rowName = fur ? CosmeticsSave.FurColors[index].name
                           : pet ? ShoulderPetSave.Pets[index].name
                                 : CosmeticsSave.Hats[index].name;
            var rect = (RectTransform)Instantiate(rowTemplate, listContent);
            rect.name = "Row - " + rowName;
            var row = new Row
            {
                fur = fur, pet = pet, index = index, rect = rect,
                highlight = rect.Find("Highlight").GetComponent<UnityEngine.UI.Image>(),
                accent = rect.Find("Accent").GetComponent<UnityEngine.UI.Image>(),
                badge = rect.Find("Badge").GetComponent<UnityEngine.UI.Image>(),
                badgeLabel = rect.Find("Badge/Badge Label").GetComponent<TMP_Text>(),
                name = rect.Find("Name").GetComponent<TMP_Text>(),
                stats = rect.Find("Stats").GetComponent<TMP_Text>(),
                price = rect.Find("Price").GetComponent<TMP_Text>(),
            };
            foreach (var (t, min, max) in new[] { (row.name, 13f, 19f), (row.stats, 10f, 14f) })
            {
                t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = max;
                t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
            }
            rows.Add(row);
            // Hide locked pet rows until the unlock condition is met (Baby Kraken: Kraken defeated).
            if (pet) rect.gameObject.SetActive(ShoulderPetSave.IsPetVisible(index));
            else rect.gameObject.SetActive(true);
        }

        // ---------------- per frame ----------------
        private void Update()
        {
            HandleList();
            HandlePads();
            HandleHold();
            if (statusFlashUntil > 0f && Time.time > statusFlashUntil) { statusFlashUntil = 0f; RefreshDetails(); }
        }

        private void HandleList()
        {
            var tip = listZone != null ? listZone.Active : null;
            if (tip != null && listTip == null)
            {
                listTip = tip; dragging = false;
                lastTouchWorld = tip.Position;
                touchStartLocal = listViewport.InverseTransformPoint(tip.Position);
                touchStartScroll = listContent.anchoredPosition.y;
            }
            else if (tip != null && tip == listTip)
            {
                if (!listZone.ContainsPoint(tip.Position)) return;
                lastTouchWorld = tip.Position;
                float dy = listViewport.InverseTransformPoint(tip.Position).y - touchStartLocal.y;
                if (!dragging && Mathf.Abs(dy) > dragThreshold) dragging = true;
                if (dragging) SetScroll(touchStartScroll + dy);
            }
            else if (tip == null && listTip != null)
            {
                if (!dragging) TapAt(lastTouchWorld);
                listTip = null; dragging = false;
            }
        }

        private void HandlePads()
        {
            bool up = scrollUpPad != null && scrollUpPad.IsPoked, down = scrollDownPad != null && scrollDownPad.IsPoked;
            if (up) SetScroll(ScrollOffset - padScrollSpeed * Time.deltaTime);
            if (down) SetScroll(ScrollOffset + padScrollSpeed * Time.deltaTime);
            if (scrollUpGlow != null) scrollUpGlow.color = new Color(Pink.r, Pink.g, Pink.b, up ? 0.6f : 0.15f);
            if (scrollDownGlow != null) scrollDownGlow.color = new Color(Pink.r, Pink.g, Pink.b, down ? 0.6f : 0.15f);
        }

        private bool HoldAllowed(out string why)
        {
            why = "";
            if (selected < 0) return false;
            var r = rows[selected];
            if (r.fur) { why = "Tap a colour - fur is free"; return false; }

            if (r.pet)
            {
                int pet = r.index;
                if (pet == 0) { why = "Tap a colour or hat to do something"; return false; }
                if (!ShoulderPetSave.IsPetVisible(pet)) { why = "Defeat the Kraken Boss first!"; return false; }
                if (ShoulderPetSave.EquippedPet == pet) { why = "Already on your shoulder"; return false; }
                if (ShoulderPetSave.Owns(pet)) return true;
                var ep = PlayerEconomyManager.Instance;
                if (ep == null || ep.Money < ShoulderPetSave.Pets[pet].price) { why = "Not enough money - go mine!"; return false; }
                return true;
            }

            int hat = r.index;
            if (CosmeticsSave.EquippedHat == hat) { why = "Already wearing it"; return false; }
            if (CosmeticsSave.Owns(hat)) return true;
            var e = PlayerEconomyManager.Instance;
            if (e == null || e.Money < CosmeticsSave.Hats[hat].price) { why = "Not enough money - go mine!"; return false; }
            return true;
        }

        private void HandleHold()
        {
            var tip = holdPad != null ? holdPad.Active : null;
            if (tip == null) needRelease = false;
            bool can = HoldAllowed(out _);
            if (tip != null && !needRelease && can)
            {
                holdProgress = Mathf.Min(1f, holdProgress + Time.deltaTime / holdSeconds);
                if (holdAudio != null)
                {
                    if (!holdAudio.isPlaying) { holdAudio.clip = MiningFeedback.GetClip(MiningSound.HoldTone); holdAudio.loop = true; holdAudio.Play(); }
                    holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
                    holdAudio.volume = Mathf.Lerp(0.25f, 0.6f, holdProgress);
                }
                if (Time.time >= nextHaptic) { nextHaptic = Time.time + 0.06f; tip.Pulse(Mathf.Lerp(0.08f, 0.4f, holdProgress), 0.05f); }
                if (holdProgress >= 1f) { Complete(); holdProgress = 0f; needRelease = true; }
            }
            else
            {
                if (tip != null && !needRelease && !can && Time.time - lastDeny > 0.8f)
                {
                    lastDeny = Time.time;
                    MiningFeedback.Play(MiningSound.Deny, holdPad.transform.position, 0.5f);
                    tip.Pulse(0.2f, 0.1f);
                }
                holdProgress = Mathf.Max(0f, holdProgress - Time.deltaTime / drainSeconds);
                if (holdAudio != null && holdAudio.isPlaying && holdProgress <= 0f) holdAudio.Stop();
                if (holdAudio != null && holdAudio.isPlaying) holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
            }
            if (holdFill != null) holdFill.anchorMax = new Vector2(holdProgress, 1f);
        }

        // ---------------- actions ----------------
        public void SetScroll(float offset)
        {
            var p = listContent.anchoredPosition;
            p.y = Mathf.Clamp(offset, 0f, MaxScroll);
            listContent.anchoredPosition = p;
            if (scrollRect != null) scrollRect.StopMovement();
        }

        private void TapAt(Vector3 world)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var local = rows[i].rect.InverseTransformPoint(world);
                if (rows[i].rect.rect.Contains(new Vector2(local.x, local.y)))
                {
                    Select(i);
                    if (listTip != null) listTip.Pulse(0.2f, 0.03f);
                    return;
                }
            }
        }

        /// <summary>Selects a row. Fur colours are applied right away (free).</summary>
        public void Select(int index)
        {
            if (index < 0 || index >= rows.Count) return;
            if (selected != index) holdProgress = 0f;
            selected = index;
            var r = rows[index];
            MiningFeedback.Play(MiningSound.Click, r.rect.position, 0.5f);
            if (r.fur)
            {
                CosmeticsSave.SetFur(r.index);
                Flash("<color=#FF8FD0>Fur colour: " + CosmeticsSave.FurColors[r.index].name + "!</color>\nCheck the mirror.");
            }
            RefreshAll();
        }

        /// <summary>Buy (or equip, if owned) the selected hat or shoulder pet — what a full hold does.</summary>
        public void Complete()
        {
            if (selected < 0 || rows[selected].fur) return;

            if (rows[selected].pet)
            {
                int pet = rows[selected].index;
                if (pet == 0) return; // "No Pet" placeholder
                var info = ShoulderPetSave.Pets[pet];
                if (ShoulderPetSave.EquippedPet == pet) return;
                if (ShoulderPetSave.Owns(pet))
                {
                    ShoulderPetSave.Equip(pet);
                    MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.7f);
                    Flash("<color=#7CFC00>Pet on your shoulder: " + info.name + "!</color>");
                    return;
                }
                if (!ShoulderPetSave.TryBuy(pet)) { MiningFeedback.Play(MiningSound.Deny, holdPad.transform.position, 0.5f); Flash("<color=#FF6A5A>Can't afford the " + info.name + "</color>"); return; }
                Purchases++;
                MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.9f);
                MiningFeedback.Play(MiningSound.Cash, holdPad.transform.position, 0.7f);
                if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);
                Flash("<color=#7CFC00>Bought the " + info.name + "!</color>\nCheck your shoulder!");
                FloatingPopup.Show("-$" + info.price.ToString("N0"), holdPad.transform.position + Vector3.up * 0.1f, new Color(0.5f, 0.8f, 1f), 0.05f, 1.2f);
                return;
            }

            int hat = rows[selected].index; var hatInfo = CosmeticsSave.Hats[hat];
            if (CosmeticsSave.Owns(hat))
            {
                CosmeticsSave.Equip(hat);
                MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.7f);
                Flash(hat == 0 ? "<color=#7CFC00>Hat off!</color>" : "<color=#7CFC00>Wearing the " + hatInfo.name + "!</color>");
                return;
            }
            if (!CosmeticsSave.TryBuy(hat)) { MiningFeedback.Play(MiningSound.Deny, holdPad.transform.position, 0.5f); Flash("<color=#FF6A5A>Can't afford the " + hatInfo.name + "</color>"); return; }
            Purchases++;
            MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.9f);
            MiningFeedback.Play(MiningSound.Cash, holdPad.transform.position, 0.7f);
            if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);
            Flash("<color=#7CFC00>Bought the " + hatInfo.name + "!</color>\nYou're wearing it - check the mirror.");
            FloatingPopup.Show("-$" + hatInfo.price.ToString("N0"), holdPad.transform.position + Vector3.up * 0.1f, new Color(1f, 0.6f, 0.85f), 0.05f, 1.2f);
        }

        private void Flash(string message) { statusFlash = message; statusFlashUntil = Time.time + 2.5f; RefreshDetails(); }

        // ---------------- view ----------------
        private void RefreshAll()
        {
            int fur = CosmeticsSave.FurIndex, hat = CosmeticsSave.EquippedHat, equippedPet = ShoulderPetSave.EquippedPet;
            bool layoutDirty = false;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];

                // Toggle pet-row visibility based on unlock state.
                if (r.pet)
                {
                    bool shouldShow = ShoulderPetSave.IsPetVisible(r.index);
                    if (r.rect.gameObject.activeSelf != shouldShow) { r.rect.gameObject.SetActive(shouldShow); layoutDirty = true; }
                    if (!shouldShow) continue; // skip display refresh for hidden rows
                }

                bool sel = i == selected;
                r.highlight.enabled = sel;
                r.accent.color = sel ? Pink : new Color(Pink.r, Pink.g, Pink.b, 0.15f);

                if (r.fur)
                {
                    var c = CosmeticsSave.FurColors[r.index];
                    r.badge.color = c.color; r.badgeLabel.text = "FUR"; r.badgeLabel.color = Contrast(c.color);
                    r.name.text = c.name; r.stats.text = "Fur colour · free";
                    r.price.text = r.index == fur ? "<color=#7CFC00>WORN</color>" : "<color=#FF8FD0>FREE</color>";
                }
                else if (r.pet)
                {
                    var p = ShoulderPetSave.Pets[r.index];
                    r.badge.color = p.badge; r.badgeLabel.text = r.index == 0 ? "-" : "PET"; r.badgeLabel.color = Contrast(p.badge);
                    r.name.text = p.name; r.stats.text = r.index == 0 ? "Remove shoulder pet" : "Shoulder pet";
                    r.price.text = r.index == equippedPet ? "<color=#7CFC00>ON</color>"
                                 : ShoulderPetSave.Owns(r.index) ? "<color=#7FDBFF>OWNED</color>"
                                 : r.index == 0 ? "<color=#FF8FD0>FREE</color>"
                                 : "<color=#FFD24A>$" + p.price.ToString("N0") + "</color>";
                }
                else
                {
                    var h = CosmeticsSave.Hats[r.index];
                    r.badge.color = h.badge; r.badgeLabel.text = r.index == 0 ? "-" : "HAT"; r.badgeLabel.color = Contrast(h.badge);
                    r.name.text = h.name; r.stats.text = r.index == 0 ? "Take your hat off" : "Wearable hat";
                    r.price.text = r.index == hat ? "<color=#7CFC00>WORN</color>" : CosmeticsSave.Owns(r.index) ? "<color=#7FDBFF>OWNED</color>" : "<color=#FFD24A>$" + h.price.ToString("N0") + "</color>";
                }
            }

            if (layoutDirty)
            {
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);
                SetScroll(Mathf.Clamp(ScrollOffset, 0f, MaxScroll));
            }

            var e = PlayerEconomyManager.Instance;
            if (moneyText != null) moneyText.text = "<color=#FFD24A>$" + (e != null ? e.Money : 0).ToString("N0") + "</color> <size=70%>mining money</size>";
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            if (selected < 0) return;
            var r = rows[selected];

            if (r.fur)
            {
                var c = CosmeticsSave.FurColors[r.index];
                if (detailBadge != null) detailBadge.color = c.color;
                if (detailBadgeLabel != null) { detailBadgeLabel.text = "FUR"; detailBadgeLabel.color = Contrast(c.color); }
                if (detailName != null) detailName.text = c.name + " Fur";
                if (detailStats != null) detailStats.text = "Fur colours are <b>free</b>.\nTap any colour in the list to wear it -\nevery player sees it instantly.";
                if (detailPrice != null) detailPrice.text = "<color=#FF8FD0>FREE</color>";
                if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash : (r.index == CosmeticsSave.FurIndex ? "<color=#7CFC00>Wearing this colour</color>" : "<color=#9AA0AA>Tap to wear</color>");
                if (holdLabel != null) holdLabel.text = "TAP A COLOUR";
                if (holdBackground != null) holdBackground.color = new Color(0.2f, 0.22f, 0.26f, 0.9f);
                return;
            }

            if (r.pet)
            {
                var p = ShoulderPetSave.Pets[r.index];
                bool ownedPet = ShoulderPetSave.Owns(r.index), wornPet = ShoulderPetSave.EquippedPet == r.index;
                if (detailBadge != null) detailBadge.color = p.badge;
                if (detailBadgeLabel != null) { detailBadgeLabel.text = r.index == 0 ? "-" : "PET"; detailBadgeLabel.color = Contrast(p.badge); }
                if (detailName != null) detailName.text = p.name;
                if (detailStats != null) detailStats.text = p.blurb;
                if (detailPrice != null) detailPrice.text = r.index == 0 ? "<color=#FF8FD0>FREE</color>" : ownedPet ? "<color=#7FDBFF>Owned</color>" : "<color=#FFD24A>$" + p.price.ToString("N0") + "</color>";
                HoldAllowed(out var petWhy);
                if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash : wornPet ? "<color=#7CFC00>On your shoulder now</color>" : string.IsNullOrEmpty(petWhy) ? "<color=#9AA0AA>Hold the pad below</color>" : "<color=#FF9A8A>" + petWhy + "</color>";
                if (holdLabel != null) holdLabel.text = wornPet ? "ON SHOULDER" : ownedPet ? (r.index == 0 ? "HOLD TO REMOVE PET" : "HOLD TO EQUIP") : "HOLD TO BUY  $" + p.price.ToString("N0");
                bool canPet = string.IsNullOrEmpty(petWhy);
                if (holdBackground != null) holdBackground.color = canPet ? new Color(0.1f, 0.3f, 0.6f, 0.95f) : new Color(0.2f, 0.22f, 0.26f, 0.9f);
                return;
            }

            var h = CosmeticsSave.Hats[r.index]; bool owned = CosmeticsSave.Owns(r.index), worn = CosmeticsSave.EquippedHat == r.index;
            if (detailBadge != null) detailBadge.color = h.badge;
            if (detailBadgeLabel != null) { detailBadgeLabel.text = r.index == 0 ? "-" : "HAT"; detailBadgeLabel.color = Contrast(h.badge); }
            if (detailName != null) detailName.text = h.name;
            if (detailStats != null) detailStats.text = h.blurb;
            if (detailPrice != null) detailPrice.text = owned ? "<color=#7FDBFF>Owned</color>" : "<color=#FFD24A>$" + h.price.ToString("N0") + "</color>";
            HoldAllowed(out var why);
            if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash : worn ? "<color=#7CFC00>Wearing it now</color>" : string.IsNullOrEmpty(why) ? "<color=#9AA0AA>Hold the pad below</color>" : "<color=#FF9A8A>" + why + "</color>";
            if (holdLabel != null) holdLabel.text = worn ? "WORN" : owned ? (r.index == 0 ? "HOLD TO TAKE OFF" : "HOLD TO WEAR") : "HOLD TO BUY  $" + h.price.ToString("N0");
            bool can = string.IsNullOrEmpty(why);
            if (holdBackground != null) holdBackground.color = can ? new Color(0.55f, 0.12f, 0.42f, 0.95f) : new Color(0.2f, 0.22f, 0.26f, 0.9f);
        }

        private static Color Contrast(Color bg) => (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) > 0.55f ? new Color(0.05f, 0.06f, 0.09f) : Color.white;
    }
}
