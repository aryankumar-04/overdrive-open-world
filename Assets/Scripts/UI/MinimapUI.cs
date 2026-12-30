using UnityEngine;
using Overdrive.Car;

namespace Overdrive.UI
{
    /// <summary>
    /// Bottom-left circular minimap using a pre-rendered top-down texture (no second live camera).
    /// Rotates with car heading so the fixed orange arrow always points up (direction of travel).
    /// </summary>
    public class MinimapUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private RectTransform rotatePivot;
        [SerializeField] private RectTransform mapImageRect;

        [Header("World Bounds Matching Pre-Rendered Map Texture (Square 1:1)")]
        [SerializeField] private Vector2 worldMinXZ = new Vector2(-2060f, -200f);
        [SerializeField] private Vector2 worldMaxXZ = new Vector2(1940f, 3800f);

        private void Start()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
        }

        private void LateUpdate()
        {
            if (car == null || rotatePivot == null || mapImageRect == null) return;

            Vector3 pos = car.transform.position;
            float u = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, pos.x);
            float v = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, pos.z);

            Vector2 size = mapImageRect.sizeDelta;
            // Shift map opposite to car UV offset so player remains dead-center under the fixed arrow.
            float offsetX = (0.5f - u) * size.x;
            float offsetY = (0.5f - v) * size.y;
            mapImageRect.anchoredPosition = new Vector2(offsetX, offsetY);

            // Heading-up rotation: car turning right (+Y yaw) rotates map CCW (+Z) so ahead stays UP.
            float yaw = car.transform.eulerAngles.y;
            rotatePivot.localRotation = Quaternion.Euler(0f, 0f, yaw);
        }

        public void SetWorldBounds(Vector2 minXZ, Vector2 maxXZ)
        {
            worldMinXZ = minXZ;
            worldMaxXZ = maxXZ;
        }

        public void Bind(CarController targetCar, RectTransform pivot, RectTransform mapRect)
        {
            car = targetCar;
            rotatePivot = pivot;
            mapImageRect = mapRect;
        }
    }
}
