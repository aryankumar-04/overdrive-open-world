using UnityEngine;
using Overdrive.Car;

namespace Overdrive.Map
{
    /// <summary>
    /// Respawns the car on the nearest road facing along it (zero speed) when falling into water or off the map.
    /// </summary>
    public class WaterRespawnTrigger : MonoBehaviour
    {
        [SerializeField] private RespawnPathDataSO respawnData;
        [SerializeField] private CarController car;
        [SerializeField] private ChunkStreamer chunkStreamer;

        [Header("Global Off-Map Fallback (enabled on manager instance)")]
        [SerializeField] private bool monitorOffMapBounds;
        [SerializeField] private float minWorldY = -10f;
        [SerializeField] private Vector2 boundsMinXZ = new Vector2(-2400f, -1800f);
        [SerializeField] private Vector2 boundsMaxXZ = new Vector2(2000f, 1600f);

        private float _cooldown;

        public void Configure(RespawnPathDataSO data, CarController targetCar, ChunkStreamer streamer, bool checkBounds = false)
        {
            respawnData = data;
            car = targetCar;
            chunkStreamer = streamer;
            monitorOffMapBounds = checkBounds;
        }

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (chunkStreamer == null) chunkStreamer = FindAnyObjectByType<ChunkStreamer>();
        }

        private void Update()
        {
            if (_cooldown > 0f) _cooldown -= Time.deltaTime;
            if (!monitorOffMapBounds || car == null || _cooldown > 0f) return;

            Vector3 p = car.transform.position;
            bool outOfBounds = p.y < minWorldY
                               || p.x < boundsMinXZ.x || p.x > boundsMaxXZ.x
                               || p.z < boundsMinXZ.y || p.z > boundsMaxXZ.y;
            if (outOfBounds)
            {
                RespawnCar(p);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_cooldown > 0f || other == null) return;
            var hitCar = other.GetComponentInParent<CarController>();
            if (hitCar == null) return;

            if (car == null) car = hitCar;
            hitCar.NotifyWaterSplash();
            RespawnCar(hitCar.transform.position);
        }

        private void RespawnCar(Vector3 fromPos)
        {
            if (car == null) return;
            _cooldown = 1.25f;

            Vector3 targetPos = fromPos + Vector3.up * 2f;
            Quaternion targetRot = Quaternion.identity;

            if (respawnData != null)
            {
                respawnData.TryFindNearest(fromPos, out targetPos, out targetRot);
            }

            if (chunkStreamer != null)
                chunkStreamer.ForceLoadAround(targetPos, 450f);

            // Raycast down onto actual road mesh to avoid spawning inside or hovering above pavement
            Physics.SyncTransforms();
            if (Physics.Raycast(targetPos + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 25f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetPos.y = hit.point.y + 0.25f;
            }

            car.ResetTo(targetPos, targetRot);
            Debug.Log($"[Overdrive] Respawned car on nearest road at {targetPos:F1}.");
        }
    }
}
