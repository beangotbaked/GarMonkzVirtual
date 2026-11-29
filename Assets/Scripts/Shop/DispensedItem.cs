namespace GarMonkz.Shop
{
    using UnityEngine;

    /// <summary>
    /// Added by <see cref="ShopDispenser"/> to everything it drops out of the chute. Gear without it (e.g. a scanner or
    /// pickaxe left in a scene) is removed on start, so gear only ever exists after it was bought. Also brings an item
    /// back to the dispenser tray if it is lost (fell out of the caves or into the overworld ocean).
    /// </summary>
    public class DispensedItem : MonoBehaviour
    {
        private const float CaveKillY = -60f;
        private const float OverworldMinX = -100f, OceanSurfaceY = 29.5f;

        private HandGrabbable grabbable;
        private float nextCheck;

        private void Awake() => grabbable = GetComponent<HandGrabbable>();

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.5f;
            if (grabbable != null && grabbable.IsHeld) return;
            var p = transform.position;
            // below the (moved) mines, in the void between the outdoor areas and the mines, or in the overworld ocean
            bool lost = p.y < CaveKillY + Mining.WorldLayout.MinesOffsetY || Mining.WorldLayout.InVoid(p.y, CaveKillY) || (p.x < OverworldMinX && p.y < OceanSurfaceY);
            if (lost && ShopDispenser.Instance != null) ShopDispenser.Instance.ReturnToTray(gameObject);
        }
    }
}
