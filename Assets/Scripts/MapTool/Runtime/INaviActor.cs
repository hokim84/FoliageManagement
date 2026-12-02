using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// A moving object that takes up room on the navigation grid: an NPC, a cart, a parked vehicle, a pushed crate.
    /// Call <see cref="MapNavigationGrid.UpdatePosition"/> (or <see cref="MapNavigation.UpdatePosition"/>) whenever it has
    /// moved, and <see cref="MapNavigationGrid.RemoveActor"/> when it goes away. Profiles it blocks then route around it
    /// by the same rules as baked occupants: its kind against the profile's Blocked By, its height against Max Step, and
    /// the profile's clearance around its outline. <see cref="MapNavActor"/> is a ready-made component that does all this.
    /// </summary>
    public interface INaviActor
    {
        /// <summary>Which profiles it blocks (each profile's Blocked By).</summary>
        MapNavKind NavKind { get; }
        MapNavShape NavShape { get; }
        /// <summary>Circle: x is the radius. Box: half width and half depth before yaw.</summary>
        Vector2 NavHalfExtents { get; }
        /// <summary>Height above the ground in meters. Profiles step over actors no taller than their Max Step.</summary>
        float NavHeight { get; }
        /// <summary>World position of the outline's centre; only X and Z are used.</summary>
        Vector3 NavPosition { get; }
        /// <summary>Rotation of a box around the vertical axis, degrees.</summary>
        float NavYaw { get; }
    }
}
