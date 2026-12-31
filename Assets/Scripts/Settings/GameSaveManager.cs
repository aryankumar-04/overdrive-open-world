using System;
using System.IO;
using UnityEngine;
using Overdrive.Car;
using Overdrive.Lights;
using Overdrive.Map;

namespace Overdrive.Settings
{
    [Serializable]
    public class OverdriveSaveData
    {
        public int version = 1;
        public float posX;
        public float posY;
        public float posZ;
        public float rotX;
        public float rotY;
        public float rotZ;
        public float rotW = 1f;
        public float timeOfDayHours = 7.0f;
        public int timeOfDayMode = (int)TimeOfDayMode.AutoCycle;
        public bool hasWaypoint;
        public float waypointX;
        public float waypointZ;
        public string savedAtUtc;
    }

    /// <summary>
    /// Atomic JSON save/load manager for Overdrive progression:
    /// saves car position/rotation, time of day + mode, and active waypoint.
    /// Never saves when flipped, airborne, or underwater. Corrupt saves fail safely (never crash).
    /// </summary>
    public class GameSaveManager : MonoBehaviour
    {
        private const string SaveFileName = "overdrive_save.json";
        private const float AutoSaveIntervalSeconds = 30f;
        private const float OceanWaterLevelY = -0.45f;

        [SerializeField] private CarController car;
        [SerializeField] private EnvironmentDayNight dayNight;
        [SerializeField] private WaypointManager waypointManager;

        public string SaveFilePath => Path.Combine(Application.persistentDataPath, SaveFileName);
        public bool HasValidSave { get; private set; }
        public OverdriveSaveData CachedSave { get; private set; }
        public bool AutoSaveEnabled { get; set; }

        private float _autoSaveTimer;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (dayNight == null) dayNight = FindAnyObjectByType<EnvironmentDayNight>();
            if (waypointManager == null) waypointManager = FindAnyObjectByType<WaypointManager>();
            TryLoadSave();
        }

        private void Update()
        {
            if (!AutoSaveEnabled || Time.timeScale <= 0f) return;
            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= AutoSaveIntervalSeconds)
            {
                _autoSaveTimer = 0f;
                TrySaveGame("autosave");
            }
        }

        private void OnApplicationQuit()
        {
            if (AutoSaveEnabled)
                TrySaveGame("quit");
        }

        public bool CanSafelySaveCar()
        {
            if (car == null) return false;
            var st = car.State;
            Vector3 p = car.transform.position;

            if (!IsFinite(p.x) || !IsFinite(p.y) || !IsFinite(p.z)) return false;
            if (st.IsFlipped) return false;
            if (st.GroundedWheels < 2) return false;
            if (p.y < OceanWaterLevelY + 0.1f) return false;
            return true;
        }

        public bool TrySaveGame(string reason = "manual")
        {
            if (!CanSafelySaveCar())
                return false;

            try
            {
                Vector3 p = car.transform.position;
                Quaternion r = car.transform.rotation;
                if (!IsValidQuaternion(r)) return false;

                var data = new OverdriveSaveData
                {
                    version = 1,
                    posX = p.x,
                    posY = p.y,
                    posZ = p.z,
                    rotX = r.x,
                    rotY = r.y,
                    rotZ = r.z,
                    rotW = r.w,
                    timeOfDayHours = dayNight != null ? dayNight.TimeOfDayHours : 7.0f,
                    timeOfDayMode = dayNight != null ? (int)dayNight.Mode : (int)TimeOfDayMode.AutoCycle,
                    hasWaypoint = waypointManager != null && waypointManager.HasWaypoint,
                    waypointX = waypointManager != null ? waypointManager.WaypointWorldXZ.x : 0f,
                    waypointZ = waypointManager != null ? waypointManager.WaypointWorldXZ.y : 0f,
                    savedAtUtc = DateTime.UtcNow.ToString("o")
                };

                string json = JsonUtility.ToJson(data, prettyPrint: true);
                string path = SaveFilePath;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);

                // Never treat a default (0, 0) coordinate as a valid saved waypoint
                if (data.hasWaypoint && new Vector2(data.waypointX, data.waypointZ).sqrMagnitude <= 0.01f)
                    data.hasWaypoint = false;

                CachedSave = data;
                HasValidSave = true;
                _autoSaveTimer = 0f;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Overdrive] Save failed safely ({reason}): {ex.Message}");
                return false;
            }
        }

        public bool TryLoadSave()
        {
            HasValidSave = false;
            CachedSave = null;

            string path = SaveFilePath;
            if (!File.Exists(path)) return false;

            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return false;

                var data = JsonUtility.FromJson<OverdriveSaveData>(json);
                if (data == null || !ValidateSave(data))
                {
                    Debug.LogWarning("[Overdrive] Existing save file was damaged or invalid; Continue disabled safely.");
                    return false;
                }

                // Never treat a default (0, 0) coordinate as a valid saved waypoint
                if (data.hasWaypoint && new Vector2(data.waypointX, data.waypointZ).sqrMagnitude <= 0.01f)
                    data.hasWaypoint = false;

                CachedSave = data;
                HasValidSave = true;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Overdrive] Could not read save file safely: {ex.Message}");
                return false;
            }
        }

        public void DeleteSave()
        {
            try
            {
                string path = SaveFilePath;
                if (File.Exists(path)) File.Delete(path);
                string tmp = path + ".tmp";
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Overdrive] Delete save warning: {ex.Message}");
            }
            CachedSave = null;
            HasValidSave = false;
            _autoSaveTimer = 0f;
        }

        private static bool ValidateSave(OverdriveSaveData d)
        {
            if (d.version != 1) return false;
            if (!IsFinite(d.posX) || !IsFinite(d.posY) || !IsFinite(d.posZ)) return false;
            if (Mathf.Abs(d.posX) > 10000f || Mathf.Abs(d.posZ) > 10000f || d.posY < -50f || d.posY > 500f) return false;
            if (d.posY < OceanWaterLevelY - 0.1f) return false;
            var q = new Quaternion(d.rotX, d.rotY, d.rotZ, d.rotW);
            if (!IsValidQuaternion(q)) return false;
            // Ensure saved car isn't upside down
            if (Vector3.Dot(q * Vector3.up, Vector3.up) < 0.25f) return false;
            if (!IsFinite(d.timeOfDayHours)) return false;
            if (d.timeOfDayMode < 0 || d.timeOfDayMode > 2) return false;
            if (d.hasWaypoint && (!IsFinite(d.waypointX) || !IsFinite(d.waypointZ))) return false;
            return true;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static bool IsValidQuaternion(Quaternion q)
        {
            if (!IsFinite(q.x) || !IsFinite(q.y) || !IsFinite(q.z) || !IsFinite(q.w)) return false;
            float mag = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            return mag > 0.25f && mag < 4.0f;
        }

        public void Bind(CarController c, EnvironmentDayNight dn, WaypointManager wm)
        {
            car = c;
            dayNight = dn;
            waypointManager = wm;
        }
    }
}
