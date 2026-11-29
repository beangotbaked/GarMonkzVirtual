namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Keeps a hand-held tool rotated with a controller. Gorilla Locomotion's hand followers only get a
    /// position (never a rotation), so a tool parented to one would otherwise never turn with your wrist.
    /// </summary>
    public class HandToolMount : MonoBehaviour
    {
        [Tooltip("Transform whose rotation the tool follows (e.g. RightHand Controller).")]
        [SerializeField] private Transform rotationSource;

        [Tooltip("Extra rotation applied on top of the controller's, to angle the tool in the hand.")]
        [SerializeField] private Vector3 rotationOffset = new Vector3(90f, 0f, 0f);

        private void LateUpdate()
        {
            if (rotationSource != null)
            {
                transform.rotation = rotationSource.rotation * Quaternion.Euler(rotationOffset);
            }
        }
    }
}
