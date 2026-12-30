using UnityEngine;
using Overdrive.Car;
using Overdrive.Input;
using Overdrive.Settings;

namespace Overdrive.Audio
{
    /// <summary>
    /// Dual-voice equal-power crossfading loop player.
    /// Eliminates loop clicks, gaps, and edge fade dips at any dynamic pitch without modifying source WAVs.
    /// </summary>
    internal sealed class CrossfadeLoopPlayer
    {
        private readonly AudioSource _srcA;
        private readonly AudioSource _srcB;
        private readonly AudioClip _clip;
        private readonly float _loopStart;
        private readonly float _loopEnd;
        private readonly float _crossfade;
        private readonly bool _useIntroFromZero;

        private bool _aIsActive = true;
        private bool _crossfading;
        private bool _initialized;

        public float CurrentVolume { get; private set; }
        public float CurrentPitch { get; private set; } = 1f;

        public CrossfadeLoopPlayer(
            Transform parent,
            string name,
            AudioClip clip,
            float loopStartSeconds,
            float loopEndSeconds,
            float crossfadeSeconds,
            bool useIntroFromZero = false)
        {
            _clip = clip;
            _useIntroFromZero = useIntroFromZero;

            if (clip != null)
            {
                float len = clip.length;
                _loopStart = Mathf.Clamp(loopStartSeconds, 0f, Mathf.Max(0f, len - 0.05f));
                _loopEnd = (loopEndSeconds <= 0f || loopEndSeconds > len) ? len : Mathf.Max(_loopStart + 0.05f, loopEndSeconds);
                float loopLen = _loopEnd - _loopStart;
                _crossfade = Mathf.Clamp(crossfadeSeconds, 0.01f, Mathf.Max(0.01f, loopLen * 0.4f));
            }

            _srcA = CreateVoice(parent, name + "_A", clip);
            _srcB = CreateVoice(parent, name + "_B", clip);
        }

        private static AudioSource CreateVoice(Transform parent, string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = false;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        public void ResetToSilent()
        {
            _crossfading = false;
            _aIsActive = true;
            _initialized = false;
            CurrentVolume = 0f;
            if (_srcA != null) { _srcA.Stop(); _srcA.volume = 0f; }
            if (_srcB != null) { _srcB.Stop(); _srcB.volume = 0f; }
        }

        public void Tick(float targetVolume, float targetPitch, float volumeRate, float pitchRate, float dt)
        {
            if (_clip == null || _srcA == null || _srcB == null) return;

            float vk = 1f - Mathf.Exp(-volumeRate * dt);
            float pk = 1f - Mathf.Exp(-pitchRate * dt);
            CurrentVolume = Mathf.Lerp(CurrentVolume, Mathf.Clamp01(targetVolume), vk);
            CurrentPitch = Mathf.Lerp(CurrentPitch, Mathf.Clamp(targetPitch, 0.25f, 3f), pk);

            if (CurrentVolume <= 0.0008f && targetVolume <= 0.0008f)
            {
                if (_srcA.isPlaying || _srcB.isPlaying)
                {
                    _srcA.Stop();
                    _srcB.Stop();
                    _crossfading = false;
                    _initialized = false;
                }
                _srcA.volume = 0f;
                _srcB.volume = 0f;
                CurrentVolume = 0f;
                return;
            }

            AudioSource active = _aIsActive ? _srcA : _srcB;
            AudioSource incoming = _aIsActive ? _srcB : _srcA;

            active.pitch = CurrentPitch;
            incoming.pitch = CurrentPitch;

            if (!_initialized || !active.isPlaying)
            {
                _initialized = true;
                _crossfading = false;
                active.time = _useIntroFromZero ? 0f : _loopStart;
                active.volume = CurrentVolume;
                active.Play();
                incoming.Stop();
                incoming.volume = 0f;
                return;
            }

            float fadeStart = _loopEnd - _crossfade;
            float t = active.time;

            if (!_crossfading && t >= fadeStart)
            {
                _crossfading = true;
                incoming.time = _loopStart;
                incoming.pitch = CurrentPitch;
                incoming.volume = 0f;
                incoming.Play();
            }

            if (_crossfading)
            {
                float u = Mathf.Clamp01((t - fadeStart) / _crossfade);
                float angle = u * (Mathf.PI * 0.5f);
                active.volume = CurrentVolume * Mathf.Cos(angle);
                incoming.volume = CurrentVolume * Mathf.Sin(angle);

                if (u >= 1f || !active.isPlaying)
                {
                    active.Stop();
                    active.volume = 0f;
                    _aIsActive = !_aIsActive;
                    _crossfading = false;
                    incoming.volume = CurrentVolume;
                }
            }
            else
            {
                active.volume = CurrentVolume;
                incoming.volume = 0f;
            }
        }
    }

