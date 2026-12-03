namespace GorillaLocomotion
{
    using UnityEngine;

    // Runs before everything else that reads the rig (hand lasers, avatars...) so they see this frame's moved rig.
    [DefaultExecutionOrder(-100)]
    public class Player : MonoBehaviour
    {
        private static Player _instance;

        public static Player Instance { get { return _instance; } }

        public SphereCollider headCollider;
        public CapsuleCollider bodyCollider;

        public Transform leftHandFollower;
        public Transform rightHandFollower;

        public Transform rightHandTransform;
        public Transform leftHandTransform;

        private Vector3 lastLeftHandPosition;
        private Vector3 lastRightHandPosition;
        private Vector3 lastHeadPosition;

        private Rigidbody playerRigidBody;

        public int velocityHistorySize;
        public float maxArmLength = 1.5f;
        public float unStickDistance = 1f;

        public float velocityLimit;
        public float maxJumpSpeed;
        public float jumpMultiplier;
        public float minimumRaycastDistance = 0.05f;
        public float defaultSlideFactor = 0.03f;
        public float defaultPrecision = 0.995f;

        [Header("Quest VR polish (silent defaults applied in InitializeValues)")]
        [Tooltip("If velocityHistorySize is left at 0 in the inspector, use this default (6 = snappy launch avg on Quest 72/90Hz).")]
        [SerializeField] private int defaultVelocityHistorySize = 6;
        [Tooltip("Max per-frame hand displacement that counts toward the velocity average. A single-frame jump larger than this is treated as a teleport / tracking glitch and discarded so launches never spike. Metres.")]
        [SerializeField] private float velocitySampleRejectDistance = 0.75f;
        [Tooltip("Safety: assert zero-friction body material every N seconds in case a hot-swap, mode change (Overworld↔Mines↔KoTH) or scene load cleared it (set 0 to disable).")]
        [SerializeField] private float frictionReassertInterval = 0.25f;

        [Tooltip("Lerp speed for the visual hand follower transforms. High = snappy tracking; keeps XR controller jitter from flickering the avatar hands. 0 = snap (legacy behavior). 32 = silky Quest 72/90Hz feel.")]
        [SerializeField] private float handFollowerSmoothSpeed = 32f;

        private Vector3[] velocityHistory;
        private int velocityIndex;
        private Vector3 currentVelocity;
        private Vector3 denormalizedVelocityAverage;
        private bool jumpHandIsLeft;
        private Vector3 lastPosition;

        public Vector3 rightHandOffset;
        public Vector3 leftHandOffset;

        public LayerMask locomotionEnabledLayers;

        [Tooltip("Frictionless material for the head/body colliders so the body capsule never drags or snags on floors. Created at runtime if empty.")]
        public PhysicsMaterial bodyPhysicsMaterial;

        [Tooltip("Launch velocity keeps only the part along / away from the touched surface: the part pointing INTO it (e.g. leftover falling speed on landing) is removed, so you never get shoved into the ground.")]
        public bool removeIntoSurfaceVelocity = true;

        // layers that belong to the player's own body / tools / UI: never climbable
        private static readonly string[] PlayerOnlyLayers = { "Ignore Raycast", "LocalAvatar", "LeftHand", "RightHand", "LocalOnlyUI", "UI" };
        private Vector3 leftHandNormal = Vector3.up;
        private Vector3 rightHandNormal = Vector3.up;

        public bool wasLeftHandTouching;
        public bool wasRightHandTouching;

        public bool disableMovement = false;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
            }
            else
            {
                _instance = this;
            }
            InitializeValues();
        }

        public void InitializeValues()
        {
            playerRigidBody = GetComponent<Rigidbody>();
            // Smooth head/camera motion at 72/90 Hz Quest refresh: Interpolate + ContinuousDynamic so
            // per-frame transform reads land between physics ticks and nothing ever tunnels on a fast
            // wall-fling.
            playerRigidBody.interpolation = RigidbodyInterpolation.Interpolate;
            playerRigidBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            playerRigidBody.constraints = RigidbodyConstraints.FreezeRotation;

            // Settling doesn't make sense for a VR rig that is driven every frame; forcing the
            // rigidbody awake avoids a dead-zone pause after a long hang where the first push can
            // feel sticky.
            playerRigidBody.sleepThreshold = 0f;

            // Suppress spinning when the capsule clips a corner at high speed.
            playerRigidBody.angularDamping = 2.0f;

            SanitizeLocomotionLayers();
            ApplyBodyMaterial();

            // Safety defaults: a scene with velocityHistorySize = 0 in the inspector would otherwise
            // produce a zero-length velocity ring buffer and never generate a launch.
            if (velocityHistorySize <= 0) velocityHistorySize = Mathf.Max(2, defaultVelocityHistorySize);
            velocityHistorySize = Mathf.Max(2, velocityHistorySize);
            if (maxArmLength <= 0f) maxArmLength = 1.5f;
            if (unStickDistance <= 0f) unStickDistance = 1f;
            if (minimumRaycastDistance <= 0f) minimumRaycastDistance = 0.05f;

            velocityHistory = new Vector3[velocityHistorySize];
            denormalizedVelocityAverage = Vector3.zero;
            lastLeftHandPosition = leftHandFollower.transform.position;
            lastRightHandPosition = rightHandFollower.transform.position;
            lastHeadPosition = headCollider.transform.position;
            velocityIndex = 0;
            lastPosition = transform.position;
        }

        private float nextFrictionReassertTime;

        private void LateUpdate()
        {
            // Lightweight safety: if a tool or hot-reload cleared the frictionless material from the
            // head/body colliders (seen during in-editor material swaps or mode transitions:
            // Overworld ↔ Mines ↔ Kraken Caves ↔ KoTH), reassert it. Interval is throttled so the
            // scan is effectively free on Quest.
            if (frictionReassertInterval > 0f && Time.time >= nextFrictionReassertTime)
            {
                nextFrictionReassertTime = Time.time + frictionReassertInterval;
                if (bodyPhysicsMaterial == null) ApplyBodyMaterial();
                if (headCollider != null && headCollider.sharedMaterial != bodyPhysicsMaterial)
                    headCollider.sharedMaterial = bodyPhysicsMaterial;
                if (bodyCollider != null && bodyCollider.sharedMaterial != bodyPhysicsMaterial)
                    bodyCollider.sharedMaterial = bodyPhysicsMaterial;
            }
        }

        /// <summary>
        /// The hands must never push off the player's own body, hand followers, pickaxe, backpack or gadgets: strip every
        /// player-only layer from the climbable mask, and move any solid rig collider that still sits on a climbable layer
        /// onto "Ignore Raycast".
        /// </summary>
        private void SanitizeLocomotionLayers()
        {
            int mask = locomotionEnabledLayers.value;
            foreach (var layerName in PlayerOnlyLayers)
            {
                int l = LayerMask.NameToLayer(layerName);
                if (l >= 0) mask &= ~(1 << l);
            }
            if (mask != locomotionEnabledLayers.value)
            {
                Debug.LogWarning("[GorillaLocomotion] Removed player-only layers from locomotionEnabledLayers.", this);
                locomotionEnabledLayers = mask;
            }

            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            foreach (var c in transform.root.GetComponentsInChildren<Collider>(true))
            {
                if (c == headCollider || c == bodyCollider) continue;
                if ((mask & (1 << c.gameObject.layer)) == 0) continue;
                Debug.LogWarning("[GorillaLocomotion] Rig collider '" + c.name + "' was on a climbable layer; moved to Ignore Raycast.", c);
                c.gameObject.layer = ignore;
            }
        }

        private void ApplyBodyMaterial()
        {
            if (bodyPhysicsMaterial == null)
            {
                bodyPhysicsMaterial = new PhysicsMaterial("Gorilla Body (frictionless)")
                {
                    dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }
            if (headCollider != null) headCollider.sharedMaterial = bodyPhysicsMaterial;
            if (bodyCollider != null) bodyCollider.sharedMaterial = bodyPhysicsMaterial;
        }

        private Vector3 CurrentLeftHandPosition()
        {
            if ((PositionWithOffset(leftHandTransform, leftHandOffset) - headCollider.transform.position).magnitude < maxArmLength)
            {
                return PositionWithOffset(leftHandTransform, leftHandOffset);
            }
            else
            {
                return headCollider.transform.position + (PositionWithOffset(leftHandTransform, leftHandOffset) - headCollider.transform.position).normalized * maxArmLength;
            }
        }

        private Vector3 CurrentRightHandPosition()
        {
            if ((PositionWithOffset(rightHandTransform, rightHandOffset) - headCollider.transform.position).magnitude < maxArmLength)
            {
                return PositionWithOffset(rightHandTransform, rightHandOffset);
            }
            else
            {
                return headCollider.transform.position + (PositionWithOffset(rightHandTransform, rightHandOffset) - headCollider.transform.position).normalized * maxArmLength;
            }
        }

        private Vector3 PositionWithOffset(Transform transformToModify, Vector3 offsetVector)
        {
            return transformToModify.position + transformToModify.rotation * offsetVector;
        }

        private void Update()
        {
            bool leftHandColliding = false;
            bool rightHandColliding = false;
            Vector3 finalPosition;
            Vector3 rigidBodyMovement = Vector3.zero;
            Vector3 firstIterationLeftHand = Vector3.zero;
            Vector3 firstIterationRightHand = Vector3.zero;
            RaycastHit hitInfo;

            bodyCollider.transform.eulerAngles = new Vector3(0, headCollider.transform.eulerAngles.y, 0);

            //left hand

            Vector3 distanceTraveled = CurrentLeftHandPosition() - lastLeftHandPosition + Vector3.down * 2f * 9.8f * Time.deltaTime * Time.deltaTime;

            if (IterativeCollisionSphereCast(lastLeftHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, true, out Vector3 hitNormal))
            {
                leftHandNormal = hitNormal;
                //this lets you stick to the position you touch, as long as you keep touching the surface this will be the zero point for that hand
                if (wasLeftHandTouching)
                {
                    firstIterationLeftHand = lastLeftHandPosition - CurrentLeftHandPosition();
                }
                else
                {
                    firstIterationLeftHand = finalPosition - CurrentLeftHandPosition();
                }
                playerRigidBody.linearVelocity = Vector3.zero;

                leftHandColliding = true;
            }

            //right hand

            distanceTraveled = CurrentRightHandPosition() - lastRightHandPosition + Vector3.down * 2f * 9.8f * Time.deltaTime * Time.deltaTime;

            if (IterativeCollisionSphereCast(lastRightHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, true, out hitNormal))
            {
                rightHandNormal = hitNormal;
                if (wasRightHandTouching)
                {
                    firstIterationRightHand = lastRightHandPosition - CurrentRightHandPosition();
                }
                else
                {
                    firstIterationRightHand = finalPosition - CurrentRightHandPosition();
                }

                playerRigidBody.linearVelocity = Vector3.zero;

                rightHandColliding = true;
            }

            //average or add

            if ((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching))
            {
                //this lets you grab stuff with both hands at the same time
                rigidBodyMovement = (firstIterationLeftHand + firstIterationRightHand) / 2;
            }
            else
            {
                rigidBodyMovement = firstIterationLeftHand + firstIterationRightHand;
            }

            //check valid head movement

            if (IterativeCollisionSphereCast(lastHeadPosition, headCollider.radius, headCollider.transform.position + rigidBodyMovement - lastHeadPosition, defaultPrecision, out finalPosition, false, out _))
            {
                rigidBodyMovement = finalPosition - lastHeadPosition;
                //last check to make sure the head won't phase through geometry
                if (Physics.Raycast(lastHeadPosition, headCollider.transform.position - lastHeadPosition + rigidBodyMovement, out hitInfo, (headCollider.transform.position - lastHeadPosition + rigidBodyMovement).magnitude + headCollider.radius * defaultPrecision * 0.999f, locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
                {
                    rigidBodyMovement = lastHeadPosition - headCollider.transform.position;
                }
            }

            if (rigidBodyMovement != Vector3.zero)
            {
                transform.position = transform.position + rigidBodyMovement;
            }

            lastHeadPosition = headCollider.transform.position;

            //do final left hand position

            distanceTraveled = CurrentLeftHandPosition() - lastLeftHandPosition;

            if (IterativeCollisionSphereCast(lastLeftHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, !((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching)), out hitNormal))
            {
                leftHandNormal = hitNormal;
                lastLeftHandPosition = finalPosition;
                leftHandColliding = true;
            }
            else
            {
                lastLeftHandPosition = CurrentLeftHandPosition();
            }

            //do final right hand position

            distanceTraveled = CurrentRightHandPosition() - lastRightHandPosition;

            if (IterativeCollisionSphereCast(lastRightHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, !((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching)), out hitNormal))
            {
                rightHandNormal = hitNormal;
                lastRightHandPosition = finalPosition;
                rightHandColliding = true;
            }
            else
            {
                lastRightHandPosition = CurrentRightHandPosition();
            }

            StoreVelocities();

            if ((rightHandColliding || leftHandColliding) && !disableMovement)
            {
                Vector3 launch = denormalizedVelocityAverage;
                if (removeIntoSurfaceVelocity)
                {
                    // surface-normal handling: drop the part of the launch that points into the touched surface(s), so
                    // leftover falling speed on landing can't pin you to the ground; pushes off / along it are kept
                    if (leftHandColliding) launch -= Mathf.Min(0f, Vector3.Dot(launch, leftHandNormal)) * leftHandNormal;
                    if (rightHandColliding) launch -= Mathf.Min(0f, Vector3.Dot(launch, rightHandNormal)) * rightHandNormal;
                }
                if (launch.magnitude > velocityLimit)
                {
                    if (launch.magnitude * jumpMultiplier > maxJumpSpeed)
                    {
                        playerRigidBody.linearVelocity = launch.normalized * maxJumpSpeed;
                    }
                    else
                    {
                        playerRigidBody.linearVelocity = jumpMultiplier * launch;
                    }
                }
            }

            //check to see if left hand is stuck and we should unstick it

            if (leftHandColliding && (CurrentLeftHandPosition() - lastLeftHandPosition).magnitude > unStickDistance && !Physics.SphereCast(headCollider.transform.position, minimumRaycastDistance * defaultPrecision, CurrentLeftHandPosition() - headCollider.transform.position, out hitInfo, (CurrentLeftHandPosition() - headCollider.transform.position).magnitude - minimumRaycastDistance, locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
            {
                lastLeftHandPosition = CurrentLeftHandPosition();
                leftHandColliding = false;
            }

            //check to see if right hand is stuck and we should unstick it

            if (rightHandColliding && (CurrentRightHandPosition() - lastRightHandPosition).magnitude > unStickDistance && !Physics.SphereCast(headCollider.transform.position, minimumRaycastDistance * defaultPrecision, CurrentRightHandPosition() - headCollider.transform.position, out hitInfo, (CurrentRightHandPosition() - headCollider.transform.position).magnitude - minimumRaycastDistance, locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
            {
                lastRightHandPosition = CurrentRightHandPosition();
                rightHandColliding = false;
            }

            // Smooth follower: lerp for small deltas (removes Quest tracking noise from avatar hands);
            // snap on large jumps (respawn, minecart, grapple) so the avatar never lags far behind.
            const float snapThreshSq = 0.09f; // 0.3 m
            float lfAlpha = handFollowerSmoothSpeed > 0f ? Mathf.Min(1f, Time.deltaTime * handFollowerSmoothSpeed) : 1f;
            if ((leftHandFollower.position - lastLeftHandPosition).sqrMagnitude > snapThreshSq)
                leftHandFollower.position = lastLeftHandPosition;
            else
                leftHandFollower.position = Vector3.Lerp(leftHandFollower.position, lastLeftHandPosition, lfAlpha);

            if ((rightHandFollower.position - lastRightHandPosition).sqrMagnitude > snapThreshSq)
                rightHandFollower.position = lastRightHandPosition;
            else
                rightHandFollower.position = Vector3.Lerp(rightHandFollower.position, lastRightHandPosition, lfAlpha);

            wasLeftHandTouching = leftHandColliding;
            wasRightHandTouching = rightHandColliding;
        }

        private bool IterativeCollisionSphereCast(Vector3 startPosition, float sphereRadius, Vector3 movementVector, float precision, out Vector3 endPosition, bool singleHand, out Vector3 surfaceNormal)
        {
            surfaceNormal = Vector3.up;
            RaycastHit hitInfo;
            Vector3 movementToProjectedAboveCollisionPlane;
            Surface gorillaSurface;
            float slipPercentage;
            //first spherecast from the starting position to the final position
            if (CollisionsSphereCast(startPosition, sphereRadius * precision, movementVector, precision, out endPosition, out hitInfo))
            {
                // Non-kinematic Rigidbodies (ore chunks, physics props) are not valid locomotion surfaces.
                if (hitInfo.rigidbody != null && !hitInfo.rigidbody.isKinematic)
                {
                    endPosition = Vector3.zero;
                    return false;
                }

                //if we hit a surface, do a bit of a slide. this makes it so if you grab with two hands you don't stick 100%, and if you're pushing along a surface while braced with your head, your hand will slide a bit

                //take the surface normal that we hit, then along that plane, do a spherecast to a position a small distance away to account for moving perpendicular to that surface
                Vector3 firstPosition = endPosition;
                surfaceNormal = hitInfo.normal;
                gorillaSurface = hitInfo.collider.GetComponent<Surface>();
                slipPercentage = gorillaSurface != null ? gorillaSurface.slipPercentage : (!singleHand ? defaultSlideFactor : 0.001f);
                movementToProjectedAboveCollisionPlane = Vector3.ProjectOnPlane(startPosition + movementVector - firstPosition, hitInfo.normal) * slipPercentage;
                if (CollisionsSphereCast(endPosition, sphereRadius, movementToProjectedAboveCollisionPlane, precision * precision, out endPosition, out hitInfo))
                {
                    //if we hit trying to move perpendicularly, stop there and our end position is the final spot we hit
                    return true;
                }
                //if not, try to move closer towards the true point to account for the fact that the movement along the normal of the hit could have moved you away from the surface
                else if (CollisionsSphereCast(movementToProjectedAboveCollisionPlane + firstPosition, sphereRadius, startPosition + movementVector - (movementToProjectedAboveCollisionPlane + firstPosition), precision * precision * precision, out endPosition, out hitInfo))
                {
                    //if we hit, then return the spot we hit
                    return true;
                }
                else
                {
                    //this shouldn't really happe, since this means that the sliding motion got you around some corner or something and let you get to your final point. back off because something strange happened, so just don't do the slide
                    endPosition = firstPosition;
                    return true;
                }
            }
            //as kind of a sanity check, try a smaller spherecast. this accounts for times when the original spherecast was already touching a surface so it didn't trigger correctly
            else if (CollisionsSphereCast(startPosition, sphereRadius * precision * 0.66f, movementVector.normalized * (movementVector.magnitude + sphereRadius * precision * 0.34f), precision * 0.66f, out endPosition, out hitInfo))
            {
                if (hitInfo.rigidbody != null && !hitInfo.rigidbody.isKinematic)
                {
                    endPosition = Vector3.zero;
                    return false;
                }
                surfaceNormal = hitInfo.normal;
                endPosition = startPosition;
                return true;
            } else
            {
                endPosition = Vector3.zero;
                return false;
            }
        }

        private bool CollisionsSphereCast(Vector3 startPosition, float sphereRadius, Vector3 movementVector, float precision, out Vector3 finalPosition, out RaycastHit hitInfo)
        {
            //kind of like a souped up spherecast. includes checks to make sure that the sphere we're using, if it touches a surface, is pushed away the correct distance (the original sphereradius distance). since you might
            //be pushing into sharp corners, this might not always be valid, so that's what the extra checks are for

            //initial spherecase
            RaycastHit innerHit;
            if (Physics.SphereCast(startPosition, sphereRadius * precision, movementVector, out hitInfo, movementVector.magnitude + sphereRadius * (1 - precision), locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
            {
                //if we hit, we're trying to move to a position a sphereradius distance from the normal
                finalPosition = hitInfo.point + hitInfo.normal * sphereRadius;

                //check a spherecase from the original position to the intended final position
                if (Physics.SphereCast(startPosition, sphereRadius * precision * precision, finalPosition - startPosition, out innerHit, (finalPosition - startPosition).magnitude + sphereRadius * (1 - precision * precision), locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
                {
                    finalPosition = startPosition + (finalPosition - startPosition).normalized * Mathf.Max(0, hitInfo.distance - sphereRadius * (1f - precision * precision));
                    hitInfo = innerHit;
                }
                //bonus raycast check to make sure that something odd didn't happen with the spherecast. helps prevent clipping through geometry
                else if (Physics.Raycast(startPosition, finalPosition - startPosition, out innerHit, (finalPosition - startPosition).magnitude + sphereRadius * precision * precision * 0.999f, locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
                {
                    finalPosition = startPosition;
                    hitInfo = innerHit;
                    return true;
                }
                return true;
            }
            //anti-clipping through geometry check
            else if (Physics.Raycast(startPosition, movementVector, out hitInfo, movementVector.magnitude + sphereRadius * precision * 0.999f, locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore))
            {
                finalPosition = startPosition;
                return true;
            }
            else
            {
                finalPosition = Vector3.zero;
                return false;
            }
        }

        public bool IsHandTouching(bool forLeftHand)
        {
            if (forLeftHand)
            {
                return wasLeftHandTouching;
            }
            else
            {
                return wasRightHandTouching;
            }
        }

        public void Turn(float degrees)
        {
            transform.RotateAround(headCollider.transform.position, transform.up, degrees);
            denormalizedVelocityAverage = Quaternion.Euler(0, degrees, 0) * denormalizedVelocityAverage;
            for (int i = 0; i < velocityHistory.Length; i++)
            {
                velocityHistory[i] = Quaternion.Euler(0, degrees, 0) * velocityHistory[i];
            }
        }

        private void StoreVelocities()
        {
            velocityIndex = (velocityIndex + 1) % velocityHistorySize;
            Vector3 oldestVelocity = velocityHistory[velocityIndex];
            Vector3 frameDelta = transform.position - lastPosition;
            // Teleport / tracking-glitch rejection: a displacement larger than velocitySampleRejectDistance
            // in a single frame is almost certainly a respawn, grapple snap, headset recentre or a
            // physics tunnel. Dropping it here keeps launches clean — no spurious giant fling after a
            // scene reset or a minecart ride end.
            if (frameDelta.sqrMagnitude > velocitySampleRejectDistance * velocitySampleRejectDistance)
            {
                currentVelocity = Vector3.zero;
            }
            else
            {
                currentVelocity = Time.deltaTime > 0f ? frameDelta / Time.deltaTime : Vector3.zero;
            }
            denormalizedVelocityAverage += (currentVelocity - oldestVelocity) / (float)velocityHistorySize;
            velocityHistory[velocityIndex] = currentVelocity;
            lastPosition = transform.position;
        }
    }
}