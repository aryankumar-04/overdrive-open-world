using System.Collections.Generic;
using UnityEngine;
using Overdrive.Car;

namespace Overdrive.Map
{
    [System.Serializable]
    public class MapChunkEntry
    {
        public string Name;
        public Vector3 Center;
        public GameObject Prefab;
        [System.NonSerialized] public GameObject Instance;
        [System.NonSerialized] public bool IsLoaded;
    }

    /// <summary>
    /// Streams map chunks around the player car with hysteresis and amortized per-frame loading to avoid stutter.
    /// Supports dynamic load/unload radii for Low/Medium/High graphics presets.
    /// </summary>
    public class ChunkStreamer : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private MapChunkEntry[] chunks = System.Array.Empty<MapChunkEntry>();
        [SerializeField] private float loadRadiusMeters = 680f;
        [SerializeField] private float unloadRadiusMeters = 880f;
        [SerializeField] private int maxLoadsPerFrame = 1;
        [SerializeField] private float checkIntervalSeconds = 0.2f;

        private Transform _chunkParent;
        private float _checkTimer;
        private readonly Queue<MapChunkEntry> _pendingLoads = new Queue<MapChunkEntry>();

        public int LoadedChunkCount { get; private set; }
        public int TotalChunkCount => chunks != null ? chunks.Length : 0;

        private void Awake()
        {
            if (target == null)
            {
                var car = FindAnyObjectByType<CarController>();
                if (car != null) target = car.transform;
            }
            var holder = new GameObject("LoadedChunks");
            holder.transform.SetParent(transform, false);
            _chunkParent = holder.transform;

            // Synchronously load immediate spawn area BEFORE first physics tick so car lands on solid road!
            if (target != null)
                ForceLoadAround(target.position, loadRadiusMeters);
        }

        public void SetDistances(float loadRadius, float unloadRadius)
        {
            loadRadiusMeters = Mathf.Max(300f, loadRadius);
            unloadRadiusMeters = Mathf.Max(loadRadiusMeters + 120f, unloadRadius);
        }

        public float LoadRadiusMeters => loadRadiusMeters;

        public List<MapChunkEntry> GetChunksInRadius(Vector3 worldPos, float radius)
        {
            var result = new List<MapChunkEntry>();
            if (chunks == null) return result;
            float rSq = radius * radius;
            for (int i = 0; i < chunks.Length; i++)
            {
                var c = chunks[i];
                if (c == null || c.Prefab == null) continue;
                float dx = c.Center.x - worldPos.x;
                float dz = c.Center.z - worldPos.z;
                if (dx * dx + dz * dz <= rSq)
                    result.Add(c);
            }
            return result;
        }

        public void EnsureChunkLoaded(MapChunkEntry entry)
        {
            if (entry != null && entry.Prefab != null && !entry.IsLoaded)
                LoadChunkImmediate(entry);
        }

        public void ForceLoadAround(Vector3 worldPos, float radius)
        {
            if (chunks == null) return;
            float rSq = radius * radius;
            for (int i = 0; i < chunks.Length; i++)
            {
                var c = chunks[i];
                if (c == null || c.Prefab == null) continue;
                float dx = c.Center.x - worldPos.x;
                float dz = c.Center.z - worldPos.z;
                if (dx * dx + dz * dz <= rSq && !c.IsLoaded)
                {
                    LoadChunkImmediate(c);
                }
            }
        }

        private void Update()
        {
            if (target == null || chunks == null) return;

            _checkTimer += Time.unscaledDeltaTime;
            if (_checkTimer >= checkIntervalSeconds)
            {
                _checkTimer = 0f;
                EvaluateChunks(target.position);
            }

            // Amortize chunk instantiations/activations (zero hitch when crossing borders!)
            int done = 0;
            while (_pendingLoads.Count > 0 && done < maxLoadsPerFrame)
            {
                var entry = _pendingLoads.Dequeue();
                if (!entry.IsLoaded)
                {
                    LoadChunkImmediate(entry);
                    done++;
                }
            }
        }

        private void EvaluateChunks(Vector3 pos)
        {
            float loadSq = loadRadiusMeters * loadRadiusMeters;
            float unloadSq = unloadRadiusMeters * unloadRadiusMeters;

            for (int i = 0; i < chunks.Length; i++)
            {
                var c = chunks[i];
                if (c == null || c.Prefab == null) continue;

                float dx = c.Center.x - pos.x;
                float dz = c.Center.z - pos.z;
                float dSq = dx * dx + dz * dz;

                if (!c.IsLoaded && dSq <= loadSq && !_pendingLoads.Contains(c))
                {
                    _pendingLoads.Enqueue(c);
                }
                else if (c.IsLoaded && dSq > unloadSq)
                {
                    UnloadChunk(c);
                }
            }
        }

        private void LoadChunkImmediate(MapChunkEntry c)
        {
            if (c.Instance == null)
            {
                c.Instance = Instantiate(c.Prefab, Vector3.zero, Quaternion.identity, _chunkParent);
                c.Instance.name = c.Name;
            }
            else
            {
                c.Instance.SetActive(true);
            }
            c.IsLoaded = true;
            LoadedChunkCount++;
        }

        private void UnloadChunk(MapChunkEntry c)
        {
            if (c.Instance != null)
            {
                // Keep inactive pooled GameObject to avoid GC spikes during driving; destroy only if memory tight.
                c.Instance.SetActive(false);
            }
            c.IsLoaded = false;
            LoadedChunkCount = Mathf.Max(0, LoadedChunkCount - 1);
        }

        public void SetChunks(Transform targetTransform, MapChunkEntry[] entries)
        {
            target = targetTransform;
            chunks = entries;
        }
    }
}
