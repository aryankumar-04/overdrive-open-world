using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Overdrive.Car;

namespace Overdrive.Settings
{
    /// <summary>
    /// Handles preset-aware dynamic post-processing and sunlit atmospheric dust motes:
    /// - Speed-based URP Motion Blur on High only (0 at low speed, smooth ramp to max at 150-305 km/h).
    /// - Low-count pooled sunlit dust motes near camera on High only.
    /// Never modifies CameraRigController FOV widening.
    /// </summary>
    public class DynamicPostProcessController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Volume globalVolume;
        [SerializeField] private ParticleSystem dustMotesSystem;

        [Header("Speed Motion Blur (High Preset Only)")]
        [SerializeField] private float blurStartSpeedKmh = 60f;
        [SerializeField] private float blurFullSpeedKmh = 285f;
        [SerializeField] private float maxBlurIntensity = 0.26f;
        [SerializeField] private float blurSmoothRate = 6f;

        private bool _highPresetActive;
        private float _currentBlur;
        private MotionBlur _motionBlur;
        private VolumeProfile _cachedProfile;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
        }

        public void SetPresetMode(GraphicsPreset preset, VolumeProfile activeProfile)
        {
            _highPresetActive = (preset == GraphicsPreset.High);
            if (globalVolume != null && activeProfile != null)
            {
                globalVolume.sharedProfile = activeProfile;
                _cachedProfile = null;
                _motionBlur = null;
            }

            RefreshMotionBlurHandle();
            if (_motionBlur != null && !_highPresetActive)
            {
                _currentBlur = 0f;
                _motionBlur.intensity.overrideState = true;
                _motionBlur.intensity.value = 0f;
                _motionBlur.active = false;
            }

            if (dustMotesSystem != null)
            {
                if (_highPresetActive)
                {
                    if (!dustMotesSystem.isPlaying) dustMotesSystem.Play();
                    dustMotesSystem.gameObject.SetActive(true);
                }
                else
                {
                    dustMotesSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    dustMotesSystem.gameObject.SetActive(false);
                }
            }
        }

        private void LateUpdate()
        {
            if (!_highPresetActive) return;

            // Keep sunlit dust motes volume centered around camera
            if (dustMotesSystem != null && mainCamera != null)
            {
                dustMotesSystem.transform.position = mainCamera.transform.position + mainCamera.transform.forward * 10f;
            }

            RefreshMotionBlurHandle();
            if (_motionBlur == null) return;

            float speed = car != null ? car.State.SpeedKmh : 0f;
            float norm = Mathf.InverseLerp(blurStartSpeedKmh, blurFullSpeedKmh, speed);
            float target = norm * norm * (3f - 2f * norm) * maxBlurIntensity;

            float dt = Time.deltaTime;
            if (dt > 0f)
                _currentBlur = Mathf.Lerp(_currentBlur, target, 1f - Mathf.Exp(-blurSmoothRate * dt));

            bool shouldEnable = _currentBlur > 0.004f;
            if (_motionBlur.active != shouldEnable)
                _motionBlur.active = shouldEnable;

            _motionBlur.intensity.overrideState = true;
            _motionBlur.intensity.value = _currentBlur;
        }

        private void RefreshMotionBlurHandle()
        {
            if (globalVolume == null || globalVolume.sharedProfile == null) return;
            if (_cachedProfile == globalVolume.sharedProfile) return;
            _cachedProfile = globalVolume.sharedProfile;
            _cachedProfile.TryGet(out _motionBlur);
        }

        public void BindReferences(CarController targetCar, Camera cam, Volume vol, ParticleSystem motes)
        {
            car = targetCar;
            mainCamera = cam;
            globalVolume = vol;
            dustMotesSystem = motes;
            _cachedProfile = null;
            _motionBlur = null;
        }
    }
}
