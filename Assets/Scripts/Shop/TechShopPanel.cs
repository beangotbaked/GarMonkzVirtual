namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Angled VR Tech Panel shop (world-space canvas, operated by poking with the Gorilla hands).
    /// Left: a scrollable catalog (Pickaxe Tiers 1-7 - Tier 1 Wooden is FREE, Backpack Levels 1-4, Headlamp Levels 1-3,
    /// Dynamite, Hazard Scanner, Mining Drone) - tap a row to select it, drag the list or use the Up/Down pads to scroll.
    /// Right: the selected item's details and a large HOLD TO BUY pad that fills over ~1.2 s (rising tone + rumble) and
    /// drains if you let go early.
    /// Every purchase is physical: the item spawns at the top of the dispenser chute and slides out into the catch tray.
    /// Nothing is ever put onto the player - pickaxes are grabbed, backpacks go over the shoulder, lamps to the head.
    /// New players get the free Wooden Pickaxe dropped into the tray; returning players get their best owned pickaxe
    /// (and any bought-but-unworn bag / lamp) dropped in again. An owned item that got lost can be re-dispensed for free.
    /// </summary>
    public class TechShopPanel : MonoBehaviour
    {
        public enum ItemKind { Pickaxe, Backpack, Dynamite, Drone, Headlamp, Scanner, Lantern, OmniWatch, NightVision, KrakenKey }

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
        [SerializeField] private GameObject scannerPrefab;
        [SerializeField] private int scannerCost = 120;
        [SerializeField] private GameObject droneCorePrefab;
        [SerializeField] private GameObject lanternPrefab;
        [SerializeField] private int lanternCost = 20;
        [Tooltip("The endgame OMNI-TECH WRIST STATION (most expensive item in the shop).")]
        [SerializeField] private GameObject watchPrefab;
        [SerializeField] private int watchCost = 5000;

        [Tooltip("On for the copy inside the OMNI wrist hologram: it never hands out starter gear.")]
        [SerializeField] private bool isVirtual;
        [SerializeField] private int droneCost = 150;

        [Header("Secret: Night Vision Goggles")]
        [Tooltip("Prefab for the Night Vision Goggles GearItem — revealed only after all 6 zone quotas are met.")]
        [SerializeField] private GameObject nvPrefab;

        [Header("Ore-Forged Kraken Key (secret forge)")]
        [Tooltip("Prefab for the Ore-Forged Kraken Key — revealed only after the player has sold 50+ Zone 1-5 ores, " +
                 "25+ Zone 6 ores and has at least $10,000 cash. Costs $10,000 to forge, one-time claim.")]
        [SerializeField] private GameObject krakenKeyPrefab;

        [Header("Physical Forging Station")]
        [Tooltip("Optional Crucible + Anvil station right beside the shop. If assigned (or discovered via " +
                 "ForgingStation.Instance), Ore-Forged Pickaxes, Material Headlamps, and the Ore-Forged Kraken Key " +
                 "run through the physical mini-game (drop ores into the crucible, strike the hot blank 3 times on the " +
                 "anvil) instead of dispensing instantly.")]
        [SerializeField] private GarMonkz.Mining.ForgingStation forgingStation;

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
            new Color(0.62f, 0.42f, 0.22f), new Color(0.6f, 0.62f, 0.66f), new Color(1f, 0.76f, 0.2f), new Color(0.15f, 0.9f, 0.45f),
            new Color(0.7f, 0.35f, 1f), new Color(0.45f, 0.15f, 0.85f), new Color(0.95f, 0.95f, 1f),
        };
        private static string[] TierNames => PickaxeItem.TierNames;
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
            if (GarMonkz.Mining.MiningMasteryTracker.Instance != null)
                GarMonkz.Mining.MiningMasteryTracker.Instance.Changed += OnMasteryChanged;
            if (GarMonkz.Mining.SoldOreTracker.Instance != null)
                GarMonkz.Mining.SoldOreTracker.Instance.Changed += OnMasteryChanged;
            SelectNextUseful();
            RefreshAll();
            if (!isVirtual) StartCoroutine(StarterGear());
        }

        /// <summary>
        /// Clean-slate start: hands, back and head stay empty. The free Wooden Pickaxe (new players) or the best owned
        /// pickaxe (returning players), plus any bag / lamp bought but not yet worn, drop into the dispenser tray.
        /// </summary>
        private System.Collections.IEnumerator StarterGear()
        {
            yield return new WaitForSeconds(1f);
            if (economy == null || dispenser == null) yield break;
            if (economy.PickaxeTier == 0) economy.TryBuyPickaxe(1); // free Tier 1 Wooden Pickaxe
            if (economy.PickaxeTier >= 1 && !dispenser.HasGear<PickaxeItem>(economy.PickaxeTier)) dispenser.DispensePickaxe(economy.PickaxeTier);
            if (economy.OwnedBackpackLevel > economy.BackpackLevel && !dispenser.HasGear<BackpackItem>(economy.OwnedBackpackLevel)) dispenser.DispenseBackpack(economy.OwnedBackpackLevel);
            if (headlamp != null && headlamp.OwnedLevel > headlamp.Level && !dispenser.HasGear<HeadlampItem>(headlamp.OwnedLevel)) dispenser.DispenseHeadlamp(headlamp.OwnedLevel);
            if (watchPrefab != null && OmniWatchSave.Owned && !OmniWatchSave.Worn && !dispenser.HasGear<WatchItem>(1)) dispenser.DispenseTyped(watchPrefab, typeof(WatchItem), 1);
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (economy != null) economy.Changed -= RefreshAll;
            if (headlamp != null) headlamp.Changed -= RefreshAll;
            if (GarMonkz.Mining.MiningMasteryTracker.Instance != null)
                GarMonkz.Mining.MiningMasteryTracker.Instance.Changed -= OnMasteryChanged;
            if (GarMonkz.Mining.SoldOreTracker.Instance != null)
                GarMonkz.Mining.SoldOreTracker.Instance.Changed -= OnMasteryChanged;
        }

        private void OnMasteryChanged()
        {
            int oldCount = items.Count;
            BuildCatalog();
            // Stay on the same selection index if possible.
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, items.Count - 1));
            RefreshAll();
            // Scroll to the new NightVision row when it first appears.
            if (items.Count > oldCount) SetScroll(MaxScroll);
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

            int maxTier = economy != null ? economy.MaxPickaxeTier : TierNames.Length;
            int maxBag = economy != null ? economy.MaxBackpackLevel : 4;
            for (int t = 1; t <= maxTier; t++) AddRow(ItemKind.Pickaxe, t);
            for (int l = 1; l <= maxBag; l++) AddRow(ItemKind.Backpack, l);
            for (int l = 1; l <= HeadlampController.MaxLevel; l++) AddRow(ItemKind.Headlamp, l);
            AddRow(ItemKind.Dynamite, 0);
            AddRow(ItemKind.Lantern, 0);
            AddRow(ItemKind.Scanner, 0);
            AddRow(ItemKind.Drone, 0);
            AddRow(ItemKind.OmniWatch, 0);
            // Hidden secret slot: only visible once all 6 zone mastery quotas are met.
            var mastery = GarMonkz.Mining.MiningMasteryTracker.Instance;
            if (mastery != null && mastery.AllQuotasMet)
                AddRow(ItemKind.NightVision, 0);
            // Secret forge: Ore-Forged Kraken Key — appears once the Kraken-Caves sold-ore quotas are met, and
            // vanishes again once it has been claimed (the player only ever needs one).
            var sold = GarMonkz.Mining.SoldOreTracker.Instance;
            if (sold != null && sold.QuotasMet && !sold.KeyForged)
                AddRow(ItemKind.KrakenKey, 0);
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
                case ItemKind.Lantern: return "Throwable Crystal Lantern";
                case ItemKind.OmniWatch: return "OMNI-TECH WRIST STATION";
                case ItemKind.Scanner: return "Hazard Scanner Gadget";
                case ItemKind.NightVision: return "Night Vision Goggles · Secret Reward";
                case ItemKind.KrakenKey: return "Ore-Forged Kraken Key · Secret Forge";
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
                case ItemKind.Lantern: return "Crystal Lantern";
                case ItemKind.OmniWatch: return "OMNI-TECH Wrist Station";
                case ItemKind.Scanner: return "Hazard Scanner";
                case ItemKind.NightVision: return "Night Vision Goggles";
                case ItemKind.KrakenKey: return "Ore-Forged Kraken Key";
                default: return "Mining Drone";
            }
        }

        private string ShortStats(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return (economy != null ? economy.PickaxeDamageAtTier(lvl) : lvl) + " mining dmg per hit" + (lvl == 1 ? " · FREE" : "");
                case ItemKind.Backpack: return "Holds " + (economy != null ? economy.BackpackCapacityAtLevel(lvl) : 0) + " items max";
                case ItemKind.Headlamp:
                    if (headlamp == null) return "Head-mounted spotlight";
                    var hs = headlamp.StatsFor(lvl);
                    return hs.range.ToString("0") + " m beam · " + hs.spotAngle.ToString("0") + "° wide";
                case ItemKind.Dynamite: return "Throwable · pull trigger to light · 3 s fuse · blasts ores";
                case ItemKind.Lantern: return "Throw it · sticks to rock · lights the dark";
                case ItemKind.OmniWatch: return "ENDGAME · shop, sell + crush anywhere";
                case ItemKind.Scanner: return "Reveals traps · 3-charge battery";
                case ItemKind.NightVision: return "Green amplified vision · Zones 1-5";
                case ItemKind.KrakenKey: return "Forge from sold ores · Opens the chained Kraken Door";
                default: return "Carries 10 chunks · auto-sells";
            }
        }

        private string LongStats(ItemKind k, int lvl)
        {
            if (economy == null) return ShortStats(k, lvl);
            switch (k)
            {
                case ItemKind.Pickaxe:
                    string inHand = economy.EquippedPickaxeTier > 0 ? "T" + economy.EquippedPickaxeTier + ", " + economy.PickaxeDamageAtTier(economy.EquippedPickaxeTier) + " dmg" : "empty hands";
                    return "Mining damage: <b>" + economy.PickaxeDamageAtTier(lvl) + "</b> per hit  (in hand: " + inHand + ")\nBreaks Tier " + lvl + " barriers. <b>Grip</b> it in the tray to hold it,\n<b>grip again</b> to drop it - swap for a better one anytime.";
                case ItemKind.Backpack:
                    string wearing = economy.HasBackpack ? "Lv" + economy.BackpackLevel + ", " + economy.BagCount + "/" + economy.BagCapacity : "none";
                    return "Strict cap: <b>" + economy.BackpackCapacityAtLevel(lvl) + " items</b>  (wearing: " + wearing + ")\nGrab it from the tray and bring it <b>over your shoulder</b>\nto wear it. Then drop chunks over your shoulder to store them.";
                case ItemKind.Headlamp:
                    if (headlamp == null) return ShortStats(k, lvl);
                    var ls = headlamp.StatsFor(lvl);
                    string now = headlamp.IsOwned ? "Lv" + headlamp.Level + " · " + headlamp.StatsFor(headlamp.Level).range.ToString("0") + " m" : "none";
                    return "Beam: <b>" + ls.range.ToString("0") + " m</b> far, <b>" + ls.spotAngle.ToString("0") + "°</b> wide, brightness <b>" + ls.intensity.ToString("0") + "</b>\n(wearing: " + now + ")\nGrab it from the tray and <b>hold it to your head</b> - Zones 3-6 get dark!";
                case ItemKind.Scanner:
                    return "Hold it and <b>pull the trigger</b> (or tap its SCAN button)\nto make nearby dripstones, magma pools + void spikes\nglow through rock in your zone's colour. <b>3 charges</b>.";
                case ItemKind.OmniWatch:
                    return "Holographic wrist watch: <b>tap its face</b> to unfold a tech panel -\n<b>Shop</b> + drop portal, <b>Sell Bin</b> orb and <b>Geode Crusher</b>\n(x2.5 value) anywhere in the mines. Bring it to your <b>LEFT wrist</b>.";
                case ItemKind.Lantern:
                    return "Toss it down a dark shaft: it <b>sticks to rock</b> and casts a\nbright coloured light (~9 m), making nearby <b>hazards + ores</b>\nglow through the rock. Burns for <b>4 minutes</b>.";
                case ItemKind.Dynamite:
                    return "Grab to light a <b>3 s fuse</b>, then throw it at an ore cluster.\nHeavy mining damage to every ore node in 3 m.";
                case ItemKind.NightVision:
                    return "Secret reward for completing all 6 Zone Mining Mastery quotas.\nGrab it and hold it to your head to wear it. Grants <b>amplified low-light vision</b>\n(green-tinted) in Zones 1-5. Zone 6 and the Kraken Caves stay pitch-black.";
                case ItemKind.KrakenKey:
                    return "Forged from your hard-mined ores. Costs <b>$" + GarMonkz.Mining.SoldOreTracker.KrakenKeyCost.ToString("N0") +
                        "</b> to pour.\nRequires <b>50+ Zone 1-5 ores</b> and <b>25+ Zone 6 ores</b> sold.\nGrip it, carry it to the chained Kraken Caves Door under Zone 6's end platform\nand present it to the padlock. <b>One-time forge.</b>";
                default:
                    return "Floats at your shoulder. Hold chunks near it to shrink + store them (<b>10 slots</b>).\nPress its red arrow button to auto-sell at the Hub.";
            }
        }

        /// <summary>Dark text on light badges, white text on dark ones.</summary>
        private static Color Contrast(Color bg) => (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) > 0.55f ? new Color(0.05f, 0.06f, 0.09f) : Color.white;

        private static string BadgeText(ItemKind k, int lvl) => k == ItemKind.Pickaxe ? "T" + lvl : k == ItemKind.Backpack ? "Lv" + lvl : k == ItemKind.Headlamp ? "HL" + lvl : k == ItemKind.Dynamite ? "TNT" : k == ItemKind.Lantern ? "LTN" : k == ItemKind.OmniWatch ? "OMNI" : k == ItemKind.Scanner ? "SCN" : k == ItemKind.NightVision ? "NVG" : k == ItemKind.KrakenKey ? "KEY" : "DRN";

        private static Color BadgeColor(ItemKind k, int lvl)
        {
            switch (k)
            {
                case ItemKind.Pickaxe: return TierColors[Mathf.Clamp(lvl - 1, 0, TierColors.Length - 1)];
                case ItemKind.Backpack: return Color.Lerp(new Color(0.55f, 0.32f, 0.16f), new Color(0.95f, 0.7f, 0.35f), (lvl - 1) / 3f);
                case ItemKind.Headlamp: return Color.Lerp(new Color(0.95f, 0.8f, 0.35f), new Color(1f, 0.98f, 0.85f), (lvl - 1) / 2f);
                case ItemKind.Dynamite: return new Color(0.9f, 0.15f, 0.1f);
                case ItemKind.Lantern: return new Color(0.45f, 0.95f, 1f);
                case ItemKind.OmniWatch: return new Color(0.9f, 0.35f, 1f);
                case ItemKind.Scanner: return new Color(0.2f, 1f, 0.7f);
                case ItemKind.NightVision: return new Color(0.1f, 0.9f, 0.3f);
                case ItemKind.KrakenKey: return new Color(1f, 0.75f, 0.2f);
                default: return Cyan;
            }
        }

        /// <summary>
        /// Reclaim = owned, but the physical item is gone (not worn, not in a hand, not in the world): free re-dispense.
        /// Rebuy = already unlocked: buy another one at the normal price any time (dropped a pickaxe down a chasm, lost a
        /// bag...). The Tier 1 Wooden Pickaxe is always free. Nothing is ever locked just because it was bought before.
        /// </summary>
        private enum State { Buyable, CantAfford, Owned, Locked, Reclaim, Rebuy }

        /// <summary>Unique gadgets get "REPLACE", tiered gear "BUY AGAIN".</summary>
        private static bool IsUnique(ItemKind k) => k == ItemKind.Drone || k == ItemKind.OmniWatch || k == ItemKind.Scanner || k == ItemKind.NightVision || k == ItemKind.KrakenKey;
        private static string AgainWord(ItemKind k) => IsUnique(k) ? "REPLACE" : "BUY AGAIN";

        private const string ReclaimReason = "Lost it? Re-dispense it for FREE";

        private State StateOf(Item it, out int price, out string reason)
        {
            price = 0; reason = "";
            if (economy == null) { reason = "Offline"; return State.Locked; }
            switch (it.kind)
            {
                case ItemKind.Pickaxe:
                    price = economy.PickaxeCostForTier(it.level);
                    if (economy.PickaxeTier >= it.level)
                    {
                        if (it.level == economy.PickaxeTier && dispenser != null && !dispenser.HasGear<PickaxeItem>(it.level)) { price = 0; reason = ReclaimReason; return State.Reclaim; }
                        return Again(it, price, (economy.EquippedPickaxeTier == it.level ? "In your hand" : "Unlocked") + " · buy a spare / replacement", out reason);
                    }
                    if (economy.PickaxeTier < it.level - 1) { reason = "Get Tier " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Backpack:
                    price = economy.BackpackCostForLevel(it.level);
                    if (economy.OwnedBackpackLevel >= it.level)
                    {
                        if (it.level == economy.OwnedBackpackLevel && economy.BackpackLevel != it.level && dispenser != null && !dispenser.HasGear<BackpackItem>(it.level)) { price = 0; reason = ReclaimReason; return State.Reclaim; }
                        return Again(it, price, (economy.BackpackLevel == it.level ? "Wearing it" : "Unlocked") + " · buy a replacement bag", out reason);
                    }
                    if (economy.OwnedBackpackLevel < it.level - 1) { reason = "Buy Level " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Headlamp:
                    if (headlamp == null) { reason = "Headlamp missing"; return State.Locked; }
                    price = headlamp.CostForLevel(it.level);
                    if (headlamp.OwnedLevel >= it.level)
                    {
                        if (it.level == headlamp.OwnedLevel && headlamp.Level != it.level && dispenser != null && !dispenser.HasGear<HeadlampItem>(it.level)) { price = 0; reason = ReclaimReason; return State.Reclaim; }
                        return Again(it, price, (headlamp.Level == it.level ? "Wearing it" : "Unlocked") + " · buy a replacement lamp", out reason);
                    }
                    if (headlamp.OwnedLevel < it.level - 1) { reason = "Buy Level " + (it.level - 1) + " first"; return State.Locked; }
                    break;
                case ItemKind.Scanner:
                    price = scannerCost;
                    if (scannerPrefab == null) { reason = "Out of stock"; return State.Locked; }
                    if (economy.HasScanner) return Again(it, price, "Owned · replace it if it's lost", out reason);
                    break;
                case ItemKind.Dynamite:
                    price = dynamiteCost;
                    break;
                case ItemKind.Lantern:
                    price = lanternCost;
                    if (lanternPrefab == null) { reason = "Out of stock"; return State.Locked; }
                    break;
                case ItemKind.OmniWatch:
                    price = watchCost;
                    if (watchPrefab == null) { reason = "Out of stock"; return State.Locked; }
                    if (OmniWatchSave.Owned)
                    {
                        if (!OmniWatchSave.Worn && dispenser != null && !dispenser.HasGear<WatchItem>(1)) { price = 0; reason = ReclaimReason; return State.Reclaim; }
                        return Again(it, price, (OmniWatchSave.Worn ? "On your left wrist" : "Owned") + " · replace it if it's lost", out reason);
                    }
                    break;
                case ItemKind.NightVision:
                    price = 0;
                    if (nvPrefab == null) { reason = "Out of stock"; return State.Locked; }
                    if (NightVisionGoggles.IsOwned)
                    {
                        if (!NightVisionGoggles.IsWorn && dispenser != null && !dispenser.HasGear<NightVisionGoggles>(1))
                        { price = 0; reason = ReclaimReason; return State.Reclaim; }
                        reason = NightVisionGoggles.IsWorn ? "Wearing it" : "Owned";
                        return State.Owned;
                    }
                    reason = "Secret reward — yours to keep!";
                    break; // price=0 → State.Buyable
                case ItemKind.KrakenKey:
                    price = GarMonkz.Mining.SoldOreTracker.KrakenKeyCost;
                    // No krakenKeyPrefab check: the shop will build a procedural key at forge time if none is assigned.
                    var sot = GarMonkz.Mining.SoldOreTracker.Instance;
                    if (sot == null) { reason = "Forge offline"; return State.Locked; }
                    if (sot.KeyForged)
                    {
                        reason = sot.KeyConsumed ? "Door unsealed — key spent" : "Already forged — bring it to the chained door";
                        return State.Owned;
                    }
                    if (!sot.QuotasMet)
                    {
                        reason = "Sold-ore quota not met";
                        return State.Locked;
                    }
                    break;
                default:
                    price = droneCost;
                    if (economy.HasDrone) return Again(it, price, "Owned · a new core recalls your drone to you", out reason);
                    break;
            }
            if (economy.Money < price) { reason = "Need $" + (price - economy.Money).ToString("N0") + " more"; return State.CantAfford; }
            reason = price == 0 ? "FREE - hold to claim" : "Ready to buy";
            return State.Buyable;
        }

        /// <summary>Already unlocked: buyable again at the normal price (or "need $X" if you can't afford it).</summary>
        private State Again(Item it, int price, string why, out string reason)
        {
            if (economy.Money < price) { reason = "Need $" + (price - economy.Money).ToString("N0") + " more to " + AgainWord(it.kind).ToLowerInvariant(); return State.CantAfford; }
            reason = why;
            return State.Rebuy;
        }

        // ---------------- per frame ----------------
        private void Update()
        {
            HandleList();
            HandlePads();
            HandleHold();
            if (statusFlashUntil > 0f && Time.time > statusFlashUntil) { statusFlashUntil = 0f; RefreshDetails(); }
            // Gear lying in the world can be lost / picked up without an economy event: re-check reclaim states now and then.
            if (Time.time >= nextGearRefresh) { nextGearRefresh = Time.time + 1f; RefreshAll(); }
        }

        private float nextGearRefresh;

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

            if (tip != null && !needRelease && (state == State.Buyable || state == State.Reclaim || state == State.Rebuy))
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
                if (tip != null && !needRelease && state != State.Buyable && state != State.Reclaim && state != State.Rebuy && Time.time - lastDeny > 0.8f)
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
            var state = StateOf(it, out int price, out _);
            bool reclaim = state == State.Reclaim;
            bool again = state == State.Rebuy;
            bool routedToForge = false; // true when the item will arrive after the Crucible + Anvil mini-game
            if (dispenser == null) { Flash("<color=#FF6A5A>Dispenser offline</color>"); return; }
            switch (it.kind)
            {
                // Gear is never put onto the player: it drops out of the chute and has to be picked up.
                case ItemKind.Pickaxe:
                    ok = reclaim || (again ? economy.TrySpend(price) : economy.TryBuyPickaxe(it.level));
                    if (ok)
                    {
                        int tier = it.level;
                        if (!reclaim && tier >= 2 && TryRouteThroughForge(BuildPickaxeRecipe(tier), () => dispenser.DispensePickaxe(tier)))
                        { routedToForge = true; break; } // handoff — station dispenses after the mini-game
                        dispenser.DispensePickaxe(tier);
                    }
                    break;
                case ItemKind.Backpack:
                    ok = reclaim || (again ? economy.TrySpend(price) : economy.TryBuyBackpack(it.level));
                    if (ok) dispenser.DispenseBackpack(it.level);
                    break;
                case ItemKind.Headlamp:
                    ok = headlamp != null && (reclaim || (again ? economy.TrySpend(price) : headlamp.TryPurchase(it.level, economy)));
                    if (ok)
                    {
                        int lvl = it.level;
                        if (!reclaim && TryRouteThroughForge(BuildHeadlampRecipe(lvl), () => dispenser.DispenseHeadlamp(lvl)))
                        { routedToForge = true; break; }
                        dispenser.DispenseHeadlamp(lvl);
                    }
                    break;
                case ItemKind.Scanner:
                    ok = dispenser != null && scannerPrefab != null && economy.TrySpend(scannerCost);
                    if (ok) { economy.MarkScannerOwned(); dispenser.Dispense(scannerPrefab); }
                    break;
                case ItemKind.Dynamite:
                    ok = dispenser != null && dynamitePrefab != null && economy.TrySpend(dynamiteCost);
                    if (ok) dispenser.Dispense(dynamitePrefab);
                    break;
                case ItemKind.Lantern:
                    ok = dispenser != null && lanternPrefab != null && economy.TrySpend(lanternCost);
                    if (ok) dispenser.Dispense(lanternPrefab);
                    break;
                case ItemKind.OmniWatch:
                    ok = watchPrefab != null && (reclaim || ((again || !OmniWatchSave.Owned) && economy.TrySpend(watchCost)));
                    if (ok) { OmniWatchSave.SetOwned(); dispenser.DispenseTyped(watchPrefab, typeof(WatchItem), 1); }
                    break;
                case ItemKind.NightVision:
                    ok = nvPrefab != null && (!NightVisionGoggles.IsOwned || reclaim);
                    if (ok) { NightVisionGoggles.SetOwned(); dispenser.DispenseTyped(nvPrefab, typeof(NightVisionGoggles), 1); }
                    break;
                case ItemKind.KrakenKey:
                {
                    var sot = GarMonkz.Mining.SoldOreTracker.Instance;
                    ok = sot != null && !sot.KeyForged && sot.QuotasMet
                        && economy.TrySpend(GarMonkz.Mining.SoldOreTracker.KrakenKeyCost);
                    if (ok)
                    {
                        sot.MarkKeyForged();
                        System.Action dispense = () =>
                        {
                            if (krakenKeyPrefab != null)
                                dispenser.Dispense(krakenKeyPrefab);
                            else
                                dispenser.Dispense(BuildRuntimeKeyTemplate(), go => go.SetActive(true));
                            OnMasteryChanged(); // hide the row now that the key has been forged
                        };
                        if (TryRouteThroughForge(BuildKrakenKeyRecipe(), dispense))
                        { routedToForge = true; break; }
                        dispense();
                    }
                    break;
                }
                default:
                    ok = dispenser != null && droneCorePrefab != null && (again ? economy.TrySpend(droneCost) : economy.TryBuyDrone(droneCost));
                    if (ok) dispenser.Dispense(droneCorePrefab);
                    break;
            }
            if (!ok) { Flash("<color=#FF6A5A>Purchase failed</color>"); return; }

            Purchases++;
            MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.9f);
            if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);
            if (routedToForge)
            {
                // Forging-station handoff already flashed its own "Forging..." message; just move selection along.
                if (!again && !reclaim) SelectNextUseful();
                RefreshAll();
                return;
            }
            string hint = it.kind == ItemKind.Pickaxe ? "Grip it to hold · grip again to drop"
                        : it.kind == ItemKind.Backpack ? "Put it over your shoulder to wear it"
                        : it.kind == ItemKind.Headlamp ? "Hold it to your head to wear it"
                        : it.kind == ItemKind.Lantern ? "Throw it - it sticks to rock and lights the dark"
                        : it.kind == ItemKind.OmniWatch ? "Bring it to your LEFT wrist to wear it"
                        : it.kind == ItemKind.NightVision ? "Hold it to your head to activate Night Vision"
                        : it.kind == ItemKind.KrakenKey ? "Grip it and bring it to the padlock on the chained Kraken Door"
                        : "Grab it from the tray";
            string verb = reclaim ? "Re-dispensed " : again ? (IsUnique(it.kind) ? "Replacement " : "Bought another ") : "Purchased ";
            if (again && it.kind == ItemKind.Drone) hint = "Grab the core - your drone flies back to you";
            Flash("<color=#7CFC00>" + verb + what + "!\nCollect it from the chute below.</color>\n<size=80%>" + hint + "</size>");
            FloatingPopup.Show(reclaim ? "Re-dispensed!" : again ? (IsUnique(it.kind) ? "Replaced!" : "Bought again!") : "Purchased!", holdPad.transform.position + holdPad.transform.forward * -0.05f + Vector3.up * 0.1f, new Color(0.5f, 1f, 0.5f), 0.05f, 1.2f);
            // first-time unlocks move on to the next thing to buy; re-buys stay on the item
            if (!again && !reclaim && it.kind != ItemKind.Dynamite && it.kind != ItemKind.Scanner && it.kind != ItemKind.Lantern) SelectNextUseful();
            RefreshAll();
        }

        /// <summary>
        /// Fallback: if the designer hasn't assigned an <see cref="OreForgedKrakenKey"/> prefab, build a disabled
        /// in-scene template that <see cref="ShopDispenser.Dispense"/> can Instantiate from (its Awake rebuilds the
        /// full mesh procedurally on every clone, so the template itself never needs to be visible).
        /// </summary>
        private GameObject runtimeKeyTemplate;
        private GameObject BuildRuntimeKeyTemplate()
        {
            if (runtimeKeyTemplate != null) return runtimeKeyTemplate;
            var go = new GameObject("OreForgedKrakenKey (Runtime Template)");
            go.SetActive(false); // deactivate BEFORE adding components so OreForgedKrakenKey.Awake doesn't run on the template itself
            go.AddComponent<Rigidbody>();
            go.AddComponent<OreForgedKrakenKey>();
            go.transform.SetParent(transform, false);
            runtimeKeyTemplate = go;
            return go;
        }

        /// <summary>
        /// If a physical Crucible + Anvil forging station is available and idle, kicks off the recipe and routes the
        /// final dispense through the station's completion callback. Returns true if the shop handed the item off.
        /// </summary>
        private bool TryRouteThroughForge(GarMonkz.Mining.ForgingRecipe recipe, System.Action dispense)
        {
            var station = forgingStation != null ? forgingStation : GarMonkz.Mining.ForgingStation.Instance;
            if (station == null || station.IsBusy || recipe == null) return false;
            recipe.OnComplete = dispense;
            recipe.OnCancel = () => Flash("<color=#FF9A7A>Forging cancelled</color>");
            if (!station.BeginRecipe(recipe)) return false;
            Flash("<color=#FFD36A>Forging " + recipe.displayName + "...\n<size=80%>Drop the ores into the crucible + strike the anvil 3x</size></color>");
            return true;
        }

        private GarMonkz.Mining.ForgingRecipe BuildPickaxeRecipe(int tier)
        {
            // Basic ingredient: tier chunks of raw Ore. Higher tiers also need a signature rare ore type.
            var ores = new System.Collections.Generic.List<(GarMonkz.Mining.ChunkType, int)>();
            ores.Add((GarMonkz.Mining.ChunkType.Ore, Mathf.Max(1, tier)));
            GarMonkz.Mining.ChunkType? rare = null;
            switch (tier)
            {
                case 3: rare = GarMonkz.Mining.ChunkType.GoldenShard; break;
                case 4: rare = GarMonkz.Mining.ChunkType.Emerald; break;
                case 5: rare = GarMonkz.Mining.ChunkType.RubyMagmaCore; break;
                case 6: rare = GarMonkz.Mining.ChunkType.VoidObsidian; break;
                case 7: rare = GarMonkz.Mining.ChunkType.PrismaticStarCore; break;
            }
            if (rare.HasValue) ores.Add((rare.Value, 1));
            return new GarMonkz.Mining.ForgingRecipe
            {
                displayName = "Ore-Forged Pickaxe · Tier " + tier,
                description = "Pour the ores. Shape the head.",
                oreTypes = ores.ConvertAll(o => o.Item1).ToArray(),
                oreCounts = ores.ConvertAll(o => o.Item2).ToArray(),
                blankColor = GarMonkz.Mining.CaveGlowFX.ColorFor(rare ?? GarMonkz.Mining.ChunkType.Ore),
            };
        }

        private GarMonkz.Mining.ForgingRecipe BuildHeadlampRecipe(int level)
        {
            // Material Headlamps are driven by Glowing Crystals.
            int need = Mathf.Max(2, level * 2);
            return new GarMonkz.Mining.ForgingRecipe
            {
                displayName = "Material Headlamp · Lv " + level,
                description = "Fuse the crystals. Shape the lens.",
                oreTypes = new[] { GarMonkz.Mining.ChunkType.GlowingCrystal },
                oreCounts = new[] { need },
                blankColor = GarMonkz.Mining.CaveGlowFX.ColorFor(GarMonkz.Mining.ChunkType.GlowingCrystal),
            };
        }

        private GarMonkz.Mining.ForgingRecipe BuildKrakenKeyRecipe()
        {
            return new GarMonkz.Mining.ForgingRecipe
            {
                displayName = "Ore-Forged Kraken Key",
                description = "Melt every endgame ore. Crown the key.",
                oreTypes = new[]
                {
                    GarMonkz.Mining.ChunkType.VoidObsidian,
                    GarMonkz.Mining.ChunkType.PrismaticStarCore,
                    GarMonkz.Mining.ChunkType.RiftCore,
                },
                oreCounts = new[] { 1, 1, 1 },
                blankColor = new Color(0.9f, 0.75f, 0.2f),
            };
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
                              : s == State.Reclaim ? "<color=#7FDBFF>RECLAIM</color>"
                              : s == State.Rebuy ? "<color=#7FDBFF><size=62%>" + AgainWord(it.kind) + "</size> " + (price == 0 ? "FREE" : "$" + price.ToString("N0")) + "</color>"
                              : price == 0 ? "<color=#7CFC00>FREE</color>"
                              : (s == State.CantAfford ? "<color=#FF8A7A>$" : "<color=#FFE07A>$") + price.ToString("N0") + "</color>";
                var bc = BadgeColor(it.kind, it.level);
                it.badge.color = s == State.Locked ? Color.Lerp(bc, new Color(0.2f, 0.22f, 0.26f), 0.65f) : bc;
            }
            if (moneyText != null) moneyText.text = "<color=#7CFC00>$" + economy.Money.ToString("N0") + "</color>   <size=70%>"
                + (economy.EquippedPickaxeTier > 0 ? "Holding T" + economy.EquippedPickaxeTier + " Pickaxe" : "Hands empty")
                + "  ·  " + (economy.HasBackpack ? "Bag Lv" + economy.BackpackLevel + " (" + economy.BagCount + "/" + economy.BagCapacity + ")" : "No bag")
                + (headlamp != null && headlamp.IsOwned ? "  ·  Lamp Lv" + headlamp.Level : "") + "</size>";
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
            if (detailPrice != null) detailPrice.text = s == State.Owned ? "<color=#7CFC00>OWNED</color>" : s == State.Reclaim ? "<color=#7FDBFF>FREE</color>"
                : price == 0 ? "<color=#7CFC00>FREE</color>" : "$" + price.ToString("N0");
            if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash
                : s == State.Buyable || s == State.Reclaim ? "<color=#7CFC00>" + reason + "</color>" : s == State.Rebuy ? "<color=#7FDBFF>" + reason + "</color>"
                : s == State.Owned ? "<color=#9AA0AA>" + reason + "</color>" : "<color=#FF8A7A>" + reason + "</color>";
            if (holdLabel != null) holdLabel.text = s == State.Reclaim ? "HOLD TO RE-DISPENSE" : s == State.Buyable ? (price == 0 ? "HOLD TO CLAIM" : "HOLD TO BUY")
                : s == State.Rebuy ? "HOLD TO " + AgainWord(it.kind) + (price == 0 ? " (FREE)" : "")
                : s == State.Owned ? "OWNED" : s == State.Locked ? "LOCKED" : "NEED $" + (price - economy.Money).ToString("N0");
            if (holdBackground != null) holdBackground.color = s == State.Buyable || s == State.Reclaim ? new Color(0.05f, 0.45f, 0.55f, 0.95f)
                : s == State.Rebuy ? new Color(0.12f, 0.3f, 0.6f, 0.95f) : new Color(0.2f, 0.22f, 0.26f, 0.9f);
        }
    }
}