    /// <summary>
    /// Modular vehicle audio engine wired to AudioConfigSO and the 13 WAV files in Assets/Audio/.
    /// Handles engine start/stop state transitions, RPM crossfading, reverse whine, horn, gear shifts,
    /// suspension bumps, solid crashes, tyre skid, and continuous ambient road/wind noise.
    /// </summary>
    public class CarAudioController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;
        [SerializeField] private CarInputReader inputReader;
        [SerializeField] private SettingsManager settings;
        [SerializeField] private AudioConfigSO config;

        private CrossfadeLoopPlayer _idleLoop;
        private CrossfadeLoopPlayer _lowLoop;
        private CrossfadeLoopPlayer _highLoop;
        private CrossfadeLoopPlayer _reverseLoop;
        private CrossfadeLoopPlayer _hornLoop;
        private CrossfadeLoopPlayer _skidLoop;
        private CrossfadeLoopPlayer _roadWindLoop;

        private AudioSource _engineStateSrc;
        private AudioSource _gearShiftSrc;
        private AudioSource _bumpSrc;
        private AudioSource _crashSrc;

        private AudioClip _boostedRoadWindClip;
        private bool _ownsBoostedClip;

        private float _lastGearShiftTime = -10f;
        private float _lastBumpTime = -10f;
        private float _lastCrashTime = -10f;
        private float _suppressBumpUntilTime;
        private float _suppressGearUntilTime;
        private float _prevVelY;

        private readonly bool[] _prevWheelGrounded = new bool[4];
        private readonly float[] _prevWheelCompression = new float[4];
        private bool _wheelHistoryInitialized;

        private void Awake()
        {
            if (car == null) car = GetComponent<CarController>();
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (inputReader == null && car != null) inputReader = car.GetComponent<CarInputReader>();
            if (settings == null) settings = FindAnyObjectByType<SettingsManager>();

            if (config == null)
            {
                Debug.LogWarning("[Overdrive] CarAudioController is missing its AudioConfigSO reference.");
                return;
            }

            if (car != null)
            {
                float startLen = config.engineStartClip != null ? config.engineStartClip.length : 1.58f;
                float stopLen = config.engineStopClip != null ? config.engineStopClip.length : 1.16f;
                car.ConfigureEngineDurations(startLen, stopLen);
            }

            _idleLoop = new CrossfadeLoopPlayer(transform, "Audio_EngineIdle", config.engineIdleClip, 0f, 0f, config.engineIdleLoopCrossfade);
            _lowLoop = new CrossfadeLoopPlayer(transform, "Audio_EngineLow", config.engineLowRpmClip, 0f, 0f, config.engineLowLoopCrossfade);
            _highLoop = new CrossfadeLoopPlayer(transform, "Audio_EngineHigh", config.engineHighRpmClip, 0f, 0f, config.engineHighLoopCrossfade);
            _reverseLoop = new CrossfadeLoopPlayer(transform, "Audio_ReverseWhine", config.reverseWhineClip, 0f, 0f, config.reverseLoopCrossfade);
            _hornLoop = new CrossfadeLoopPlayer(transform, "Audio_Horn", config.carHornClip, config.hornLoopStartSeconds, config.hornLoopEndSeconds, config.hornLoopCrossfade, useIntroFromZero: true);
            _skidLoop = new CrossfadeLoopPlayer(transform, "Audio_TireSkid", config.tireSkidClip, config.skidLoopStartSeconds, config.skidLoopEndSeconds, config.skidLoopCrossfade);

            _boostedRoadWindClip = CreateGainScaledClip(config.roadWindNoiseClip, config.roadWindMakeupGain, out _ownsBoostedClip);
            _roadWindLoop = new CrossfadeLoopPlayer(transform, "Audio_RoadWind", _boostedRoadWindClip, config.roadWindLoopStartSeconds, config.roadWindLoopEndSeconds, config.roadWindLoopCrossfade);

            _engineStateSrc = CreateOneShotSource("Audio_EngineState");
            _gearShiftSrc = CreateOneShotSource("Audio_GearShift");
            _bumpSrc = CreateOneShotSource("Audio_CarBump");
            _crashSrc = CreateOneShotSource("Audio_CarCrash");

            _suppressBumpUntilTime = Time.time + config.bumpStartSuppressSeconds;
            _suppressGearUntilTime = Time.time + config.gearShiftStartSuppressSeconds;
        }

