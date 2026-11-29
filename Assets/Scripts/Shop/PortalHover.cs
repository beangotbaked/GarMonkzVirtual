namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Keeps an item that materialized out of a holographic portal / slot floating in place (gently bobbing and
    /// turning) so it can be grabbed right away. Grabbing it removes the hover; if nobody takes it in time it drops.
    /// </summary>
    public class PortalHover : MonoBehaviour
    {
        private Rigidbody body;
        private IHandGrabbable grabbable;
        private Vector3 anchor;
        private float until, seed;

        public static PortalHover Add(GameObject go, float seconds = 30f)
        {
            var h = go.GetComponent<PortalHover>() ?? go.AddComponent<PortalHover>();
            h.until = Time.time + seconds;
            h.anchor = go.transform.position;
            return h;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            grabbable = GetComponent<IHandGrabbable>();
            seed = Random.value * 6f;
            anchor = transform.position;
            if (until <= 0f) until = Time.time + 30f;
        }

        private void Start()
        {
            if (body != null) { if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; } body.isKinematic = true; }
        }

        private bool Held => grabbable is HandGrabbable h ? h.IsHeld : grabbable is OreChunk c && (c.IsHeld || c.IsConsumed);

        private void Update()
        {
            if (Held) { Destroy(this); return; }
            if (Time.time > until)
            {
                if (body != null) body.isKinematic = false;
                Destroy(this);
                return;
            }
            transform.position = anchor + Vector3.up * (0.015f * Mathf.Sin(Time.time * 2.4f + seed));
            transform.Rotate(0f, 40f * Time.deltaTime, 0f, Space.World);
        }
    }
}
