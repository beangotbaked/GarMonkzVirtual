namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>Anything a GorillaHand can pick up with the grip (ore chunks, dynamite, the drone core...).</summary>
    public interface IHandGrabbable
    {
        Transform transform { get; }
        bool CanGrab { get; }
        void Grab(GorillaHand hand);
        void Release(Vector3 velocity);
    }

    /// <summary>
    /// A tool that stays in the hand after the grip is let go (so you can still climb with it), like a pickaxe.
    /// Squeezing the grip again drops it.
    /// </summary>
    public interface IStickyGrabbable : IHandGrabbable { }
}
