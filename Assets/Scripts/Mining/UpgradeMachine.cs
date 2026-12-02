namespace GarMonkz.Mining
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Upgrade kiosk: shows Money / Backpack / Pickaxe on its screen and sells backpack and pickaxe upgrades
    /// through two PhysicalButtons (wired to <see cref="PressBackpackUpgrade"/> and <see cref="PressPickaxeUpgrade"/>).
    /// </summary>
    public class UpgradeMachine : MonoBehaviour
    {
        [Header("Screens")]
        [SerializeField] private TMP_Text statusScreen;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private float messageSeconds = 2.5f;

        [Header("Buttons")]
        [SerializeField] private PhysicalButton backpackButton;
        [SerializeField] private TMP_Text backpackLabel;
        [SerializeField] private PhysicalButton pickaxeButton;
        [SerializeField] private TMP_Text pickaxeLabel;

        [Header("Shop items (dispensed into the chute)")]
        [SerializeField] private GarMonkz.Shop.ShopDispenser dispenser;
        [SerializeField] private PhysicalButton dynamiteButton;
        [SerializeField] private TMP_Text dynamiteLabel;
        [SerializeField] private GameObject dynamitePrefab;
        [SerializeField] private int dynamiteCost = 30;
        [SerializeField] private PhysicalButton droneButton;
        [SerializeField] private TMP_Text droneLabel;
        [SerializeField] private GameObject droneCorePrefab;
        [SerializeField] private int droneCost = 150;

        [Header("Button colors")]
        [SerializeField] private Color affordableColor = new Color(0.25f, 0.85f, 0.3f);
        [SerializeField] private Color unaffordableColor = new Color(0.85f, 0.25f, 0.2f);
        [SerializeField] private Color maxedColor = new Color(0.45f, 0.45f, 0.5f);

        private PlayerEconomyManager economy;
        private float messageUntil;

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            if (economy == null)
            {
                Debug.LogWarning("[UpgradeMachine] No PlayerEconomyManager in the scene.", this);
                return;
            }

            economy.Changed += Refresh;
            Refresh();
            ShowMessage("Press a button to upgrade", 0f);
        }

        private void OnDestroy()
        {
            if (economy != null)
            {
                economy.Changed -= Refresh;
            }
        }

        private void Update()
        {
            if (messageUntil > 0f && Time.time > messageUntil)
            {
                messageUntil = 0f;
                ShowMessage("Press a button to upgrade", 0f);
            }
        }

        public void PressBackpackUpgrade()
        {
            if (economy == null) return;

            if (!economy.CanUpgradeBackpack)
            {
                Deny("Backpack is maxed!");
                return;
            }

            int cost = economy.NextBackpackCost;
            bool firstBag = !economy.HasBackpack;
            if (economy.TryUpgradeBackpack())
            {
                Succeed(firstBag ? "Backpack bought! " + economy.BagCapacity + " slots"
                                 : "Backpack Lv " + economy.BackpackLevel + "! " + economy.BagCapacity + " slots");
            }
            else
            {
                Deny("Need $" + (cost - economy.Money) + " more");
            }
        }

        public void PressPickaxeUpgrade()
        {
            if (economy == null) return;

            if (!economy.CanUpgradePickaxe)
            {
                Deny("Pickaxe is maxed!");
                return;
            }

            int cost = economy.NextPickaxeCost;
            if (economy.TryUpgradePickaxe())
            {
                Succeed("Pickaxe Tier " + economy.PickaxeTier + "! " + economy.PickaxeDamage + " dmg");
            }
            else
            {
                Deny("Need $" + (cost - economy.Money) + " more");
            }
        }

        public void PressBuyDynamite()
        {
            if (economy == null) return;
            if (dispenser == null || dynamitePrefab == null) { Deny("Out of stock"); return; }
            if (!economy.TrySpend(dynamiteCost)) { Deny("Need $" + (dynamiteCost - economy.Money) + " more"); return; }
            dispenser.Dispense(dynamitePrefab);
            Succeed("Dynamite dispensed! Pull trigger to light");
        }

        public void PressBuyDrone()
        {
            if (economy == null) return;
            if (economy.HasDrone) { Deny("You already own the drone"); return; }
            if (dispenser == null || droneCorePrefab == null) { Deny("Out of stock"); return; }
            if (!economy.TryBuyDrone(droneCost)) { Deny("Need $" + (droneCost - economy.Money) + " more"); return; }
            dispenser.Dispense(droneCorePrefab);
            Succeed("Drone Core dispensed! Grab it");
        }

        private void Refresh()
        {
            if (economy == null) return;

            if (dynamiteLabel != null) dynamiteLabel.text = "DYNAMITE\n<size=75%>throwable</size>\n$" + dynamiteCost;
            if (dynamiteButton != null) dynamiteButton.SetColor(economy.Money >= dynamiteCost ? affordableColor : unaffordableColor);
            if (droneLabel != null) droneLabel.text = economy.HasDrone ? "MINING DRONE\n<size=80%>OWNED</size>" : "MINING DRONE\n<size=75%>10 slots</size>\n$" + droneCost;
            if (droneButton != null) droneButton.SetColor(economy.HasDrone ? maxedColor : economy.Money >= droneCost ? affordableColor : unaffordableColor);

            if (statusScreen != null)
            {
                statusScreen.text =
                    "<b>UPGRADES</b>\n" +
                    "<color=#7CFC00>Money: $" + economy.Money + "</color>\n" +
                    "Backpack: " + (economy.HasBackpack ? "Lv " + economy.BackpackLevel : "none") + "  (" + economy.BagCount + "/" + economy.BagCapacity + ")\n" +
                    "Pickaxe: Tier " + economy.PickaxeTier + "  (" + economy.PickaxeDamage + " dmg)";
            }

            if (backpackLabel != null)
            {
                backpackLabel.text = !economy.CanUpgradeBackpack
                    ? "BACKPACK\n<size=80%>MAXED</size>"
                    : (economy.HasBackpack ? "BACKPACK\n" : "BUY BACKPACK\n") +
                      "<size=75%>" + economy.NextBackpackCapacity + " slots</size>\n$" + economy.NextBackpackCost;
            }

            if (pickaxeLabel != null)
            {
                pickaxeLabel.text = !economy.CanUpgradePickaxe
                    ? "PICKAXE\n<size=80%>MAXED</size>"
                    : "PICKAXE\n<size=75%>Tier " + (economy.PickaxeTier + 1) + " · " + economy.NextPickaxeDamage + " dmg</size>\n$" + economy.NextPickaxeCost;
            }

            if (backpackButton != null)
            {
                backpackButton.SetColor(!economy.CanUpgradeBackpack ? maxedColor
                    : economy.Money >= economy.NextBackpackCost ? affordableColor : unaffordableColor);
            }

            if (pickaxeButton != null)
            {
                pickaxeButton.SetColor(!economy.CanUpgradePickaxe ? maxedColor
                    : economy.Money >= economy.NextPickaxeCost ? affordableColor : unaffordableColor);
            }
        }

        private void Succeed(string message)
        {
            ShowMessage("<color=#7CFC00>" + message + "</color>", messageSeconds);
            MiningFeedback.Play(MiningSound.Upgrade, transform.position, 0.8f);
        }

        private void Deny(string message)
        {
            ShowMessage("<color=#FF6A5A>" + message + "</color>", messageSeconds);
            MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
        }

        private void ShowMessage(string message, float seconds)
        {
            if (messageText != null)
            {
                messageText.text = message;
            }
            messageUntil = seconds > 0f ? Time.time + seconds : 0f;
        }
    }
}
