using UnityEngine;

namespace Overdrive.Car
{
    /// <summary>
    /// Attach to ground/road colliders so the car wheels detect surface grip changes.
    /// Defaults to Road if missing.
    /// </summary>
    public class SurfaceTag : MonoBehaviour
    {
        public SurfaceType SurfaceType = SurfaceType.Road;
    }
}
