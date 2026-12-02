namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// A standalone craft kiosk for the Crystal Zip-Tether gauntlet. Drop it next to the In-Mine
    /// Shop's Anvil Forge: pressing the big crystal button charges the player's money and hands the
    /// recipe off to the <see cref="ForgingStation"/>. When the player finishes the melt-and-strike
    /// mini-game, the kiosk spawns a fresh <see cref="CrystalZipTether"/> gauntlet on the dispenser
    /// slide so it can be grabbed just like a pickaxe.
    ///
    /// The kiosk gates purchase on two checks:
    ///   1) the player has forged the Ore-Forged Kraken Key (i.e. they have reached the endgame);
    ///   2) they have at least <see cref="price"/> Money.
    ///
    /// Attach this component to a GameObject with a <see cref="PhysicalButton"/> child or let the
    /// kiosk build a procedural one at Awake.
    /// </summary>
    public class CrystalZipTetherKiosk : MonoBehaviour
    {
        [Header("Price")]
        [SerializeField, Min(0)] private int price = 10000;
        [Tooltip("PlayerPrefs key written when the kraken key has been forged (default matches KrakenCavesDoor).")]
        [SerializeField] private string endgameUnlockKey = "GarMonkz.KrakenKey.Forged";

        [Header("Recipe")]
        [SerializeField] private int crystalCount = 6;
        [SerializeField] private int voidCount = 2;
        [SerializeField] private int prismaticCount = 1;

        [Header("UI")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text titleText;

        [Header("Dispense")]
        [Tooltip("Prefab dispensed when the recipe completes. If null, a runtime template is built.")]
        [SerializeField] private CrystalZipTether tetherPrefab;

        [Header("Procedural kiosk visual (if no button / sign is set up)")]
        [SerializeField] private Color crystalColor = new Color(0.55f, 0.95f, 1f);

        private PhysicalButton button;
        private CrystalZipTether runtimeTemplate;

        private void Awake()
        {
            BuildProceduralKioskIfMissing();
            if (button != null) button.onPressed.AddListener(OnKioskPressed);
            RefreshStatus(null);
        }

        private void OnDestroy()
        {
            if (button != null) button.onPressed.RemoveListener(OnKioskPressed);
        }

        private void OnKioskPressed()
        {
            // Gate 1 — endgame unlock.
            if (!PlayerPrefs.HasKey(endgameUnlockKey) || PlayerPrefs.GetInt(endgameUnlockKey, 0) <= 0)
            {
                RefreshStatus("<color=#FF8A7A>Forge the Ore-Forged Kraken Key first</color>");
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
                return;
            }

            // Gate 2 — money.
            var economy = PlayerEconomyManager.Instance;
            if (economy == null)
            {
                RefreshStatus("<color=#FF8A7A>Economy offline</color>");
                return;
            }
            if (economy.Money < price)
            {
                RefreshStatus("<color=#FF8A7A>$" + (price - economy.Money).ToString("N0") + " short</color>");
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
                return;
            }

            // Gate 3 — forging station free.
            var station = ForgingStation.Instance;
            if (station == null || station.IsBusy)
            {
                RefreshStatus("<color=#FFE07A>Finish the current forge first</color>");
                return;
            }

            if (!economy.TrySpend(price))
            {
                RefreshStatus("<color=#FF8A7A>Not enough cash</color>");
                return;
            }

            var recipe = BuildRecipe();
            recipe.OnComplete = Dispense;
            recipe.OnCancel = () =>
            {
                economy.AwardMoney(price); // refund on cancel
                RefreshStatus("<color=#FF9A7A>Forging cancelled — refunded</color>");
            };
            if (!station.BeginRecipe(recipe))
            {
                economy.AwardMoney(price);
                RefreshStatus("<color=#FF8A7A>Forge rejected the recipe</color>");
                return;
            }
            RefreshStatus("<color=#FFD36A>Forging Crystal Zip-Tether...\n<size=80%>Drop the ores + strike the anvil 3x</size></color>");
        }

        private ForgingRecipe BuildRecipe()
        {
            return new ForgingRecipe
            {
                displayName = "Crystal Zip-Tether",
                description = "Fuse the abyssal crystals. Shape the launcher.",
                oreTypes = new[]
                {
                    ChunkType.GlowingCrystal,
                    ChunkType.VoidObsidian,
                    ChunkType.PrismaticStarCore,
                },
                oreCounts = new[] { crystalCount, voidCount, prismaticCount },
                blankColor = crystalColor,
            };
        }

        private void Dispense()
        {
            var dispenser = ShopDispenser.Instance;
            var prefabGo = GetOrBuildPrefabGameObject();
            if (dispenser != null && prefabGo != null)
            {
                dispenser.Dispense(prefabGo);
                RefreshStatus("<color=#7CFC00>Crystal Zip-Tether ready!</color>");
                MiningFeedback.Play(MiningSound.Chime, transform.position, 0.9f);
            }
            else
            {
                // No dispenser available — spawn the tool directly beside the kiosk.
                var go = SpawnLocal();
                if (go != null)
                {
                    RefreshStatus("<color=#7CFC00>Crystal Zip-Tether ready!</color>");
                }
                else
                {
                    RefreshStatus("<color=#FF8A7A>Dispenser missing</color>");
                }
            }
        }

        private GameObject GetOrBuildPrefabGameObject()
        {
            if (tetherPrefab != null) return tetherPrefab.gameObject;
            if (runtimeTemplate == null) runtimeTemplate = BuildRuntimeTemplate();
            return runtimeTemplate != null ? runtimeTemplate.gameObject : null;
        }

        /// <summary>Builds an inactive template copy of the CrystalZipTether so the dispenser can Instantiate it.</summary>
        private CrystalZipTether BuildRuntimeTemplate()
        {
            var go = new GameObject("CrystalZipTether (Runtime Template)");
            go.SetActive(false);
            go.AddComponent<Rigidbody>();
            var tether = go.AddComponent<CrystalZipTether>();
            // ShopDispenser adds DispensedItem to the dispensed copy; when we spawn locally (no
            // dispenser in scene) we add it there instead.
            go.transform.SetParent(transform, false);
            return tether;
        }

        private GameObject SpawnLocal()
        {
            var prefabGo = GetOrBuildPrefabGameObject();
            if (prefabGo == null) return null;
            var spawnPos = transform.position + transform.right * 0.5f + Vector3.up * 0.1f;
            var copy = Instantiate(prefabGo, spawnPos, Quaternion.identity);
            copy.SetActive(true);
            // GearItem.Start would destroy a copy without DispensedItem — add it so the kiosk's
            // local spawn survives when there's no ShopDispenser in the scene to do it for us.
            if (copy.GetComponent<DispensedItem>() == null) copy.AddComponent<DispensedItem>();
            return copy;
        }

        private void RefreshStatus(string msg)
        {
            if (titleText != null) titleText.text = "Crystal Zip-Tether  ·  $" + price.ToString("N0");
            if (statusText != null) statusText.text = string.IsNullOrEmpty(msg)
                ? "Endgame grapple gauntlet\n<size=80%>Needs the Ore-Forged Kraken Key</size>"
                : msg;
        }

        private void BuildProceduralKioskIfMissing()
        {
            if (GetComponentInChildren<PhysicalButton>() is var existing && existing != null)
            {
                button = existing;
                return;
            }

            // Small pedestal with a glowing crystal button cap on top.
            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pedestal.name = "KioskPedestal";
            pedestal.transform.SetParent(transform, worldPositionStays: false);
            pedestal.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            pedestal.transform.localScale = new Vector3(0.9f, 1f, 0.6f);

            var buttonGo = new GameObject("CraftButton");
            buttonGo.transform.SetParent(transform, worldPositionStays: false);
            buttonGo.transform.localPosition = new Vector3(0f, 1.05f, 0.25f);
            buttonGo.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);

            var buttonCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            buttonCap.name = "ButtonCap";
            buttonCap.transform.SetParent(buttonGo.transform, worldPositionStays: false);
            buttonCap.transform.localScale = new Vector3(0.14f, 0.03f, 0.14f);
            // Button trigger collider.
            var trig = buttonGo.AddComponent<BoxCollider>();
            trig.size = new Vector3(0.3f, 0.12f, 0.3f);
            trig.isTrigger = true;

            button = buttonGo.AddComponent<PhysicalButton>();
            // Caps visible, pressable from any contact.
            var rend = buttonCap.GetComponent<Renderer>();
            if (rend != null && rend.material != null)
            {
                rend.material.color = crystalColor;
                if (rend.material.HasProperty("_EmissionColor")) rend.material.SetColor("_EmissionColor", crystalColor * 1.5f);
            }

            // Glow halo.
            var halo = new GameObject("KioskHalo");
            halo.transform.SetParent(buttonGo.transform, false);
            var light = halo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = crystalColor;
            light.intensity = 1.8f;
            light.range = 4f;
            light.shadows = LightShadows.None;
        }
    }
}
