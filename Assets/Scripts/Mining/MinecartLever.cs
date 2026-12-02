namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Trigger-based hand-interaction lever on a <see cref="Minecart"/>. Hands entering the trigger register
    /// pumps/holds/pulls depending on <see cref="kind"/>: Pump accumulates speed, Brake drains it, Switch toggles
    /// the cart's rail direction. The hinge <see cref="hinge"/> visually swings as the lever is used.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class MinecartLever : MonoBehaviour
    {
        public enum Kind { Pump, Brake, Switch }

        [System.NonSerialized] public Minecart cart;
        [System.NonSerialized] public Kind kind;
        [System.NonSerialized] public Transform hinge;
        [System.NonSerialized] public float hingeMin;
        [System.NonSerialized] public float hingeMax;

        private readonly System.Collections.Generic.HashSet<Collider> handsInside = new System.Collections.Generic.HashSet<Collider>();
        private float handY;              // last hand height within the trigger (pump direction tracking)
        private float lastSwitchTime;
        private float hingeK;             // 0 = rest, 1 = fully engaged

        private void OnTriggerEnter(Collider other)
        {
            if (!IsHand(other)) return;
            handsInside.Add(other);
            if (kind == Kind.Switch && Time.time - lastSwitchTime > 0.8f)
            {
                lastSwitchTime = Time.time;
                cart?.OnSwitchLeverPulled();
                hingeK = 1f;
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (!handsInside.Contains(other)) return;
            if (cart == null) return;
            switch (kind)
            {
                case Kind.Brake:
                    cart.OnBrakeHold();
                    hingeK = Mathf.Min(1f, hingeK + Time.deltaTime * 2.4f);
                    break;
                case Kind.Pump:
                    // Track hand-Y inside the trigger — a downswing counts as a pump stroke.
                    var local = transform.InverseTransformPoint(other.transform.position).y;
                    float d = local - handY;
                    if (d < -0.02f)
                    {
                        cart.OnPumpStroke(Mathf.Abs(d) * 4f);
                        hingeK = 1f;
                    }
                    handY = local;
                    break;
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (handsInside.Remove(other) && handsInside.Count == 0) handY = 0f;
        }

        private void Update()
        {
            hingeK = Mathf.Max(0f, hingeK - Time.deltaTime * (kind == Kind.Brake ? 1.2f : 2.8f));
            if (hinge != null)
            {
                var axis = kind == Kind.Switch ? Vector3.up : Vector3.right;
                hinge.localRotation = Quaternion.AngleAxis(Mathf.Lerp(hingeMin, hingeMax, hingeK), axis);
            }
        }

        private static bool IsHand(Collider other)
        {
            if (other == null) return false;
            return other.GetComponentInParent<GorillaHand>() != null;
        }
    }
}
