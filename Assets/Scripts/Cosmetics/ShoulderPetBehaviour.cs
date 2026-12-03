namespace GarMonkz.Cosmetics
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Procedural, interactive shoulder pet. Builds its own geometry at runtime (Mini Crystal Golem or
    /// Baby Kraken) and runs a small state machine that networks cleanly across Photon Fusion:
    ///
    ///   <c>OnShoulder</c>       - perched on the owner's right shoulder, idle bob / look around / breathe.
    ///   <c>HeldInHand</c>       - the owner is carrying it with a hand (world pos follows the hand).
    ///   <c>KnockedOut</c>       - just hit the ground: dizzy X-eyes + orbiting stars for 2 s.
    ///   <c>GroundFollowIdle</c> - on the ground near the owner, cute mini-hops + gentle rotation.
    ///   <c>GroundHopping</c>    - hopping/bouncing along the ground toward the owner.
    ///
    /// Only the owning player's <see cref="LocalGorillaAvatar"/> has <see cref="isOwnerDriven"/> set, so it is
    /// the authoritative simulation; <see cref="GarMonkz.Networking.NetworkGorillaAppearance"/> pulls its
    /// state/world-pose/eye expression and replicates them. Every other client's copy applies the received
    /// state through <see cref="ApplyNetworkState"/>. Implements <see cref="IHandGrabbable"/> so the owner's
    /// own <see cref="GorillaHand"/>s can pick it off their shoulder (or off the ground) and throw it.
    /// </summary>
    public class ShoulderPetBehaviour : MonoBehaviour
    {
        public enum PetType  { None = 0, CrystalGolem = 1, BabyKraken = 2 }
        public enum PetState { OnShoulder = 0, HeldInHand = 1, KnockedOut = 2, GroundFollowIdle = 3, GroundHopping = 4 }

        /// <summary>Layer to apply to all pet renderers. Set by <see cref="LocalGorillaAvatar"/> for the
        /// local-avatar path so the pet stays mirror-only.</summary>
        public int targetLayer = 0;

        /// <summary>True on the owning player's local avatar. Enables the state machine, grab collider, and
        /// publication of state via <see cref="LocalOwner"/>.</summary>
        public bool isOwnerDriven;

        /// <summary>Static accessor to the local owner's authoritative pet (null until spawned).</summary>
        public static ShoulderPetBehaviour LocalOwner { get; private set; }

        // Tether parameters (owner-local).
        private const float ShoulderComfortRadius = 1.5f;
        private const float GroundCloseRadius = 0.8f;
        private const float MaxTetherDistance = 13.0f;
        private const float KnockoutSeconds = 2.0f;
        private const float HopSpeed = 1.9f;
        private const float HopHeight = 0.28f;
        private const float HopPeriod = 0.55f;
        private const float ShoulderSnapRadius = 0.22f;

        // Procedural geometry handles.
        private PetType currentType = PetType.None;
        private Transform petRoot;
        private Transform petHead;
        private Light petGlow;
        private Collider grabCollider;
        private ShoulderPetGrabHandle grabHandle; // IHandGrabbable proxy on petRoot
        private readonly List<GameObject> normalEyes = new List<GameObject>();
        private GameObject dizzyRig;
        private Transform dizzyStars;

        // Procedural animation state.
        private float bobPhase;
        private float lookPhase;
        private float excitedTimer;
        private float hopPhase;

        // Runtime state machine.
        private PetState state = PetState.OnShoulder;
        private Vector3 worldPos;                       // world-space pos of the pet root (valid when state != OnShoulder)
        private Quaternion worldRot = Quaternion.identity;
        private float stateTimer;                       // per-state timer (e.g. KnockoutSeconds countdown)
        private Vector3 hopStart, hopTarget;            // ground-hop arc endpoints
        private float hopT;                             // 0..1 arc progress
        private GarMonkz.Mining.GorillaHand heldByHand; // non-null while in HeldInHand

        // Static mine-reaction signal (legacy API — any mining script can ping the pet for an excited burst).
        private static bool s_mineReactionPending;
        public static void TriggerMineReaction() => s_mineReactionPending = true;

        // ------------------------------------------------------------------ public API

        public void SetPet(int id)
        {
            var type = (PetType)Mathf.Clamp(id, 0, 2);
            if (type == currentType) return;
            currentType = type;

            if (petRoot != null)
            {
                if (heldByHand != null && grabHandle != null) heldByHand.ForgetHeld(grabHandle);
                heldByHand = null;
                Destroy(petRoot.gameObject);
                petRoot = null; petHead = null; petGlow = null; grabCollider = null;
                grabHandle = null;
                dizzyRig = null; dizzyStars = null; normalEyes.Clear();
            }

            gameObject.SetActive(type != PetType.None);
            if (type == PetType.None)
            {
                if (isOwnerDriven && LocalOwner == this) LocalOwner = null;
                return;
            }

            petRoot = new GameObject("PetRoot").transform;
            petRoot.SetParent(transform, false);
            petRoot.localPosition = Vector3.zero;

            if (type == PetType.CrystalGolem) BuildGolem();
            else if (type == PetType.BabyKraken) BuildKraken();

            BuildDizzyRig();
            BuildGrabCollider();

            if (targetLayer != 0 && petRoot != null)
                SetLayerRecursive(petRoot.gameObject, targetLayer);

            // Reset to a clean on-shoulder perch when the pet changes.
            state = PetState.OnShoulder;
            stateTimer = 0f;
            SetDizzy(false);

            if (isOwnerDriven) LocalOwner = this;
        }

        // ------------------------------------------------------------------ geometry builders

        private void BuildGolem()
        {
            MakePrimitive(PrimitiveType.Sphere, petRoot, Vector3.zero, Vector3.one * 0.12f,
                          new Color(0.5f, 0.55f, 0.62f));

            petHead = new GameObject("GolemHead").transform;
            petHead.SetParent(petRoot, false);
            petHead.localPosition = new Vector3(0f, 0.1f, 0f);
            MakePrimitive(PrimitiveType.Sphere, petHead, Vector3.zero, Vector3.one * 0.09f,
                          new Color(0.48f, 0.52f, 0.58f));

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 0.025f : -0.025f;
                var eye = MakePrimitive(PrimitiveType.Cube, petHead,
                              new Vector3(s, 0.01f, 0.04f), Vector3.one * 0.015f,
                              new Color(0.3f, 1f, 0.95f), emissiveIntensity: 3f);
                normalEyes.Add(eye);
            }

            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f * Mathf.Deg2Rad;
                var shardGo = MakePrimitive(PrimitiveType.Cube, petRoot,
                    new Vector3(Mathf.Cos(ang) * 0.065f, 0.01f + i * 0.02f, Mathf.Sin(ang) * 0.065f),
                    new Vector3(0.028f, 0.055f, 0.028f),
                    new Color(0.3f, 1f, 0.95f), emissiveIntensity: 2f);
                shardGo.transform.localRotation = Quaternion.Euler(0f, i * 40f, 15f);
            }

            petGlow = AddGlow(petRoot, Vector3.zero, new Color(0.3f, 1f, 0.95f), 0.6f, 0.9f);
        }

        private void BuildKraken()
        {
            MakePrimitive(PrimitiveType.Sphere, petRoot,
                          new Vector3(0f, 0.02f, 0f), new Vector3(0.11f, 0.09f, 0.11f),
                          new Color(0.2f, 0.15f, 0.45f));

            var mantleGo = MakePrimitive(PrimitiveType.Sphere, petRoot,
                           new Vector3(0f, 0.09f, 0f), new Vector3(0.08f, 0.12f, 0.08f),
                           new Color(0.18f, 0.12f, 0.4f));
            petHead = mantleGo.transform;

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 0.025f : -0.025f;
                var eye = MakePrimitive(PrimitiveType.Sphere, petHead,
                              new Vector3(s, 0f, 0.04f), Vector3.one * 0.018f,
                              new Color(1f, 0.1f, 0.2f), emissiveIntensity: 4f);
                normalEyes.Add(eye);
            }

            for (int i = 0; i < 5; i++)
            {
                float ang = (i / 5f) * Mathf.PI * 2f;
                float r = 0.065f;
                var tentGo = MakePrimitive(PrimitiveType.Capsule, petRoot,
                    new Vector3(Mathf.Cos(ang) * r, -0.03f, Mathf.Sin(ang) * r),
                    new Vector3(0.016f, 0.042f, 0.016f),
                    new Color(0.22f, 0.17f, 0.5f));
                tentGo.transform.localRotation = Quaternion.Euler(20f + i * 4f, ang * Mathf.Rad2Deg, 0f);
            }

            petGlow = AddGlow(petRoot, new Vector3(0f, 0.05f, 0f), new Color(0.4f, 0.2f, 0.9f), 0.5f, 0.8f);
        }

        /// <summary>Builds the overlay used while <see cref="PetState.KnockedOut"/>: two swirling X eyes
        /// on the head and three little stars orbiting above.</summary>
        private void BuildDizzyRig()
        {
            if (petHead == null) return;
            dizzyRig = new GameObject("DizzyRig");
            dizzyRig.transform.SetParent(petHead, false);
            dizzyRig.transform.localPosition = Vector3.zero;
            dizzyRig.SetActive(false);

            // Two X-eyes: each is a pair of crossed thin boxes, emissive yellow.
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 0.03f : -0.03f;
                var eyeAnchor = new GameObject("XEye").transform;
                eyeAnchor.SetParent(dizzyRig.transform, false);
                eyeAnchor.localPosition = new Vector3(s, 0.01f, 0.045f);
                var yellow = new Color(1f, 0.95f, 0.3f);
                var a = MakePrimitive(PrimitiveType.Cube, eyeAnchor, Vector3.zero,
                                      new Vector3(0.028f, 0.006f, 0.006f), yellow, emissiveIntensity: 3.5f);
                a.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var b = MakePrimitive(PrimitiveType.Cube, eyeAnchor, Vector3.zero,
                                      new Vector3(0.028f, 0.006f, 0.006f), yellow, emissiveIntensity: 3.5f);
                b.transform.localRotation = Quaternion.Euler(0f, 0f, -45f);
            }

            // Three orbiting stars above the head.
            dizzyStars = new GameObject("Stars").transform;
            dizzyStars.SetParent(dizzyRig.transform, false);
            dizzyStars.localPosition = new Vector3(0f, 0.09f, 0f);
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f * Mathf.Deg2Rad;
                MakePrimitive(PrimitiveType.Cube, dizzyStars,
                              new Vector3(Mathf.Cos(ang) * 0.06f, 0f, Mathf.Sin(ang) * 0.06f),
                              new Vector3(0.016f, 0.016f, 0.016f),
                              new Color(1f, 0.95f, 0.4f), emissiveIntensity: 4f);
            }
        }

        private void BuildGrabCollider()
        {
            // A trigger sphere on the pet root picks up finger-grip range from GorillaHand.GrabNearest.
            var sph = petRoot.gameObject.AddComponent<SphereCollider>();
            sph.isTrigger = true;
            sph.radius = 0.11f;
            grabCollider = sph;
            // The hand's OverlapSphere walks up via GetComponentInParent, so the IHandGrabbable has to
            // live on petRoot itself — ShoulderPetBehaviour sits on the shoulder mount, which detaches
            // from the pet when the pet leaves the shoulder.
            grabHandle = petRoot.gameObject.AddComponent<ShoulderPetGrabHandle>();
            grabHandle.pet = this;
        }

        private void SetDizzy(bool on)
        {
            if (dizzyRig != null) dizzyRig.SetActive(on);
            foreach (var e in normalEyes) if (e != null) e.SetActive(!on);
        }

        // ------------------------------------------------------------------ IHandGrabbable

        public bool CanGrab => isOwnerDriven && currentType != PetType.None && state != PetState.KnockedOut;

        public void Grab(GorillaHand hand)
        {
            if (!isOwnerDriven) return;
            heldByHand = hand;
            state = PetState.HeldInHand;
            stateTimer = 0f;
            // Subtle greeting bounce.
            excitedTimer = 0.5f;
        }

        public void Release(Vector3 velocity)
        {
            if (!isOwnerDriven) return;
            heldByHand = null;

            // If released very close to the shoulder, snap back on — the "put back on shoulder" gesture.
            var mount = transform; // mount transform is at the shoulder (driven by GorillaAvatarVisual).
            if (petRoot != null && Vector3.Distance(petRoot.position, mount.position) < ShoulderSnapRadius)
            {
                state = PetState.OnShoulder;
                stateTimer = 0f;
                SetDizzy(false);
                return;
            }

            // Otherwise it was dropped / thrown. Launch it into a short ballistic toss, then knockout on landing.
            // We simulate a brief free-fall here by stepping worldPos with the given velocity in Update.
            state = PetState.KnockedOut;
            stateTimer = KnockoutSeconds;
            SetDizzy(true);
            if (petRoot != null) worldPos = petRoot.position;
            tossVel = velocity;
        }

        private Vector3 tossVel;

        // ------------------------------------------------------------------ remote apply

        /// <summary>Called by <see cref="GarMonkz.Networking.NetworkGorillaAppearance"/> on non-owning
        /// clients to drive this pet from replicated networked state.</summary>
        public void ApplyNetworkState(PetState incoming, Vector3 pos, Quaternion rot, bool dizzy)
        {
            if (isOwnerDriven) return;      // owner drives itself
            state = incoming;
            worldPos = pos;
            worldRot = rot;
            SetDizzy(dizzy);
        }

        public PetState CurrentState => state;
        public Vector3 CurrentWorldPos => petRoot != null ? petRoot.position : worldPos;
        public Quaternion CurrentWorldRot => petRoot != null ? petRoot.rotation : worldRot;
        public bool DizzyEyes => state == PetState.KnockedOut;

        // ------------------------------------------------------------------ main loop

        private void Update()
        {
            if (petRoot == null || currentType == PetType.None) return;

            float dt = Time.deltaTime;
            bobPhase  += dt * 1.4f;
            lookPhase += dt * 0.55f;
            hopPhase  += dt;

            if (s_mineReactionPending) { s_mineReactionPending = false; excitedTimer = 0.65f; }
            if (excitedTimer > 0f) excitedTimer -= dt;

            if (isOwnerDriven) TickOwner(dt);

            PoseFromState(dt);
            IdleAnimations(dt);
        }

        // ------------------------------------------------------------------ owner-local state machine

        private void TickOwner(float dt)
        {
            Vector3 ownerPos = GetOwnerFootPos();
            Vector3 shoulderPos = transform.position; // mount is at shoulder

            switch (state)
            {
                case PetState.OnShoulder:
                    // Position is driven by the mount; nothing to do.
                    break;

                case PetState.HeldInHand:
                    // Follow the holder's hand.
                    if (heldByHand == null) { state = PetState.KnockedOut; stateTimer = KnockoutSeconds; SetDizzy(true); break; }
                    worldPos = heldByHand.HoldPoint.position;
                    worldRot = heldByHand.HoldPoint.rotation;

                    // Auto-snap back onto the shoulder if the owner brings it close.
                    if (Vector3.Distance(worldPos, shoulderPos) < ShoulderSnapRadius)
                    {
                        // Ask the hand to let go of us, then perch.
                        var h = heldByHand; heldByHand = null;
                        if (h != null && grabHandle != null) h.ForgetHeld(grabHandle);
                        state = PetState.OnShoulder;
                        stateTimer = 0f;
                        SetDizzy(false);
                    }
                    break;

                case PetState.KnockedOut:
                    // Short ballistic toss while airborne; snap to ground once it touches.
                    if (tossVel.sqrMagnitude > 0.0001f)
                    {
                        tossVel += Physics.gravity * dt;
                        worldPos += tossVel * dt;
                        if (RaycastGround(worldPos + Vector3.up * 0.3f, out var hit, 2f))
                        {
                            if (worldPos.y <= hit.point.y + 0.05f)
                            {
                                worldPos = hit.point + Vector3.up * 0.06f;
                                tossVel = Vector3.zero;
                            }
                        }
                    }
                    else
                    {
                        SnapToGround(ref worldPos);
                    }

                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        SetDizzy(false);
                        SnapToGround(ref worldPos);
                        state = Vector3.Distance(worldPos, ownerPos) > ShoulderComfortRadius
                              ? PetState.GroundHopping : PetState.GroundFollowIdle;
                        hopT = 1f;
                    }
                    // Far-throw auto-respawn kicks in even during knockout.
                    CheckFarRespawn(ownerPos);
                    break;

                case PetState.GroundFollowIdle:
                {
                    // Idle on the ground with gentle look-around rotation.
                    SnapToGround(ref worldPos);
                    var toOwner = ownerPos - worldPos; toOwner.y = 0f;
                    if (toOwner.sqrMagnitude > 0.0001f)
                        worldRot = Quaternion.Slerp(worldRot, Quaternion.LookRotation(toOwner.normalized, Vector3.up), 2f * dt);

                    // A tiny vertical mini-hop while idle.
                    worldPos.y += Mathf.Max(0f, Mathf.Sin(hopPhase * 3.3f)) * 0.012f;

                    if (Vector3.Distance(worldPos, ownerPos) > ShoulderComfortRadius)
                    {
                        state = PetState.GroundHopping;
                        hopT = 1f;
                    }
                    CheckFarRespawn(ownerPos);
                    break;
                }

                case PetState.GroundHopping:
                {
                    // Bouncing arc toward the owner. hopT 0..1 completes one arc; restart when it lands.
                    if (hopT >= 1f)
                    {
                        hopStart = worldPos;
                        SnapToGround(ref hopStart);
                        var toOwner = ownerPos - hopStart; toOwner.y = 0f;
                        float distAhead = Mathf.Min(0.5f, toOwner.magnitude);
                        hopTarget = hopStart + (toOwner.sqrMagnitude > 0.0001f ? toOwner.normalized : Vector3.forward) * distAhead;
                        SnapToGround(ref hopTarget);
                        hopT = 0f;
                        // Face the hop direction.
                        if (toOwner.sqrMagnitude > 0.0001f)
                            worldRot = Quaternion.LookRotation(toOwner.normalized, Vector3.up);
                    }

                    hopT += dt / HopPeriod;
                    float u = Mathf.Clamp01(hopT);
                    worldPos = Vector3.Lerp(hopStart, hopTarget, u);
                    worldPos.y += Mathf.Sin(u * Mathf.PI) * HopHeight;
                    // Pet nods forward as it hops.
                    worldRot = Quaternion.Slerp(worldRot, Quaternion.LookRotation(
                        (hopTarget - hopStart).sqrMagnitude > 0.0001f ? (hopTarget - hopStart).normalized : worldRot * Vector3.forward,
                        Vector3.up), HopSpeed * dt);

                    if (Vector3.Distance(worldPos, ownerPos) < GroundCloseRadius && u >= 1f)
                        state = PetState.GroundFollowIdle;

                    CheckFarRespawn(ownerPos);
                    break;
                }
            }
        }

        private void CheckFarRespawn(Vector3 ownerPos)
        {
            if (Vector3.Distance(worldPos, ownerPos) > MaxTetherDistance || worldPos.y < ownerPos.y - 20f)
            {
                PoofBackNearOwner(ownerPos);
            }
        }

        /// <summary>Teleports the pet right next to the owner into GroundFollowIdle with a sparkle burst.</summary>
        private void PoofBackNearOwner(Vector3 ownerPos)
        {
            var mount = transform;
            Vector3 fwd = mount.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            worldPos = ownerPos + fwd.normalized * 0.7f;
            SnapToGround(ref worldPos);
            worldRot = Quaternion.LookRotation((ownerPos - worldPos).sqrMagnitude > 0.0001f
                ? Vector3.Normalize(new Vector3(ownerPos.x - worldPos.x, 0f, ownerPos.z - worldPos.z))
                : Vector3.forward, Vector3.up);
            state = PetState.GroundFollowIdle;
            tossVel = Vector3.zero;
            stateTimer = 0f;
            SetDizzy(false);
            SparkleBurst(worldPos);
        }

        private static bool RaycastGround(Vector3 from, out RaycastHit hit, float maxDist)
        {
            return Physics.Raycast(from, Vector3.down, out hit, maxDist, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        }

        private static void SnapToGround(ref Vector3 p)
        {
            if (RaycastGround(p + Vector3.up * 1.5f, out var hit, 10f))
                p = hit.point + Vector3.up * 0.06f;
        }

        private Vector3 GetOwnerFootPos()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                var p = player.transform.position;
                p.y = player.transform.position.y;
                return p;
            }
            return transform.position;
        }

        // ------------------------------------------------------------------ pose + idle animation

        private void PoseFromState(float dt)
        {
            if (petRoot == null) return;

            if (state == PetState.OnShoulder)
            {
                // Perched on the mount — reparent (so it tracks the shoulder as the player moves) and
                // let IdleAnimations drive localPosition.
                if (petRoot.parent != transform) petRoot.SetParent(transform, worldPositionStays: false);
                petRoot.localRotation = Quaternion.identity;
            }
            else
            {
                // World-space pose — unparent so the shoulder mount moving each LateUpdate doesn't drag
                // the pet along with it.
                if (petRoot.parent != null) petRoot.SetParent(null, worldPositionStays: true);
                if (isOwnerDriven)
                {
                    petRoot.SetPositionAndRotation(worldPos, worldRot == default ? Quaternion.identity : worldRot);
                }
                else
                {
                    petRoot.position = Vector3.Lerp(petRoot.position, worldPos, Mathf.Clamp01(12f * dt));
                    petRoot.rotation = Quaternion.Slerp(petRoot.rotation, worldRot == default ? Quaternion.identity : worldRot, Mathf.Clamp01(12f * dt));
                }
            }
        }

        private void IdleAnimations(float dt)
        {
            bool excited = excitedTimer > 0f;

            if (state == PetState.OnShoulder)
            {
                float bobSpeed = excited ? 7f : 1.4f;
                float bobAmp   = excited ? 0.014f : 0.005f;
                petRoot.localPosition = new Vector3(0f, Mathf.Sin(bobPhase * bobSpeed) * bobAmp, 0f);

                float breathScale = 1f + Mathf.Sin(bobPhase * (excited ? 5f : 0.9f)) * (excited ? 0.065f : 0.025f);
                petRoot.localScale = Vector3.one * breathScale;
            }
            else
            {
                // World-space state: scale fixed, small breathing via head only.
                petRoot.localScale = Vector3.one;
            }

            if (petHead != null)
            {
                if (state == PetState.KnockedOut)
                {
                    // Wobble the head during knockout.
                    petHead.localRotation = Quaternion.Euler(
                        Mathf.Sin(bobPhase * 11f) * 14f,
                        Mathf.Sin(bobPhase * 9f + 0.5f) * 25f,
                        Mathf.Sin(bobPhase * 7f + 1.2f) * 10f);
                }
                else
                {
                    float yaw   = Mathf.Sin(lookPhase) * (excited ? 40f : 22f);
                    float pitch = Mathf.Sin(lookPhase * 0.7f + 1.1f) * (excited ? 18f : 10f);
                    petHead.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                }
            }

            if (dizzyStars != null && dizzyRig != null && dizzyRig.activeSelf)
            {
                dizzyStars.localRotation = Quaternion.Euler(0f, bobPhase * 240f, 0f);
            }

            if (petGlow != null)
            {
                float glowBase = excited ? 1.1f : 0.6f;
                petGlow.intensity = glowBase + Mathf.Sin(bobPhase * (excited ? 9f : 2.2f)) * 0.18f;
            }
        }

        // ------------------------------------------------------------------ sparkle helper

        private void SparkleBurst(Vector3 at)
        {
            var go = new GameObject("PetPoof");
            go.transform.position = at + Vector3.up * 0.2f;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.5f; main.loop = false; main.startLifetime = 0.6f;
            main.startSpeed = 1.2f; main.startSize = 0.06f;
            main.startColor = new Color(0.6f, 0.9f, 1f);
            var emission = ps.emission; emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)24) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.1f;
            Destroy(go, 1.5f);
        }

        // ------------------------------------------------------------------ primitive helpers

        private static GameObject MakePrimitive(PrimitiveType prim, Transform parent,
            Vector3 localPos, Vector3 localScale, Color color, float emissiveIntensity = 0f)
        {
            var go = GameObject.CreatePrimitive(prim);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale    = localScale;

            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = BuildMaterial(color, emissiveIntensity);
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        private static Material BuildMaterial(Color color, float emissiveIntensity)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader != null ? shader : Shader.Find("Hidden/InternalErrorShader"));
            mat.SetColor("_BaseColor", color);
            mat.color = color;

            if (emissiveIntensity > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissiveIntensity);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return mat;
        }

        private static Light AddGlow(Transform parent, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject("PetGlow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type      = LightType.Point;
            l.color     = color;
            l.intensity = intensity;
            l.range     = range;
            l.shadows   = LightShadows.None;
            return l;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        private void OnDestroy()
        {
            if (LocalOwner == this) LocalOwner = null;
        }
    }

    /// <summary>
    /// Thin <see cref="IHandGrabbable"/> proxy that lives on the pet's root transform (so the hand's
    /// overlap sphere resolves to the actual pet position, not the shoulder mount) and forwards to
    /// the owning <see cref="ShoulderPetBehaviour"/>.
    /// </summary>
    public class ShoulderPetGrabHandle : MonoBehaviour, IHandGrabbable
    {
        public ShoulderPetBehaviour pet;
        public bool CanGrab => pet != null && pet.CanGrab;
        public void Grab(GorillaHand hand) { if (pet != null) pet.Grab(hand); }
        public void Release(Vector3 velocity) { if (pet != null) pet.Release(velocity); }
    }
}