        private void OnEnable()
        {
            if (car != null)
            {
                car.OnEngineStateChanged += HandleEngineStateChanged;
                car.OnGearChanged += HandleGearChanged;
                car.OnCollisionImpact += HandleCollisionImpact;
                car.OnCarReset += HandleCarReset;
            }
        }

        private void OnDisable()
        {
            if (car != null)
            {
                car.OnEngineStateChanged -= HandleEngineStateChanged;
                car.OnGearChanged -= HandleGearChanged;
                car.OnCollisionImpact -= HandleCollisionImpact;
                car.OnCarReset -= HandleCarReset;
            }
        }

        private void Start()
        {
            // Fallback in case CarController.Start() executed before OnEnable().
            if (car != null && config != null && car.EngineState == EngineState.Starting &&
                _engineStateSrc != null && !_engineStateSrc.isPlaying && config.engineStartClip != null)
            {
                PlayEngineStateClip(config.engineStartClip, config.engineStartVolume);
            }
        }

        private void OnDestroy()
        {
            if (_ownsBoostedClip && _boostedRoadWindClip != null)
            {
                Destroy(_boostedRoadWindClip);
            }
        }

        private void FixedUpdate()
        {
            if (Time.timeScale <= 0f || car == null || config == null) return;
            SampleSuspensionForBumps(Time.fixedDeltaTime);
        }

