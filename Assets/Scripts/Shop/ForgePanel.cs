namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// VR poke-zone Forge Panel at the Cosmetics Outpost.
    /// Lists 7 Pickaxe skins + 7 Headlamp skins; poke to select, hold to forge.
    /// Requires ore of the matching type AND cash. Applies the skin immediately on purchase.
    /// </summary>
    public class ForgePanel : MonoBehaviour
    {
        [Header("Catalog")]
        [SerializeField] private UnityEngine.UI.ScrollRect scrollRect;
        [SerializeField] private RectTransform listViewport;
        [SerializeField] private RectTransform listContent;
        [SerializeField] private RectTransform rowTemplate;
        [SerializeField] private PokeZone listZone;

        [Header("Details")]
        [SerializeField] private TMP_Text detailName;
        [SerializeField] private TMP_Text detailCost;
        [SerializeField] private TMP_Text detailStatus;
        [SerializeField] private TMP_Text moneyText;

        [Header("Hold to Forge")]
        [SerializeField] private PokeZone holdPad;
        [SerializeField] private UnityEngine.UI.Image holdFill;
        [SerializeField] private TMP_Text holdLabel;
        [SerializeField] private AudioSource holdAudio;
        [SerializeField] private float holdSeconds = 1.2f;
        [SerializeField] private float drainSeconds = 0.4f;

        // ---- item list ----

        private enum SkinType { Pickaxe, Headlamp }

        private class SkinItem
        {
            public SkinType kind;
            public ForgedGearSave.ForgeMaterial material;
            public RectTransform row;
            public UnityEngine.UI.Image highlight;
            public TMP_Text nameLabel, costLabel;
        }

        private System.Collections.Generic.List<SkinItem> items = new System.Collections.Generic.List<SkinItem>();
        private PlayerEconomyManager economy;
        private int selected;
        private float holdProgress;
        private bool needRelease;
        private float lastDeny = float.NegativeInfinity;
        private float statusFlashUntil;

        // list touch state
        private PokeTip listTip;
        private Vector3 lastTouchWorld;
        private Vector3 touchStartLocal;
        private float touchStartScroll;
        private bool dragging;
        private const float DragThreshold = 15f;

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            if (economy != null) economy.Changed += RefreshAll;
            BuildCatalog();
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (economy != null) economy.Changed -= RefreshAll;
        }

        // ---- build catalog ----

        private void BuildCatalog()
        {
            for (int i = listContent.childCount - 1; i >= 0; i--)
            {
                var c = listContent.GetChild(i);
                if (c != rowTemplate) Destroy(c.gameObject);
            }
            items.Clear();
            rowTemplate.gameObject.SetActive(false);

            foreach (ForgedGearSave.ForgeMaterial mat in System.Enum.GetValues(typeof(ForgedGearSave.ForgeMaterial)))
            {
                if (mat == ForgedGearSave.ForgeMaterial.None) continue;
                AddRow(SkinType.Pickaxe,  mat);
                AddRow(SkinType.Headlamp, mat);
            }
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);
        }

        private void AddRow(SkinType kind, ForgedGearSave.ForgeMaterial mat)
        {
            var row = (RectTransform)Instantiate(rowTemplate, listContent);
            row.gameObject.SetActive(true);
            row.name = "Row_" + kind + "_" + mat;

            var item = new SkinItem
            {
                kind = kind,
                material = mat,
                row  = row,
                highlight = row.Find("Highlight").GetComponent<UnityEngine.UI.Image>(),
                nameLabel = row.Find("Name").GetComponent<TMP_Text>(),
                costLabel = row.Find("Price").GetComponent<TMP_Text>(),
            };

            item.nameLabel.text = ForgedGearSave.MaterialName(mat) + " " + (kind == SkinType.Pickaxe ? "Pickaxe" : "Headlamp");
            item.costLabel.text = CostLabel(mat);

            // badge colour tint
            var accent = row.Find("Accent")?.GetComponent<UnityEngine.UI.Image>();
            if (accent != null) accent.color = ForgedGearSave.MaterialColor(mat);

            items.Add(item);
        }

        private static string CostLabel(ForgedGearSave.ForgeMaterial mat)
            => ForgedGearSave.OreCost(mat) + "× " + ForgedGearSave.MaterialName(mat) + " + $" + ForgedGearSave.CashCost(mat);

        // ---- Update ----

        private void Update()
        {
            HandleList();
            HandleHold();
            if (statusFlashUntil > 0f && Time.time > statusFlashUntil) { statusFlashUntil = 0f; RefreshDetails(); }
        }

        // ---- list poke ----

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
                var local = listViewport.InverseTransformPoint(tip.Position);
                float dy = local.y - touchStartLocal.y;
                if (!dragging && Mathf.Abs(dy) > DragThreshold) dragging = true;
                if (dragging) SetScroll(touchStartScroll + dy);
            }
            else if (tip == null && listTip != null)
            {
                if (!dragging) TapAt(lastTouchWorld);
                listTip = null; dragging = false;
            }
        }

        private void SetScroll(float offset)
        {
            float max = Mathf.Max(0f, listContent.rect.height - listViewport.rect.height);
            var p = listContent.anchoredPosition;
            p.y = Mathf.Clamp(offset, 0f, max);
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

        private void Select(int index)
        {
            if (index < 0 || index >= items.Count) return;
            if (selected != index) holdProgress = 0f;
            selected = index;
            MiningFeedback.Play(MiningSound.Click, items[index].row.position, 0.5f);
            RefreshAll();
        }

        // ---- hold-to-forge ----

        private void HandleHold()
        {
            var tip = holdPad != null ? holdPad.Active : null;
            if (tip == null) needRelease = false;

            bool canForge = items.Count > 0 && CanForge(items[selected]);

            if (tip != null && !needRelease && canForge)
            {
                holdProgress = Mathf.Min(1f, holdProgress + Time.deltaTime / holdSeconds);
                if (holdAudio != null)
                {
                    if (!holdAudio.isPlaying) { holdAudio.clip = MiningFeedback.GetClip(MiningSound.HoldTone); holdAudio.loop = true; holdAudio.Play(); }
                    holdAudio.pitch  = Mathf.Lerp(0.8f, 1.9f, holdProgress);
                    holdAudio.volume = Mathf.Lerp(0.25f, 0.6f, holdProgress);
                }
                if (holdProgress >= 1f) { CompletePurchase(); holdProgress = 0f; needRelease = true; }
            }
            else
            {
                if (tip != null && !needRelease && !canForge && Time.time - lastDeny > 0.8f)
                {
                    lastDeny = Time.time;
                    MiningFeedback.Play(MiningSound.Deny, holdPad.transform.position, 0.5f);
                    tip.Pulse(0.2f, 0.1f);
                }
                holdProgress = Mathf.Max(0f, holdProgress - Time.deltaTime / drainSeconds);
                if (holdAudio != null && holdAudio.isPlaying && holdProgress <= 0f) holdAudio.Stop();
                if (holdAudio != null && holdAudio.isPlaying) holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
            }

            if (holdFill != null) holdFill.rectTransform.anchorMax = new Vector2(holdProgress, 1f);
        }

        private bool CanForge(SkinItem it)
        {
            bool owned = it.kind == SkinType.Pickaxe
                ? ForgedGearSave.IsOwnedPickaxe(it.material)
                : ForgedGearSave.IsOwnedHeadlamp(it.material);
            if (owned) return true; // owned → equip/unequip via hold pad

            if (economy == null) return false;
            ChunkType ore = ForgedGearSave.OreType(it.material);
            return economy.HasEnoughOre(ore, ForgedGearSave.OreCost(it.material))
                && economy.Money >= ForgedGearSave.CashCost(it.material);
        }

        private void CompletePurchase()
        {
            if (items.Count == 0) return;
            var it = items[selected];

            bool alreadyOwned = it.kind == SkinType.Pickaxe
                ? ForgedGearSave.IsOwnedPickaxe(it.material)
                : ForgedGearSave.IsOwnedHeadlamp(it.material);

            if (alreadyOwned)
            {
                // equip / deactivate toggle
                EquipSkin(it);
                MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.9f);
                Flash("<color=#7CFC00>Skin equipped!</color>");
                RefreshAll();
                return;
            }

            if (!CanForge(it)) { Flash("<color=#FF6A5A>Not enough materials</color>"); return; }

            ChunkType ore = ForgedGearSave.OreType(it.material);
            if (!economy.TrySpendOre(ore, ForgedGearSave.OreCost(it.material))
             || !economy.TrySpend(ForgedGearSave.CashCost(it.material)))
            {
                Flash("<color=#FF6A5A>Forge failed</color>");
                return;
            }

            if (it.kind == SkinType.Pickaxe) ForgedGearSave.MarkOwnedPickaxe(it.material);
            else                              ForgedGearSave.MarkOwnedHeadlamp(it.material);

            EquipSkin(it);
            MiningFeedback.Play(MiningSound.Furnace, holdPad.transform.position, 0.9f);
            if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);

            string label = ForgedGearSave.MaterialName(it.material) + " "
                         + (it.kind == SkinType.Pickaxe ? "Pickaxe" : "Headlamp") + " forged!";
            Flash("<color=#FFD700>" + label + "</color>");
            RefreshAll();
        }

        private void EquipSkin(SkinItem it)
        {
            if (it.kind == SkinType.Pickaxe)
            {
                bool isActive = ForgedGearSave.ActivePickaxeSkin == it.material;
                ForgedGearSave.ActivePickaxeSkin = isActive ? ForgedGearSave.ForgeMaterial.None : it.material;
                // notify living PickaxeVisual instances
                foreach (var pv in FindObjectsByType<PickaxeVisual>(FindObjectsSortMode.None))
                    pv.ApplyForgeSkin();
            }
            else
            {
                bool isActive = ForgedGearSave.ActiveHeadlampSkin == it.material;
                ForgedGearSave.ActiveHeadlampSkin = isActive ? ForgedGearSave.ForgeMaterial.None : it.material;
            }
        }

        // ---- refresh UI ----

        private void RefreshAll()
        {
            RefreshList();
            RefreshDetails();
            if (moneyText != null && economy != null) moneyText.text = "$" + economy.Money;
            if (holdLabel != null && items.Count > 0)
            {
                var it = items[selected];
                bool owned = it.kind == SkinType.Pickaxe
                    ? ForgedGearSave.IsOwnedPickaxe(it.material)
                    : ForgedGearSave.IsOwnedHeadlamp(it.material);
                bool active = it.kind == SkinType.Pickaxe
                    ? ForgedGearSave.ActivePickaxeSkin == it.material
                    : ForgedGearSave.ActiveHeadlampSkin == it.material;
                holdLabel.text = owned ? (active ? "HOLD TO UNEQUIP" : "HOLD TO EQUIP") : "HOLD TO FORGE";
            }
        }

        private void RefreshList()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool owned = it.kind == SkinType.Pickaxe
                    ? ForgedGearSave.IsOwnedPickaxe(it.material)
                    : ForgedGearSave.IsOwnedHeadlamp(it.material);
                bool active = it.kind == SkinType.Pickaxe
                    ? ForgedGearSave.ActivePickaxeSkin == it.material
                    : ForgedGearSave.ActiveHeadlampSkin == it.material;

                bool sel = i == selected;
                if (it.highlight != null)
                    it.highlight.color = sel ? new Color(1f, 0.85f, 0.3f, 0.9f) : new Color(0f, 0f, 0f, 0f);

                string status = active ? " [ON]" : owned ? " [owned]" : "";
                it.nameLabel.text = ForgedGearSave.MaterialName(it.material) + " "
                    + (it.kind == SkinType.Pickaxe ? "Pickaxe" : "Headlamp") + status;
            }
        }

        private void RefreshDetails()
        {
            if (items.Count == 0) return;
            var it = items[selected];
            bool owned = it.kind == SkinType.Pickaxe
                ? ForgedGearSave.IsOwnedPickaxe(it.material)
                : ForgedGearSave.IsOwnedHeadlamp(it.material);

            if (detailName != null)
                detailName.text = ForgedGearSave.MaterialName(it.material) + " "
                    + (it.kind == SkinType.Pickaxe ? "Pickaxe Skin" : "Headlamp Skin");

            if (detailCost != null)
                detailCost.text = owned ? "Owned — tap hold pad to equip/unequip" : CostLabel(it.material);

            if (detailStatus != null)
            {
                if (statusFlashUntil > Time.time)
                    detailStatus.text = statusFlash;
                else if (owned)
                    detailStatus.text = "";
                else if (economy == null)
                    detailStatus.text = "Economy not loaded";
                else
                {
                    ChunkType ore = ForgedGearSave.OreType(it.material);
                    int have = economy.StoredCount(ore);
                    int need = ForgedGearSave.OreCost(it.material);
                    int cash = ForgedGearSave.CashCost(it.material);
                    detailStatus.text = (have < need || economy.Money < cash)
                        ? string.Format("<color=#FF6A5A>Need {0}x {1} ore + ${2}</color>",
                            need, ForgedGearSave.MaterialName(it.material), cash)
                        : "<color=#7CFC00>Ready to forge!</color>";
                }
            }
        }

        private void Flash(string msg)
        {
            statusFlash = msg;
            statusFlashUntil = Time.time + 2.5f;
            RefreshDetails();
        }

        private string statusFlash;
    }
}
