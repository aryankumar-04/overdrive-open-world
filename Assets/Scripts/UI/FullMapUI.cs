using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;

namespace Overdrive.UI
{
    /// <summary>
    /// Full-screen top-down map opened with M (pauses game while open).
    /// Uses pre-rendered texture with a live player arrow.
    /// </summary>
    public class FullMapUI : MonoBehaviour
    {
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private PauseMenuUI pauseMenu;
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private RectTransform mapAreaRect;
        [SerializeField] private RectTransform playerArrowRect;

        [Header("World Bounds Matching Pre-Rendered Map Texture")]
        [SerializeField] private Vector2 worldMinXZ = new Vector2(-2060f, -200f);
        [SerializeField] private Vector2 worldMaxXZ = new Vector2(1940f, 3800f);

        public bool IsOpen { get; private set; }

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<PauseMenuUI>();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (inputReader != null)
                inputReader.OnMapToggle += ToggleMap;
        }

        private void OnDisable()
        {
            if (inputReader != null)
                inputReader.OnMapToggle -= ToggleMap;
        }

        public void ToggleMap()
        {
            if (pauseMenu != null && pauseMenu.IsPaused) return;
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (panelRoot != null) panelRoot.SetActive(open);
            Time.timeScale = open ? 0f : 1f;
            AudioListener.pause = open;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            if (open) UpdateArrow();
        }

        private void Update()
        {
            if (IsOpen) UpdateArrow();
        }

        private void UpdateArrow()
        {
            if (car == null || mapAreaRect == null || playerArrowRect == null) return;
            Vector3 pos = car.transform.position;
            float u = Mathf.Clamp01(Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, pos.x));
            float v = Mathf.Clamp01(Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, pos.z));

            Vector2 size = mapAreaRect.rect.size;
            playerArrowRect.anchoredPosition = new Vector2((u - 0.5f) * size.x, (v - 0.5f) * size.y);
            // On a North-up full map, car yaw right (+Y) rotates arrow CW (-Z).
            playerArrowRect.localRotation = Quaternion.Euler(0f, 0f, -car.transform.eulerAngles.y);
        }

        public void Bind(CarController targetCar, CarInputReader input, PauseMenuUI pause, GameObject root, RectTransform area, RectTransform arrow)
        {
            car = targetCar;
            inputReader = input;
            pauseMenu = pause;
            panelRoot = root;
            mapAreaRect = area;
            playerArrowRect = arrow;
        }
    }
}