        private void Update()
        {
            bool paused = Time.timeScale <= 0f;
            AudioListener.pause = paused;
            if (paused || car == null || config == null) return;

            float dt = Time.deltaTime;
            var st = car.State;
            float eSlider = settings != null ? settings.EngineVolume : 0.85f;
            float fxSlider = settings != null ? settings.EffectsVolume : 0.80f;
            float ambSlider = settings != null ? settings.AmbientVolume : 0.65f;

            // Keep active engine_start / engine_stop one-shot volume responsive to Engine slider changes.
            if (_engineStateSrc != null && _engineStateSrc.isPlaying)
            {
                float clipBase = car.EngineState == EngineState.Stopping ? config.engineStopVolume : config.engineStartVolume;
                _engineStateSrc.volume = clipBase * eSlider;
            }

            // 1. Engine RPM layers (idle -> low -> high)
            float tIdle = 0f, tLow = 0f, tHigh = 0f;
            float pIdle = config.idlePitchRange.x;
            float pLow = config.lowPitchRange.x;
            float pHigh = config.highPitchRange.x;
            float engineVolRate = config.engineSmoothRate;

            if (car.EngineState == EngineState.Starting)
            {
                // Crossfade smoothly into engine_idle near the tail of engine_start.wav.
                float lead = Mathf.Min(config.startToIdleBlendLead, car.EngineStartDuration * 0.6f);
                float blendStart = Mathf.Max(0f, car.EngineStartDuration - lead);
                if (car.EngineStateElapsed >= blendStart)
                {
                    float u = Mathf.Clamp01((car.EngineStateElapsed - blendStart) / Mathf.Max(0.05f, lead));
                    tIdle = Mathf.Sin(u * Mathf.PI * 0.5f) * config.engineIdleVolume * eSlider;
                }
            }
            else if (car.EngineState == EngineState.Running)
            {
                float rpmNorm = Mathf.Clamp01(st.NormalizedRpm);
                float speedNorm = Mathf.Clamp01(Mathf.Abs(st.SpeedKmh) / Mathf.Max(1f, config.engineBlendSpeedRefKmh));
                float blend = Mathf.Clamp01(rpmNorm * (1f - config.engineSpeedBlendInfluence) + speedNorm * config.engineSpeedBlendInfluence);

                float wIdle = 1f - Mathf.SmoothStep(0f, config.idleFadeOutEnd, blend);
                float wLowIn = Mathf.SmoothStep(config.lowFadeInStart, config.lowPeakBlend, blend);
                float wLowOut = 1f - Mathf.SmoothStep(config.lowPeakBlend, config.lowFadeOutEnd, blend);
                float wLow = blend <= config.lowPeakBlend ? wLowIn : wLowOut;
                float wHigh = Mathf.SmoothStep(config.highFadeInStart, config.highFullBlend, blend);

                // Equal-power normalization ensures zero perceived volume dips or spikes during transitions.
                float energy = Mathf.Sqrt(wIdle * wIdle + wLow * wLow + wHigh * wHigh);
                if (energy > 0.001f)
                {
                    wIdle /= energy;
                    wLow /= energy;
                    wHigh /= energy;
                }

                float throttleScale = Mathf.Lerp(config.throttleOffVolumeScale, 1f, Mathf.Clamp01(st.ThrottleInput));

                tIdle = wIdle * config.engineIdleVolume * eSlider;
                tLow = wLow * throttleScale * config.engineLowVolume * eSlider;
                tHigh = wHigh * throttleScale * config.engineHighVolume * eSlider;

                pIdle = Mathf.Lerp(config.idlePitchRange.x, config.idlePitchRange.y, rpmNorm);
                pLow = Mathf.Lerp(config.lowPitchRange.x, config.lowPitchRange.y, rpmNorm);
                pHigh = Mathf.Lerp(config.highPitchRange.x, config.highPitchRange.y, rpmNorm);
            }
            else
            {
                engineVolRate = config.engineStopFadeOutRate;
            }

            _idleLoop.Tick(tIdle, pIdle, engineVolRate, config.engineSmoothRate, dt);
            _lowLoop.Tick(tLow, pLow, engineVolRate, config.engineSmoothRate, dt);
            _highLoop.Tick(tHigh, pHigh, engineVolRate, config.engineSmoothRate, dt);

            // 2. Reverse whine (only when Running, in Reverse, and moving backward past threshold)
            bool reverseActive = car.EngineState == EngineState.Running
                && st.Mode == DriveMode.Reverse
                && st.ForwardSpeedKmh < -config.reverseMinSpeedKmh;
            float revNorm = reverseActive
                ? Mathf.Clamp01((Mathf.Abs(st.ForwardSpeedKmh) - config.reverseMinSpeedKmh) / Mathf.Max(1f, config.reverseFullSpeedKmh - config.reverseMinSpeedKmh))
                : 0f;
            float revRate = (car.EngineState == EngineState.Running) ? config.reverseFadeRate : config.engineStopFadeOutRate;
            _reverseLoop.Tick(
                revNorm * config.reverseWhineVolume * eSlider,
                Mathf.Lerp(config.reversePitchRange.x, config.reversePitchRange.y, revNorm),
                revRate,
                config.reverseFadeRate,
                dt);

            // 3. Horn (H hold — works even when engine is off)
            bool hornHeld = inputReader != null && inputReader.HornHeld;
            float hornTarget = hornHeld ? config.hornVolume * fxSlider : 0f;
            float hornRate = hornHeld ? config.hornFadeInRate : config.hornFadeOutRate;
            _hornLoop.Tick(hornTarget, 1f, hornRate, 20f, dt);

            // 4. Tyre skid (slip or handbrake while grounded at speed)
            bool grounded = st.GroundedWheels > 0;
            float slip = Mathf.Max(st.MaxForwardSlip, st.MaxSidewaysSlip);
            float skidIntensity = 0f;
            if (grounded && st.SpeedKmh > config.skidMinSpeedKmh && slip > config.skidSlipThreshold)
            {
                skidIntensity = Mathf.Clamp01((slip - config.skidSlipThreshold) / Mathf.Max(0.05f, config.skidFullSlip - config.skidSlipThreshold));
            }
            if (grounded && st.HandbrakeActive && st.SpeedKmh > config.skidHandbrakeMinSpeedKmh)
            {
                skidIntensity = Mathf.Max(skidIntensity, config.skidHandbrakeIntensity);
            }
            float skidRate = skidIntensity > 0.001f ? config.skidFadeInRate : config.skidFadeOutRate;
            _skidLoop.Tick(
                skidIntensity * config.tireSkidVolume * fxSlider,
                Mathf.Lerp(config.skidPitchRange.x, config.skidPitchRange.y, skidIntensity),
                skidRate,
                config.skidFadeInRate,
                dt);

            // 5. Road & wind ambient noise (always plays when unpaused, forward or reverse)
            float speedNormWind = Mathf.Clamp01(Mathf.Abs(st.SpeedKmh) / Mathf.Max(1f, config.roadWindFullSpeedKmh));
            float windVol = Mathf.Lerp(config.roadWindParkedVolume, config.roadWindMaxVolume, speedNormWind) * ambSlider;
            float windPitch = Mathf.Lerp(config.roadWindPitchRange.x, config.roadWindPitchRange.y, speedNormWind);
            _roadWindLoop.Tick(windVol, windPitch, config.roadWindSmoothRate, config.roadWindSmoothRate, dt);
        }

