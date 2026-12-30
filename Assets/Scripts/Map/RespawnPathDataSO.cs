using UnityEngine;

namespace Overdrive.Map
{
    [System.Serializable]
    public struct RoadRespawnPoint
    {
        public Vector3 Position;
        public Vector3 Forward;
    }

    /// <summary>
    /// Stores precomputed road positions and forward directions for fast nearest-road respawn.
    /// </summary>
    [CreateAssetMenu(fileName = "OpenWorld_RespawnPaths", menuName = "Overdrive/Respawn Path Data")]
    public class RespawnPathDataSO : ScriptableObject
    {
        public RoadRespawnPoint[] Points = System.Array.Empty<RoadRespawnPoint>();

        public bool TryFindNearest(Vector3 worldPos, out Vector3 respawnPos, out Quaternion respawnRot)
        {
            respawnPos = worldPos + Vector3.up * 1.0f;
            respawnRot = Quaternion.identity;
            if (Points == null || Points.Length == 0) return false;

            float bestDistSq = float.MaxValue;
            int bestIdx = 0;
            for (int i = 0; i < Points.Length; i++)
            {
                float dx = Points[i].Position.x - worldPos.x;
                float dz = Points[i].Position.z - worldPos.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestIdx = i;
                }
            }

            var pt = Points[bestIdx];
            respawnPos = pt.Position + Vector3.up * 0.45f;
            Vector3 fwd = Vector3.ProjectOnPlane(pt.Forward, Vector3.up);
            respawnRot = fwd.sqrMagnitude > 0.001f ? Quaternion.LookRotation(fwd.normalized, Vector3.up) : Quaternion.identity;
            return true;
        }
    }
}
