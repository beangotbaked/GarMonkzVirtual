namespace GarMonkz.Networking
{
    using Fusion;
    using UnityEngine;

    /// <summary>
    /// On the avatar this client owns, copies the local Gorilla Rig's head and hands onto the
    /// networked Head / Left Hand / Right Hand every tick, and hides the avatar's meshes so you
    /// don't see your own body. On remote avatars it does nothing: their NetworkTransforms drive them.
    /// </summary>
    public class NetworkPlayerRigSync : NetworkBehaviour
    {
        [Header("Networked avatar parts")]
        [SerializeField] private Transform head;
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightHand;

        [Tooltip("Use the Gorilla Rig's hand followers (where the hands actually are after collision) instead of the raw controller transforms.")]
        [SerializeField] private bool useHandFollowers = true;

        private Transform localHead;
        private Transform localLeftHand;
        private Transform localRightHand;
        private Transform localLeftRotation;
        private Transform localRightRotation;

        public override void Spawned()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            var rig = GorillaLocomotion.Player.Instance != null
                ? GorillaLocomotion.Player.Instance
                : FindFirstObjectByType<GorillaLocomotion.Player>();

            if (rig == null)
            {
                Debug.LogWarning("[NetworkPlayerRigSync] No local Gorilla Rig (Player) found in the scene.", this);
                return;
            }

            localHead = rig.headCollider.transform;
            localLeftHand = useHandFollowers ? rig.leftHandFollower : rig.leftHandTransform;
            localRightHand = useHandFollowers ? rig.rightHandFollower : rig.rightHandTransform;
            // Hand followers only ever get a position, so the hands' rotation always comes from the controllers
            // (this is what turns the avatar's pickaxe with the wrist).
            localLeftRotation = rig.leftHandTransform;
            localRightRotation = rig.rightHandTransform;

            // Hide our own avatar from our own camera; other players still see it.
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            CopyFromRig();
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority)
            {
                CopyFromRig();
            }
        }

        public override void Render()
        {
            // Keeps the owned avatar in step with the headset between ticks (e.g. for the voice source position).
            if (HasStateAuthority)
            {
                CopyFromRig();
            }
        }

        private void CopyFromRig()
        {
            Copy(localHead, localHead, head);
            Copy(localLeftHand, localLeftRotation, leftHand);
            Copy(localRightHand, localRightRotation, rightHand);
        }

        private static void Copy(Transform positionFrom, Transform rotationFrom, Transform to)
        {
            if (positionFrom != null && to != null)
            {
                to.SetPositionAndRotation(positionFrom.position, rotationFrom != null ? rotationFrom.rotation : positionFrom.rotation);
            }
        }
    }
}