        private void SampleSuspensionForBumps(float dt)
        {
            var wheels = car.Wheels;
            if (wheels == null || wheels.Length < 4 || car.Rb == null) return;

            float speedKmh = car.State.SpeedKmh;
            float velY = car.Rb.linearVelocity.y;
            float maxBumpStrength = 0f;

            for (int i = 0; i < 4; i++)
            {
                var wc = wheels[i];
                if (wc == null) continue;

                bool grounded = wc.GetGroundHit(out WheelHit hit);
                float compression = 0f;
                if (grounded && wc.suspensionDistance > 0.01f)
                {
                    float localHitY = wc.transform.InverseTransformPoint(hit.point).y;
                    float travel = Mathf.Clamp01((-localHitY - wc.radius) / wc.suspensionDistance);
                    compression = 1f - travel;
                }

                if (_wheelHistoryInitialized)
                {
                    if (!_prevWheelGrounded[i] && grounded)
                    {
                        // Wheel just landed from a small jump or drop-off.
                        float downwardSpeed = Mathf.Max(0f, -_prevVelY);
                        if (downwardSpeed >= config.bumpLandingSpeedThreshold)
                        {
                            float s = Mathf.Clamp01((downwardSpeed - config.bumpLandingSpeedThreshold) / 5.0f);
                            maxBumpStrength = Mathf.Max(maxBumpStrength, Mathf.Lerp(0.45f, 1.0f, s));
                        }
                    }
                    else if (_prevWheelGrounded[i] && grounded && speedKmh >= config.bumpMinSpeedKmh)
                    {
                        // Sudden upward suspension compression on a kerb, walkway, or road bump.
                        float delta = compression - _prevWheelCompression[i];
                        float rate = delta / Mathf.Max(0.001f, dt);
                        if (delta >= config.bumpCompressionDeltaThreshold && rate >= config.bumpCompressionRateThreshold)
                        {
                            float s = Mathf.Clamp01((delta - config.bumpCompressionDeltaThreshold) / 0.25f);
                            maxBumpStrength = Mathf.Max(maxBumpStrength, Mathf.Lerp(0.45f, 1.0f, s));
                        }
                    }
                }

                _prevWheelGrounded[i] = grounded;
                _prevWheelCompression[i] = compression;
            }

            _prevVelY = velY;
            _wheelHistoryInitialized = true;

            if (maxBumpStrength <= 0f || config.carBumpClip == null || _bumpSrc == null) return;
            if (Time.time < _suppressBumpUntilTime) return;
            if (Time.time - _lastBumpTime < config.bumpCooldown) return;
            if (Time.time - _lastCrashTime < config.bumpSuppressAfterCrashSeconds) return;

            _lastBumpTime = Time.time;
            float fxSlider = settings != null ? settings.EffectsVolume : 0.80f;
            _bumpSrc.pitch = 1f + Random.Range(-config.bumpPitchVariation, config.bumpPitchVariation);
            _bumpSrc.PlayOneShot(config.carBumpClip, maxBumpStrength * config.bumpVolume * fxSlider);
        }

        private void HandleEngineStateChanged(EngineState prev, EngineState next)
        {
            if (config == null || _engineStateSrc == null) return;

            if (next == EngineState.Starting)
            {
                _engineStateSrc.Stop();
                if (config.engineStartClip != null)
                {
                    PlayEngineStateClip(config.engineStartClip, config.engineStartVolume);
                }
            }
            else if (next == EngineState.Stopping)
            {
                _engineStateSrc.Stop();
                if (config.engineStopClip != null)
                {
                    PlayEngineStateClip(config.engineStopClip, config.engineStopVolume);
                }
            }
            else if (next == EngineState.Off)
            {
                _idleLoop?.ResetToSilent();
                _lowLoop?.ResetToSilent();
                _highLoop?.ResetToSilent();
                _reverseLoop?.ResetToSilent();
            }
        }

