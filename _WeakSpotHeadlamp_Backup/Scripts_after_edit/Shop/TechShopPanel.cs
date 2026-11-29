namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Angled VR Tech Panel shop (world-space canvas, operated by poking with the Gorilla hands).
    /// Left: a scrollable catalog (Pickaxe Tiers 2-6, Backpack Levels 1-4, Headlamp Levels 1-3, Dynamite, Mining Drone) - tap a row to
    /// select it, drag the list or use the Up/Down pads to scroll. Right: the selected item's details and a large
    /// HOLD TO BUY pad that fills over ~1.2 s (rising tone + rumble) and drains if you let go early.
    /// Physical items (Dynamite, Drone Core) drop into the dispensing chute below the panel.
    /// </summary>
    public class TechShopPanel : MonoBehaviour
    {
        public enum ItemKind { Pickaxe, Backpack, Dynamite, Drone, Headlamp }

        private class Item
        {
            public ItemKind kind; public int level;
            public RectTransform row; public UnityEngine.UI.Image highlight, accent, badge; public TMP_Text price;
        }

        [Header("Catalog list")]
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

        [Header("Hold to buy")]
        [SerializeField] private PokeZone holdPad;
        [SerializeField] private UnityEngine.UI.Image holdBackground;
        [SerializeField] private RectTransform holdFill;
        [SerializeField] private TMP_Text holdLabel;
        [SerializeField] private AudioSource holdAudio;
        [SerializeField] private float holdSeconds = 1.2f;
        [SerializeField] private float drainSeconds = 0.4f;

        [Header("Physical items")]
        [SerializeField] private ShopDispenser dispenser;
        [SerializeField] private GameObject dynamitePrefab;
        [SerializeField] private int dynamiteCost = 30;
        [SerializeField] private GameObject droneCorePrefab;
        [SerializeField] private int droneCost = 150;

        [Header("Headlamp")]
        [Tooltip("The head-mounted HeadlampController (falls back to HeadlampController.Instance).")]
        [SerializeField] private HeadlampController headlamp;

        [Header("Scrolling")]
        [Tooltip("Scroll pad speed in canvas units (mm) per second.")]
        [SerializeField] private float padScrollSpeed = 320f;
        [Tooltip("Finger movement (mm on the panel) before a touch on the list counts as a drag instead of a tap.")]
        [SerializeField] private float dragThreshold = 15f;

        private static readonly Color[] TierColors =
        {
            new Color(0.6f, 0.62f, 0.66f), new Color(1f, 0.76f, 0.2f), new Color(0.15f, 0.9f, 0.45f),
            new Color(0.7f, 0.35f, 1f), new Color(0.45f, 0.15f, 0.85f), new Color(0.95f, 0.95f, 1f),
        };
        private static readonly string[] TierNames = { "Iron", "Gold", "Emerald", "Amethyst", "Void", "Prismatic" };
        private static readonly Color Cyan = new Color(0.25f, 0.9f, 1f);

        private readonly List<Item> items = new List<Item>();
        private PlayerEconomyManager economy;
        private int selected;
        private float holdProgress;
        private bool needRelease;
        private float nextHaptic;
        private float lastDeny = float.NegativeInfinity;
        private float statusFlashUntil;
        private string statusFlash;

        // list touch state
        private PokeTip listTip;
        private Vector3 lastTouchWorld;
        private Vector3 touchStartLocal;
        private float touchStartScroll;
        private bool dragging;

        public int SelectedIndex => selected;
        public int ItemCount => items.Count;
        public float HoldProgress => holdProgress;
        public float ScrollOffset => listContent != null ? listContent.anchoredPosition.y : 0f;
        public float MaxScroll => Mathf.Max(0f, listContent.rect.height - listViewport.rect.height);
        public int Purchases { get; private set; }

        public ItemKind SelectedKind => items[selected].kind;
        public int SelectedLevel => items[selected].level;

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            if (headlamp == null) headlamp = HeadlampController.Instance;
            BuildCatalog();
            if (economy != null) economy.Changed += RefreshAll;
            if (headlamp != null) headlamp.Changed += RefreshAll;
            SelectNextUseful();
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (economy != null) economy.Changed -= RefreshAll;
            if (headlamp != null) headlamp.Changed -= RefreshAll;
        }

        // ---------------- catalog ----------------
        private void BuildCatalog()
        {
            // Clear before populating so rows never duplicate.
            for (int i = listContent.childCount - 1; i >= 0; i--)
            {
                var c = listContent.GetChild(i);
                if (c != rowTemplate) Destroy(c.gameObject);
            }
            items.Clear();
            rowTemplate.gameObject.SetActive(false);

            int maxTier = economy != null ? economy.MaxPickaxeTier : 6;
            int maxBag = economy != null ? economy.MaxBackpackLevel : 4;
            for (int t = 2; t <= maxTier; t++) AddRow(ItemKind.Pickaxe, t);
            for (int l = 1; l <= maxBag; l++) AddRow(ItemKind.Backpack, l);
            for (int l = 1; l <= HeadlampController.MaxLevel; l++) AddRow(ItemKind.Headlamp, l);
            AddRow(ItemKind.Dynamite, 0);
            AddRow(ItemKind.Drone, 0);
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);
        }

        private void AddRow(ItemKind kind, int level)
        {
            var row = (RectTransform)Instantiate(rowTemplate, listContent);
            row.gameObject.SetActive(true);
            row.name = "Row - " + Title(kind, level);
            var item = new Item
            {
                kind = kind, level = level, row = row,
                highlight = row.Find("Highlight").GetComponent<UnityEngine.UI.Image>(),
                accent = row.Find("Accent").GetComponent<UnityEngine.UI.Image>(),
                badge = row.Find("Badge").GetComponent<UnityEngine.UI.Image>(),
                price = row.Find("Price").GetComponent<TMP_Text>(),
            };
            item.badge.color = BadgeColor(kind, level);
            var badgeLabel = row.Find("Badge/Badge Label").GetComponent<TMP_Text>();
            badgeLabel.text = BadgeText(kind, level);
            badgeLabel.color = Contrast(item.badge.color);
            foreach (var (child, text, min, max) in new[] { ("Name", RowTitle(kind, level), 13f, 19f), ("Stats", ShortStats(kind, level), 10f, 14f) })
            {
                var t = row.Find(child).GetComponent<TMP_Text>();
                t.text = text;
                t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = max; // never overflow, even with long names
                t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate; // (LiberationSans has no ellipsis glyph)
            }
            items.Add(item);
        }

        private string Title(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return "Pickaxe Tier " + lvl + " · " + TierNames[Mathf.Clamp(lvl - 1, 0, TierNames.Length - 1)];
                case ItemKind.Backpack: return "Backpack Level " + lvl;
                case ItemKind.Headlamp: return "Miner's Headlamp Level " + lvl;
                case ItemKind.Dynamite: return "Mining Dynamite";
                default: return "Companion Mining Drone";
            }
        }

        /// <summary>Compact name for a list row (the badge already shows the tier/level); details use Title().</summary>
        private static string RowTitle(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return TierNames[Mathf.Clamp(lvl - 1, 0, TierNames.Length - 1)] + " Pickaxe";
                case ItemKind.Backpack: return "Backpack Lv " + lvl;
                case ItemKind.Headlamp: return "Headlamp Lv " + lvl;
                case ItemKind.Dynamite: return "Mining Dynamite";
                default: return "Mining Drone";
            }
        }

        private string ShortStats(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return (economy != null ? economy.PickaxeDamageAtTier(lvl) : lvl) + " mining dmg per hit";
                case ItemKind.Backpack: return (economy != null ? economy.BackpackCapacityAtLevel(lvl) : 0) + " backpack slots";
                case ItemKind.Headlamp:
                    if (headlamp == null) return "Head-mounted spotlight";
                    var hs = headlamp.StatsFor(lvl);
                    return hs.range.ToString("0") + " m beam · " + hs.spotAngle.ToString("0") + "° wide";
                case ItemKind.Dynamite: return "Throwable · 3 s fuse · blasts ores";
                default: return "Carries 10 chunks · auto-sells";
            }
        }

        private string LongStats(ItemKind k, int lvl)
        {
            if (economy == null) return ShortStats(k, lvl);
            switch (k)
            {
                case ItemKind.Pickaxe:
                    return "Mining damage: <b>" + economy.PickaxeDamageAtTier(lvl) + "</b> per hit\n(yours now: " + economy.PickaxeDamage + ")\nBreaks Tier " + lvl + " crystal barriers.";
                case ItemKind.Backpack:
                    return "Capacity: <b>" + economy.BackpackCapacityAtLevel(lvl) + " slots</b>\n(yours now: " + economy.BagCapacity + ")\nDrop chunks over your shoulder to store them.";
                case ItemKind.Headlamp:
                    if (headlamp == null) return ShortStats(k, lvl);
                    var ls = headlamp.StatsFor(lvl);
                    string now = headlamp.IsOwned ? "Lv" + headlamp.Level + " · " + headlamp.StatsFor(headlamp.Level).range.ToString("0") + " m" : "none";
                    return "Beam: <b>" + ls.range.ToString("0") + " m</b> far, <b>" + ls.spotAngle.ToString("0") + "°</b> wide, brightness <b>" + ls.intensity.ToString("0") + "</b>\n(yours now: " + now + ")\nMounts on your head - Zones 3-6 get dark!";
                case ItemKind.Dynamite:
                    return "Grab to light a <b>3 s fuse</b>, then throw it at an ore cluster.\nHeavy mining damage to every ore node in 3 m.";
                default:
                    return "Floats at your shoulder. Hold chunks near it to shrink + store them (<b>10 slots</b>).\nPress its red arrow button to auto-sell at the Hub.";
            }
        }

        /// <summary>Dark text on light badges, white text on dark ones.</summary>
        private static Color Contrast(Color bg) => (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) > 0.55f ? new Color(0.05f, 0.06f, 0.09f) : Color.white;

        private static string BadgeText(ItemKind k, int lvl) => k == ItemKind.Pickaxe ? "T" + lvl : k == ItemKind.Backpack ? "Lv" + lvl : k == ItemKind.Headlamp ? "HL" + lvl : k == ItemKind.Dynamite ? "TNT" : "DRN";

        private static Color BadgeColor(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return TierColors[Mathf.Clamp(lvl - 1, 0, TierColors.Length - 1)];
                case ItemKind.Backpack: return Color.Lerp(new Color(0.55f, 0.32f, 0.16f), new Color(0.95f, 0.7f, 0.35f), (lvl - 1) / 3f);
                case ItemKind.Headlamp: return Color.Lerp(new Color(0.95f, 0.8f, 0.35f), new Color(1f, 0.98f, 0.85f), (lvl - 1) / 2f);
                case ItemKind.Dynamite: return new Color(0.9f, 0.15f, 0.1f);
                default: return Cyan;
            }
        }

        private enum State { Buyable, CantAfford, Owned, Locked }

        private State StateOf(Item it, out int price, out string reason)
        {
            price = 0; reason = "";
            if (economy == null) { reason = "Offline"; return State.Locked; }
            switch (it.kind)
            {
                case ItemKind.Pickaxe:
                    price = economy.PickaxeCostForTier(it.level);
                    if (economy.PickaxeTier >= it.level) { reason = "Owned"; return State.Owned; }
                    if (economy.PickaxeTier < it.level - 1) { reason = "Buy Tier " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Backpack:
                    price = economy.BackpackCostForLevel(it.level);
                    if (economy.BackpackLevel >= it.level) { reason = "Owned"; return State.Owned; }
                    if (economy.BackpackLevel < it.level - 1) { reason = "Buy Level " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Headlamp:
                    if (headlamp == null) { reason = "Headlamp missing"; return State.Locked; }
                    price = headlamp.CostForLevel(it.level);
                    if (headlamp.Level >= it.level) { reason = "Owned"; return State.Owned; }
                    if (headlamp.Level < it.level - 1) { reason = "Buy Level " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Dynamite:
                    price = dynamiteCost;
                    break;
                default:
                    price = droneCost;
                    if (economy.HasDrone) { reason = "Owned"; return State.Owned; }
                    break;
            }
            if (economy.Money < price) { reason = "Need $" + (price - economy.Money).ToString("N0") + " more"; return State.CantAfford; }
            reason = "Ready to buy";
            return State.Buyable;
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
                // Ignore positions reported after the finger has physically left (the trigger exit lags a physics step).
                if (!listZone.ContainsPoint(tip.Position)) return;
                lastTouchWorld = tip.Position;
                var local = listViewport.InverseTransformPoint(tip.Position);
                float dy = local.y - touchStartLocal.y;
                if (!dragging && Mathf.Abs(dy) > dragThreshold) dragging = true;
                if (dragging) SetScroll(touchStartScroll + dy);
            }
            else if (tip == null && listTip != null)
            {
                // Tap = released without dragging; use the last point the finger was actually touching
                // (by the time the trigger reports the exit, the fingertip is already off the row).
                if (!dragging) TapAt(lastTouchWorld);
                listTip = null; dragging = false;
            }
        }

        private void HandlePads()
        {
            bool up = scrollUpPad != null && scrollUpPad.IsPoked, down = scrollDownPad != null && scrollDownPad.IsPoked;
            if (up) SetScroll(ScrollOffset - padScrollSpeed * Time.deltaTime);
            if (down) SetScroll(ScrollOffset + padScrollSpeed * Time.deltaTime);
            if (scrollUpGlow != null) scrollUpGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, up ? 0.6f : 0.15f);
            if (scrollDownGlow != null) scrollDownGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, down ? 0.6f : 0.15f);
        }

        private void HandleHold()
        {
            var tip = holdPad != null ? holdPad.Active : null;
            if (tip == null) needRelease = false;
            var state = items.Count > 0 ? StateOf(items[selected], out _, out _) : State.Locked;

            if (tip != null && !needRelease && state == State.Buyable)
            {
                holdProgress = Mathf.Min(1f, holdProgress + Time.deltaTime / holdSeconds);
                if (holdAudio != null)
                {
                    if (!holdAudio.isPlaying) { holdAudio.clip = MiningFeedback.GetClip(MiningSound.HoldTone); holdAudio.loop = true; holdAudio.Play(); }
                    holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
                    holdAudio.volume = Mathf.Lerp(0.25f, 0.6f, holdProgress);
                }
                if (Time.time >= nextHaptic) { nextHaptic = Time.time + 0.06f; tip.Pulse(Mathf.Lerp(0.08f, 0.4f, holdProgress), 0.05f); }
                if (holdProgress >= 1f) { CompletePurchase(); holdProgress = 0f; needRelease = true; }
            }
            else
            {
                if (tip != null && !needRelease && state != State.Buyable && Time.time - lastDeny > 0.8f)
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
            for (int i = 0; i < items.Count; i++)
            {
                var r = items[i].row;
                var local = r.InverseTransformPoint(world);
                if (r.rect.Contains(new Vector2(local.x, local.y)))
                {
                    Select(i);
                    if (listTip != null) listTip.Pulse(0.2f, 0.03f);
                    return;
                }
            }
        }

        public void Select(int index)
        {
            if (index < 0 || index >= items.Count) return;
            if (selected != index) holdProgress = 0f;
            selected = index;
            MiningFeedback.Play(MiningSound.Click, items[index].row.position, 0.5f);
            RefreshAll();
        }

        private void SelectNextUseful()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var s = StateOf(items[i], out _, out _);
                if (s == State.Buyable || s == State.CantAfford) { selected = i; return; }
            }
            selected = 0;
        }

        private void CompletePurchase()
        {
            var it = items[selected];
            bool ok = false;
            string what = Title(it.kind, it.level);
            switch (it.kind)
            {
                case ItemKind.Pickaxe: ok = economy.TryUpgradePickaxe(); break;
                case ItemKind.Backpack: ok = economy.TryUpgradeBackpack(); break;
                case ItemKind.Headlamp:
                    ok = headlamp != null && headlamp.TryPurchase(it.level, economy);
                    if (ok) EquipHeadlampFeedback(it.level);
                    break;
                case ItemKind.Dynamite:
                    ok = dispenser != null && dynamitePrefab != null && economy.TrySpend(dynamiteCost);
                    if (ok) dispenser.Dispense(dynamitePrefab);
                    break;
                default:
                    ok = dispenser != null && droneCorePrefab != null && economy.TryBuyDrone(droneCost);
                    if (ok) dispenser.Dispense(droneCorePrefab);
                    break;
            }
            if (!ok) { Flash("<color=#FF6A5A>Purchase failed</color>"); return; }

            Purchases++;
            MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.9f);
            if (dispenser != null && it.kind != ItemKind.Dynamite && it.kind != ItemKind.Drone) dispenser.Flash();
            if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);
            bool physical = it.kind == ItemKind.Dynamite || it.kind == ItemKind.Drone;
            Flash("<color=#7CFC00>Purchased " + what + "!" + (physical ? "\nCollect it from the chute below." : it.kind == ItemKind.Headlamp ? "\nEquipped on your head." : "") + "</color>");
            FloatingPopup.Show("Purchased!", holdPad.transform.position + holdPad.transform.forward * -0.05f + Vector3.up * 0.1f, new Color(0.5f, 1f, 0.5f), 0.05f, 1.2f);
            if (it.kind != ItemKind.Dynamite) SelectNextUseful();
            RefreshAll();
        }

        /// <summary>The lamp "clips on" after the dispenser clunk: upgrade jingle + click at the head, a rumble on both hands, popup.</summary>
        private void EquipHeadlampFeedback(int level)
        {
            var head = headlamp.transform;
            MiningFeedback.Play(MiningSound.Upgrade, head.position, 0.8f);
            MiningFeedback.Play(MiningSound.Click, head.position, 0.6f);
            MiningFeedback.HapticBoth(0.35f, 0.12f);
            FloatingPopup.Show("Headlamp Lv" + level + " equipped!", head.position + head.forward * 0.6f + Vector3.up * 0.1f, new Color(1f, 0.93f, 0.6f), 0.05f, 1.6f);
        }

        private void Flash(string message)
        {
            statusFlash = message;
            statusFlashUntil = Time.time + 2.5f;
            RefreshDetails();
        }

        // ---------------- view ----------------
        private void RefreshAll()
        {
            if (economy == null || items.Count == 0) return;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var s = StateOf(it, out int price, out _);
                bool sel = i == selected;
                it.highlight.enabled = sel;
                it.accent.color = sel ? Cyan : new Color(Cyan.r, Cyan.g, Cyan.b, 0.15f);
                it.price.text = s == State.Owned ? "<color=#7CFC00>OWNED</color>" : s == State.Locked ? "<color=#8A93A3>LOCKED</color>"
                              : (s == State.CantAfford ? "<color=#FF8A7A>$" : "<color=#FFE07A>$") + price.ToString("N0") + "</color>";
                var bc = BadgeColor(it.kind, it.level);
                it.badge.color = s == State.Locked ? Color.Lerp(bc, new Color(0.2f, 0.22f, 0.26f), 0.65f) : bc;
            }
            if (moneyText != null) moneyText.text = "<color=#7CFC00>$" + economy.Money.ToString("N0") + "</color>   <size=70%>Pickaxe T" + economy.PickaxeTier + "  ·  Backpack Lv" + economy.BackpackLevel + " (" + economy.BagCount + "/" + economy.BagCapacity + ")" + (headlamp != null && headlamp.IsOwned ? "  ·  Lamp Lv" + headlamp.Level : "") + "</size>";
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            if (economy == null || items.Count == 0) return;
            var it = items[selected];
            var s = StateOf(it, out int price, out string reason);
            if (detailBadge != null) detailBadge.color = BadgeColor(it.kind, it.level);
            if (detailBadgeLabel != null) { detailBadgeLabel.text = BadgeText(it.kind, it.level); detailBadgeLabel.color = Contrast(BadgeColor(it.kind, it.level)); }
            if (detailName != null) detailName.text = Title(it.kind, it.level);
            if (detailStats != null) detailStats.text = LongStats(it.kind, it.level);
            if (detailPrice != null) detailPrice.text = s == State.Owned ? "<color=#7CFC00>OWNED</color>" : "$" + price.ToString("N0");
            if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash
                : s == State.Buyable ? "<color=#7CFC00>" + reason + "</color>" : s == State.Owned ? "<color=#9AA0AA>Already owned</color>" : "<color=#FF8A7A>" + reason + "</color>";
            if (holdLabel != null) holdLabel.text = s == State.Buyable ? "HOLD TO BUY" : s == State.Owned ? "OWNED" : s == State.Locked ? "LOCKED" : "NEED $" + (price - economy.Money).ToString("N0");
            if (holdBackground != null) holdBackground.color = s == State.Buyable ? new Color(0.05f, 0.45f, 0.55f, 0.95f) : new Color(0.2f, 0.22f, 0.26f, 0.9f);
        }
    }
}