        private void PlayEngineStateClip(AudioClip clip, float baseVolume)
        {
            if (_engineStateSrc == null || clip == null) return;
            float eSlider = settings != null ? settings.EngineVolume : 0.85f;
            _engineStateSrc.clip = clip;
            _engineStateSrc.pitch = 1f;
            _engineStateSrc.volume = baseVolume * eSlider;
            _engineStateSrc.Play();
        }

        private void HandleGearChanged(int fromGear, int toGear)
        {
            if (config == null || config.gearShiftClip == null || _gearShiftSrc == null) return;
            if (car == null || car.EngineState != EngineState.Running) return;
            if (fromGear == toGear) return;

            bool bothForward = fromGear >= 1 && toGear >= 1;
            if (!bothForward && !config.playShiftOnReverseEngage) return;

            if (Time.time < _suppressGearUntilTime) return;
            if (Time.time - _lastGearShiftTime < config.gearShiftCooldown) return;

            _lastGearShiftTime = Time.time;
            float eSlider = settings != null ? settings.EngineVolume : 0.85f;
            _gearShiftSrc.pitch = 1f + Random.Range(-0.04f, 0.04f);
            _gearShiftSrc.PlayOneShot(config.gearShiftClip, config.gearShiftVolume * eSlider);
        }

        private void HandleCollisionImpact(float impactSpeedMs, Vector3 worldPos, Vector3 hitNormal)
        {
            if (config == null || config.carCrashClip == null || _crashSrc == null) return;

            // Purely vertical ground landings are handled by car_bump.wav, not car_crash.wav.
            if (Vector3.Dot(hitNormal, Vector3.up) > config.crashMaxUpNormalDot) return;
            if (impactSpeedMs < config.crashMinSpeedMs) return;
            if (Time.time - _lastCrashTime < config.crashCooldown) return;

            _lastCrashTime = Time.time;
            float strength = Mathf.InverseLerp(config.crashMinSpeedMs, config.crashFullSpeedMs, impactSpeedMs);
            strength = Mathf.Lerp(0.45f, 1.0f, strength);
            float fxSlider = settings != null ? settings.EffectsVolume : 0.80f;
            _crashSrc.pitch = 1f + Random.Range(-config.crashPitchVariation, config.crashPitchVariation);
            _crashSrc.PlayOneShot(config.carCrashClip, strength * config.crashVolume * fxSlider);
        }

        private void HandleCarReset()
        {
            // Stop any pending start/stop clip and leave the car cleanly running at idle.
            if (_engineStateSrc != null) _engineStateSrc.Stop();
            _lowLoop?.ResetToSilent();
            _highLoop?.ResetToSilent();
            _reverseLoop?.ResetToSilent();
            _skidLoop?.ResetToSilent();
            _hornLoop?.ResetToSilent();

            _suppressGearUntilTime = Time.time + (config != null ? config.gearShiftResetSuppressSeconds : 0.5f);
            _suppressBumpUntilTime = Time.time + (config != null ? config.bumpStartSuppressSeconds : 0.6f);
            _lastGearShiftTime = -10f;
            _lastBumpTime = -10f;
            _lastCrashTime = -10f;
            _wheelHistoryInitialized = false;
            _prevVelY = 0f;
        }

        private AudioSource CreateOneShotSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            return src;
        }

        private static AudioClip CreateGainScaledClip(AudioClip source, float gain, out bool createdCopy)
        {
            createdCopy = false;
            if (source == null || Mathf.Approximately(gain, 1f)) return source;

            int totalSamples = source.samples * source.channels;
            if (totalSamples <= 0) return source;

            try
            {
                var data = new float[totalSamples];
                if (!source.GetData(data, 0)) return source;

                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = Mathf.Clamp(data[i] * gain, -0.98f, 0.98f);
                }

                var copy = AudioClip.Create(source.name + "_Scaled", source.samples, source.channels, source.frequency, false);
                copy.SetData(data, 0);
                createdCopy = true;
                return copy;
            }
            catch
            {
                return source;
            }
        }
    }
}
