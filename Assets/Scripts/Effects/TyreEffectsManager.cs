using UnityEngine;
using UnityEngine.Rendering;
using Overdrive.Car;

namespace Overdrive.Effects
{
    /// <summary>
    /// Pooled skid marks (ring-buffered quad mesh) and surface-aware tyre particles
    /// (smoke, brown dust, small stones/grit, soil clumps, grass pieces, and wet road spray).
    /// Uses URP Particles/Unlit with soft transparent alpha blending and soft particles disabled
    /// so visuals match cleanly on Low, Medium, and High presets without requiring the depth texture.
    /// Zero allocations during gameplay.
    /// </summary>
    public class TyreEffectsManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CarController car;

        [Header("Skid Mark Pool")]
        [SerializeField] private int maxSkidQuads = 360;
        [SerializeField] private float skidWidth = 0.27f;
        [SerializeField] private float skidGroundOffset = 0.025f;
        [SerializeField] private float minSegmentDist = 0.35f;
        [SerializeField] private float skidSlipThreshold = 0.28f;
        [SerializeField] private Material skidMaterial;

        [Header("Particle Pool Caps (scaled by Graphics Preset)")]
        [SerializeField] private int maxSmokeParticles = 90;
        [SerializeField] private int maxDustParticles = 75;
        [SerializeField] private int maxDebrisParticles = 85;
        [SerializeField] private int maxGrassParticles = 70;
        [SerializeField] private int maxSprayParticles = 60;

        [Header("Particle Materials (URP Particles/Unlit)")]
        [SerializeField] private Material smokeMaterial;
        [SerializeField] private Material dustMaterial;
        [SerializeField] private Material debrisMaterial;
        [SerializeField] private Material grassMaterial;
        [SerializeField] private Material sprayMaterial;

        [Header("Particle Textures (auto-bound by builder; procedural fallback if empty)")]
        [SerializeField] private Texture2D softDustTexture;
        [SerializeField] private Texture2D debrisAtlasTexture;
        [SerializeField] private Texture2D grassAtlasTexture;
        [SerializeField] private Texture2D sprayDropTexture;

        [Header("Emission Tuning")]
        [SerializeField] private float smokeSlipThreshold = 0.34f;
        [SerializeField] private float smokeRatePerWheel = 22f;

        private Mesh _skidMesh;
        private Vector3[] _vertices;
        private Color[] _colors;
        private Vector2[] _uvs;
        private int[] _triangles;
        private int _nextQuad;
        private bool _meshDirty;

        private readonly bool[] _hadPrev = new bool[4];
        private readonly Vector3[] _prevLeft = new Vector3[4];
        private readonly Vector3[] _prevRight = new Vector3[4];

        // Per-wheel emission accumulators per pool
        private readonly float[] _smokeAccum = new float[4];
        private readonly float[] _dustAccum = new float[4];
        private readonly float[] _debrisAccum = new float[4];
        private readonly float[] _grassAccum = new float[4];
        private readonly float[] _sprayAccum = new float[4];

        private ParticleSystem _smokePs;
        private ParticleSystem _dustPs;
        private ParticleSystem _debrisPs;
        private ParticleSystem _grassPs;
        private ParticleSystem _sprayPs;

        private ParticleSystem.EmitParams _emitParams;
        private float _qualityScale = 1f;

        private void Awake()
        {
            if (car == null) car = FindAnyObjectByType<CarController>();
            InitSkidPool();
            InitParticlePools();
        }

        public void SetQualityScale(float scale)
        {
            _qualityScale = Mathf.Clamp(scale, 0.25f, 1.5f);
            ApplyMaxParticles(_smokePs, maxSmokeParticles, 24);
            ApplyMaxParticles(_dustPs, maxDustParticles, 20);
            ApplyMaxParticles(_debrisPs, maxDebrisParticles, 24);
            ApplyMaxParticles(_grassPs, maxGrassParticles, 20);
            ApplyMaxParticles(_sprayPs, maxSprayParticles, 16);
        }

        private void ApplyMaxParticles(ParticleSystem ps, int baseMax, int floor)
        {
            if (ps == null) return;
            var main = ps.main;
            main.maxParticles = Mathf.Max(floor, Mathf.RoundToInt(baseMax * _qualityScale));
        }

        public void ClearMarks()
        {
            for (int i = 0; i < 4; i++)
            {
                _hadPrev[i] = false;
                _smokeAccum[i] = 0f;
                _dustAccum[i] = 0f;
                _debrisAccum[i] = 0f;
                _grassAccum[i] = 0f;
                _sprayAccum[i] = 0f;
            }
            if (_vertices != null)
            {
                System.Array.Clear(_vertices, 0, _vertices.Length);
                System.Array.Clear(_colors, 0, _colors.Length);
                _nextQuad = 0;
                _meshDirty = true;
            }
            if (_smokePs != null) _smokePs.Clear();
            if (_dustPs != null) _dustPs.Clear();
            if (_debrisPs != null) _debrisPs.Clear();
            if (_grassPs != null) _grassPs.Clear();
            if (_sprayPs != null) _sprayPs.Clear();
        }

        private void InitSkidPool()
        {
            var go = new GameObject("SkidMarksPool");
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();

            if (skidMaterial == null)
            {
                var sh = Shader.Find("Sprites/Default");
                skidMaterial = new Material(sh) { color = Color.white };
            }
            mr.sharedMaterial = skidMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _vertices = new Vector3[maxSkidQuads * 4];
            _colors = new Color[maxSkidQuads * 4];
            _uvs = new Vector2[maxSkidQuads * 4];
            _triangles = new int[maxSkidQuads * 6];

            for (int i = 0; i < maxSkidQuads; i++)
            {
                int vi = i * 4;
                int ti = i * 6;
                _uvs[vi + 0] = new Vector2(0f, 0f);
                _uvs[vi + 1] = new Vector2(1f, 0f);
                _uvs[vi + 2] = new Vector2(0f, 1f);
                _uvs[vi + 3] = new Vector2(1f, 1f);

                _triangles[ti + 0] = vi + 0;
                _triangles[ti + 1] = vi + 2;
                _triangles[ti + 2] = vi + 1;
                _triangles[ti + 3] = vi + 2;
                _triangles[ti + 4] = vi + 3;
                _triangles[ti + 5] = vi + 1;
            }

            _skidMesh = new Mesh
            {
                name = "PooledSkidMarks"
            };
            _skidMesh.MarkDynamic();
            _skidMesh.vertices = _vertices;
            _skidMesh.colors = _colors;
            _skidMesh.uv = _uvs;
            _skidMesh.triangles = _triangles;
            _skidMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20000f);
            mf.sharedMesh = _skidMesh;
        }

        private void InitParticlePools()
        {
            if (softDustTexture == null) softDustTexture = CreateSoftCircleTexture(64);
            if (debrisAtlasTexture == null) debrisAtlasTexture = softDustTexture;
            if (grassAtlasTexture == null) grassAtlasTexture = softDustTexture;
            if (sprayDropTexture == null) sprayDropTexture = softDustTexture;

            // Ensure every material is a properly configured URP transparent particle material
            // (never Built-in Particles/Standard Unlit, never opaque, soft particles OFF for Low/Medium).
            smokeMaterial = EnsureUrpParticleMaterial(smokeMaterial, softDustTexture, "TyreSmokeRuntimeMat");
            dustMaterial = EnsureUrpParticleMaterial(dustMaterial, softDustTexture, "TyreDustRuntimeMat");
            debrisMaterial = EnsureUrpParticleMaterial(debrisMaterial, debrisAtlasTexture, "TyreDebrisRuntimeMat");
            grassMaterial = EnsureUrpParticleMaterial(grassMaterial, grassAtlasTexture, "TyreGrassRuntimeMat");
            sprayMaterial = EnsureUrpParticleMaterial(sprayMaterial, sprayDropTexture, "TyreSprayRuntimeMat");

            // 1. Soft grey smoke (road skid / wheelspin / handbrake) & faint wet mist
            _smokePs = CreatePool(
                "TyreSmokePool",
                smokeMaterial,
                maxSmokeParticles,
                gravity: -0.04f,
                lifeMin: 0.55f,
                lifeMax: 1.05f,
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.55f),
                    new Keyframe(0.45f, 1.15f),
                    new Keyframe(1f, 1.65f)
                ),
                alphaKeys: new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.14f),
                    new GradientAlphaKey(0.60f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                },
                useSheet2x2: false,
                stretched: false,
                lengthScale: 1f,
                velocityScale: 0f,
                drag: 0.18f
            );

            // 2. Soft brown dust (dirt / sand, faint puff on grass slip)
            _dustPs = CreatePool(
                "TyreDustPool",
                dustMaterial,
                maxDustParticles,
                gravity: 0.22f,
                lifeMin: 0.50f,
                lifeMax: 0.95f,
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.50f),
                    new Keyframe(0.42f, 1.18f),
                    new Keyframe(1f, 1.72f)
                ),
                alphaKeys: new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.55f, 0.52f),
                    new GradientAlphaKey(0f, 1f)
                },
                useSheet2x2: false,
                stretched: false,
                lengthScale: 1f,
                velocityScale: 0f,
                drag: 0.22f
            );

            // 3. Small stones, grit & soil clumps (2x2 varied shapes, falls with gravity, shrinks smoothly)
            _debrisPs = CreatePool(
                "TyreDebrisPool",
                debrisMaterial,
                maxDebrisParticles,
                gravity: 1.75f,
                lifeMin: 0.28f,
                lifeMax: 0.62f,
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.95f),
                    new Keyframe(0.55f, 0.85f),
                    new Keyframe(1f, 0.0f)
                ),
                alphaKeys: new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.92f, 0.60f),
                    new GradientAlphaKey(0f, 1f)
                },
                useSheet2x2: debrisAtlasTexture != softDustTexture,
                stretched: false,
                lengthScale: 1f,
                velocityScale: 0f,
                drag: 0.02f
            );

            // 4. Grass pieces (2x2 varied blades, slight Stretched Billboard for fast-moving cuttings)
            _grassPs = CreatePool(
                "TyreGrassPool",
                grassMaterial,
                maxGrassParticles,
                gravity: 1.55f,
                lifeMin: 0.30f,
                lifeMax: 0.68f,
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 1.0f),
                    new Keyframe(0.60f, 0.82f),
                    new Keyframe(1f, 0.0f)
                ),
                alphaKeys: new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.90f, 0.58f),
                    new GradientAlphaKey(0f, 1f)
                },
                useSheet2x2: grassAtlasTexture != softDustTexture,
                stretched: true,
                lengthScale: 1.35f,
                velocityScale: 0.045f,
                drag: 0.06f
            );

            // 5. Fast tiny grit streaks & faint wet road spray droplets (slight Stretched Billboard)
            _sprayPs = CreatePool(
                "TyreSprayPool",
                sprayMaterial,
                maxSprayParticles,
                gravity: 1.30f,
                lifeMin: 0.22f,
                lifeMax: 0.48f,
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.90f),
                    new Keyframe(0.45f, 1.05f),
                    new Keyframe(1f, 0.0f)
                ),
                alphaKeys: new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.65f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                },
                useSheet2x2: false,
                stretched: true,
                lengthScale: 1.45f,
                velocityScale: 0.055f,
                drag: 0.05f
            );

            SetQualityScale(_qualityScale);
        }

        private ParticleSystem CreatePool(
            string name,
            Material mat,
            int maxParticles,
            float gravity,
            float lifeMin,
            float lifeMax,
            AnimationCurve sizeCurve,
            GradientAlphaKey[] alphaKeys,
            bool useSheet2x2,
            bool stretched,
            float lengthScale,
            float velocityScale,
            float drag)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            main.startSpeed = 0f;
            main.gravityModifier = gravity;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var emission = ps.emission;
            emission.enabled = false;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys
            );
            colorOverLifetime.color = grad;

            if (drag > 0.001f)
            {
                var limit = ps.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = drag;
                limit.multiplyDragByParticleSize = false;
                limit.multiplyDragByParticleVelocity = true;
            }

            if (useSheet2x2)
            {
                var tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.numTilesX = 2;
                tsa.numTilesY = 2;
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.99f);
                tsa.cycleCount = 1;
            }

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (stretched)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.cameraVelocityScale = 0f;
                psr.velocityScale = velocityScale;
                psr.lengthScale = lengthScale;
            }
            else
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
            }

            ps.Play();
            return ps;
        }

        private void LateUpdate()
        {
            if (car == null || Time.timeScale <= 0f) return;

            var state = car.State;
            var wheels = car.Wheels;
            if (wheels == null || wheels.Length < 4) return;

            float dt = Time.deltaTime;
            float speedKmh = state.SpeedKmh;
            float speedMs = speedKmh / 3.6f;
            float speedNorm = Mathf.Clamp01(speedKmh / 110f);
            bool movingForSkid = speedKmh > 6f;

            Vector3 carFwd = car.transform.forward;
            Vector3 carRight = car.transform.right;
            float moveSign = state.ForwardSpeedMs >= -0.3f ? 1f : -1f;
            Vector3 throwBackDir = -carFwd * moveSign;

            for (int i = 0; i < 4; i++)
            {
                var wt = car.GetWheelTelemetry(i);
                var wc = wheels[i];

                // Never emit when stopped or in the air
                float absWheelRpm = Mathf.Abs(wt.WheelRpm);
                bool spinning = absWheelRpm > 35f;
                bool activeWheel = wt.Grounded && wc != null && (speedKmh > 2.5f || spinning);

                if (!wt.Grounded || wc == null)
                {
                    _hadPrev[i] = false;
                    ResetWheelAccumulators(i);
                    continue;
                }

                float slip = Mathf.Max(Mathf.Abs(wt.ForwardSlip), Mathf.Abs(wt.SidewaysSlip));
                float slipNorm = Mathf.Clamp01(slip / 1.1f);
                bool isWet = wt.Surface == SurfaceType.WetRoad;
                bool isGrass = wt.Surface == SurfaceType.Grass;
                bool isDirt = wt.Surface == SurfaceType.Dirt;
                bool isRoad = wt.Surface == SurfaceType.Road;

                // ---- Existing Skid Marks Pool (preserved) ----
                bool leaveSkid = movingForSkid && (slip >= skidSlipThreshold || (state.HandbrakeActive && i >= 2 && speedKmh > 12f));
                if (leaveSkid && !isWet)
                {
                    Vector3 right = Vector3.Cross(wt.HitNormal, carFwd).normalized;
                    if (right.sqrMagnitude < 0.01f) right = carRight;

                    Vector3 center = wt.HitPoint + wt.HitNormal * skidGroundOffset;
                    Vector3 curL = center - right * (skidWidth * 0.5f);
                    Vector3 curR = center + right * (skidWidth * 0.5f);

                    float alpha = Mathf.Clamp01((slip - skidSlipThreshold * 0.7f) / 0.6f);
                    if (state.HandbrakeActive && i >= 2) alpha = Mathf.Max(alpha, 0.75f);
                    Color col = (isDirt || isGrass)
                        ? new Color(0.24f, 0.18f, 0.11f, alpha * 0.55f)
                        : new Color(0.05f, 0.05f, 0.06f, alpha * 0.72f);

                    if (_hadPrev[i])
                    {
                        float dist = Vector3.Distance(_prevLeft[i], curL);
                        if (dist >= minSegmentDist && dist < 8f)
                        {
                            WriteSkidQuad(_prevLeft[i], _prevRight[i], curL, curR, col);
                            _prevLeft[i] = curL;
                            _prevRight[i] = curR;
                        }
                        else if (dist >= 8f)
                        {
                            _prevLeft[i] = curL;
                            _prevRight[i] = curR;
                        }
                    }
                    else
                    {
                        _prevLeft[i] = curL;
                        _prevRight[i] = curR;
                        _hadPrev[i] = true;
                    }
                }
                else
                {
                    _hadPrev[i] = false;
                }

                // ---- Surface-aware Tyre Particles ----
                if (!activeWheel)
                {
                    ResetWheelAccumulators(i);
                    continue;
                }

                Vector3 nrm = wt.HitNormal.sqrMagnitude > 0.01f ? wt.HitNormal : Vector3.up;
                Vector3 wheelRight = Vector3.Cross(nrm, carFwd).normalized;
                if (wheelRight.sqrMagnitude < 0.01f) wheelRight = carRight;

                Vector3 contactBase = wt.HitPoint + nrm * 0.032f;
                float kickBase = Mathf.Clamp(1.1f + speedMs * 0.24f + slipNorm * 2.8f, 1.0f, 8.5f);
                bool skidding = slip >= smokeSlipThreshold || (state.HandbrakeActive && i >= 2 && speedKmh > 10f);
                bool wheelspin = spinning && slip >= 0.45f;

                if (isRoad)
                {
                    // Normal driving: almost nothing — occasional tiny 1-3 cm grit pieces
                    float gritRate = (0.35f + speedNorm * 2.2f + (skidding ? 6.0f : 0f)) * _qualityScale;
                    EmitDebris(i, ref _debrisAccum[i], gritRate, dt, 2, contactBase, wheelRight, nrm, throwBackDir,
                        kickBase * 0.9f, 0.010f, 0.030f, 0.25f, 0.50f,
                        new Color(0.28f, 0.27f, 0.26f, 0.78f), new Color(0.42f, 0.40f, 0.38f, 0.68f));

                    // Soft grey smoke ONLY during skid, handbrake or wheelspin
                    if (skidding || wheelspin)
                    {
                        float smokeIntensity = Mathf.Max(Mathf.Clamp01((slip - smokeSlipThreshold * 0.7f) / 0.65f), state.HandbrakeActive && i >= 2 ? 0.85f : 0f);
                        float sRate = smokeRatePerWheel * _qualityScale * Mathf.Lerp(0.45f, 1.0f, smokeIntensity);
                        EmitCloud(_smokePs, ref _smokeAccum[i], sRate, dt, 2, contactBase + nrm * 0.08f, wheelRight, nrm, throwBackDir,
                            Mathf.Clamp(0.8f + speedMs * 0.08f, 0.7f, 2.8f), 0.22f, 0.44f, 0.55f, 1.05f,
                            new Color(0.82f, 0.83f, 0.85f, Mathf.Lerp(0.18f, 0.34f, smokeIntensity)),
                            new Color(0.90f, 0.90f, 0.92f, Mathf.Lerp(0.14f, 0.28f, smokeIntensity)));
                    }
                    else
                    {
                        _smokeAccum[i] = 0f;
                    }

                    _dustAccum[i] = 0f;
                    _grassAccum[i] = 0f;
                    _sprayAccum[i] = 0f;
                }
                else if (isGrass)
                {
                    float activity = Mathf.Clamp01(speedNorm * 0.85f + slipNorm * 0.75f);

                    // More particles than road: small grass pieces (3-8 cm)
                    float grassRate = (3.5f + activity * 15.0f) * _qualityScale;
                    EmitGrass(i, ref _grassAccum[i], grassRate, dt, 3, contactBase, wheelRight, nrm, throwBackDir,
                        kickBase * 1.0f, 0.032f, 0.080f, 0.30f, 0.65f);

                    // Small soil clumps (3-7 cm)
                    float soilRate = (2.2f + activity * 10.5f) * _qualityScale;
                    EmitDebris(i, ref _debrisAccum[i], soilRate, dt, 2, contactBase, wheelRight, nrm, throwBackDir,
                        kickBase * 0.92f, 0.030f, 0.070f, 0.28f, 0.58f,
                        new Color(0.28f, 0.20f, 0.12f, 0.90f), new Color(0.39f, 0.28f, 0.16f, 0.85f));

                    // Faint earthy puff only at higher speed or slip
                    if (speedKmh > 18f || slipNorm > 0.22f)
                    {
                        float dRate = (1.5f + activity * 8.0f) * _qualityScale;
                        EmitCloud(_dustPs, ref _dustAccum[i], dRate, dt, 2, contactBase + nrm * 0.05f, wheelRight, nrm, throwBackDir,
                            Mathf.Clamp(0.9f + speedMs * 0.10f, 0.8f, 3.0f), 0.16f, 0.34f, 0.45f, 0.85f,
                            new Color(0.42f, 0.36f, 0.24f, Mathf.Lerp(0.10f, 0.22f, activity)),
                            new Color(0.38f, 0.40f, 0.24f, Mathf.Lerp(0.08f, 0.18f, activity)));
                    }
                    else
                    {
                        _dustAccum[i] = 0f;
                    }

                    _smokeAccum[i] = 0f;
                    _sprayAccum[i] = 0f;
                }
                else if (isDirt)
                {
                    float activity = Mathf.Clamp01(speedNorm * 0.85f + slipNorm * 0.80f);

                    // Small stones / pebbles (2-5 cm)
                    float stoneRate = (2.8f + activity * 13.0f) * _qualityScale;
                    EmitDebris(i, ref _debrisAccum[i], stoneRate, dt, 3, contactBase, wheelRight, nrm, throwBackDir,
                        kickBase * 1.05f, 0.020f, 0.050f, 0.28f, 0.62f,
                        new Color(0.52f, 0.42f, 0.30f, 0.92f), new Color(0.68f, 0.56f, 0.40f, 0.88f));

                    // Soft brown dust
                    float dustRate = (3.5f + activity * 16.0f) * _qualityScale;
                    EmitCloud(_dustPs, ref _dustAccum[i], dustRate, dt, 2, contactBase + nrm * 0.06f, wheelRight, nrm, throwBackDir,
                        Mathf.Clamp(1.0f + speedMs * 0.12f, 0.9f, 3.4f), 0.20f, 0.46f, 0.52f, 0.98f,
                        new Color(0.64f, 0.53f, 0.38f, Mathf.Lerp(0.14f, 0.30f, activity)),
                        new Color(0.54f, 0.44f, 0.31f, Mathf.Lerp(0.12f, 0.26f, activity)));

                    _smokeAccum[i] = 0f;
                    _grassAccum[i] = 0f;
                    _sprayAccum[i] = 0f;
                }
                else if (isWet)
                {
                    if (speedKmh > 12f || skidding || wheelspin)
                    {
                        float wetActivity = Mathf.Clamp01(Mathf.InverseLerp(12f, 120f, speedKmh) * 0.9f + slipNorm * 0.5f);

                        // Fine, faint misty water spray
                        float mistRate = (2.5f + wetActivity * 11.0f) * _qualityScale;
                        EmitCloud(_smokePs, ref _smokeAccum[i], mistRate, dt, 2, contactBase + nrm * 0.06f, wheelRight, nrm, throwBackDir,
                            Mathf.Clamp(1.0f + speedMs * 0.14f, 0.9f, 3.8f), 0.14f, 0.32f, 0.35f, 0.72f,
                            new Color(0.84f, 0.90f, 0.96f, Mathf.Lerp(0.08f, 0.18f, wetActivity)),
                            new Color(0.90f, 0.94f, 0.98f, Mathf.Lerp(0.06f, 0.14f, wetActivity)));

                        // Fine faint stretched spray droplets
                        float dropRate = (2.0f + wetActivity * 10.0f) * _qualityScale;
                        EmitSpray(ref _sprayAccum[i], dropRate, dt, 2, contactBase, wheelRight, nrm, throwBackDir,
                            kickBase * 1.05f, 0.016f, 0.036f, 0.20f, 0.42f, wetActivity);
                    }
                    else
                    {
                        _smokeAccum[i] = 0f;
                        _sprayAccum[i] = 0f;
                    }

                    _dustAccum[i] = 0f;
                    _debrisAccum[i] = 0f;
                    _grassAccum[i] = 0f;
                }
            }

            if (_meshDirty && _skidMesh != null)
            {
                _skidMesh.vertices = _vertices;
                _skidMesh.colors = _colors;
                _meshDirty = false;
            }
        }

        private void EmitCloud(
            ParticleSystem ps,
            ref float accum,
            float rate,
            float dt,
            int maxBurst,
            Vector3 origin,
            Vector3 wheelRight,
            Vector3 normal,
            Vector3 backDir,
            float backSpeed,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax,
            Color colA,
            Color colB)
        {
            if (ps == null || rate <= 0f) return;
            accum += rate * dt;
            int count = Mathf.Min(maxBurst, Mathf.FloorToInt(accum));
            if (count <= 0) return;
            accum -= count;

            for (int k = 0; k < count; k++)
            {
                float lat = Random.Range(-0.11f, 0.11f);
                _emitParams.position = origin + wheelRight * lat + backDir * Random.Range(0.02f, 0.14f);
                _emitParams.velocity =
                    backDir * (backSpeed * Random.Range(0.70f, 1.25f)) +
                    normal * Random.Range(0.28f, 0.85f) +
                    wheelRight * Random.Range(-0.32f, 0.32f);
                _emitParams.startSize = Random.Range(sizeMin, sizeMax);
                _emitParams.startLifetime = Random.Range(lifeMin, lifeMax);
                _emitParams.rotation = Random.Range(0f, 360f);
                _emitParams.angularVelocity = Random.Range(-35f, 35f);
                _emitParams.startColor = Color.Lerp(colA, colB, Random.value);
                ps.Emit(_emitParams, 1);
            }
        }

        private void EmitDebris(
            int wheelIdx,
            ref float accum,
            float rate,
            float dt,
            int maxBurst,
            Vector3 origin,
            Vector3 wheelRight,
            Vector3 normal,
            Vector3 backDir,
            float kickSpeed,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax,
            Color colA,
            Color colB)
        {
            if (_debrisPs == null || rate <= 0f) return;
            accum += rate * dt;
            int count = Mathf.Min(maxBurst, Mathf.FloorToInt(accum));
            if (count <= 0) return;
            accum -= count;

            for (int k = 0; k < count; k++)
            {
                float lat = Random.Range(-0.11f, 0.11f);
                _emitParams.position = origin + wheelRight * lat + backDir * Random.Range(0.0f, 0.08f);
                _emitParams.velocity =
                    backDir * (kickSpeed * Random.Range(0.65f, 1.35f)) +
                    normal * Random.Range(0.95f, 2.35f) +
                    wheelRight * Random.Range(-0.55f, 0.55f);
                _emitParams.startSize = Random.Range(sizeMin, sizeMax);
                _emitParams.startLifetime = Random.Range(lifeMin, lifeMax);
                _emitParams.rotation = Random.Range(0f, 360f);
                _emitParams.angularVelocity = Random.Range(-360f, 360f);
                _emitParams.startColor = Color.Lerp(colA, colB, Random.value);
                _debrisPs.Emit(_emitParams, 1);
            }
        }

        private void EmitGrass(
            int wheelIdx,
            ref float accum,
            float rate,
            float dt,
            int maxBurst,
            Vector3 origin,
            Vector3 wheelRight,
            Vector3 normal,
            Vector3 backDir,
            float kickSpeed,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax)
        {
            if (_grassPs == null || rate <= 0f) return;
            accum += rate * dt;
            int count = Mathf.Min(maxBurst, Mathf.FloorToInt(accum));
            if (count <= 0) return;
            accum -= count;

            Color gA = new Color(0.28f, 0.44f, 0.16f, 0.92f);
            Color gB = new Color(0.46f, 0.56f, 0.22f, 0.88f);
            for (int k = 0; k < count; k++)
            {
                float lat = Random.Range(-0.12f, 0.12f);
                _emitParams.position = origin + wheelRight * lat + backDir * Random.Range(0.0f, 0.09f);
                _emitParams.velocity =
                    backDir * (kickSpeed * Random.Range(0.75f, 1.35f)) +
                    normal * Random.Range(1.05f, 2.60f) +
                    wheelRight * Random.Range(-0.65f, 0.65f);
                _emitParams.startSize = Random.Range(sizeMin, sizeMax);
                _emitParams.startLifetime = Random.Range(lifeMin, lifeMax);
                _emitParams.rotation = Random.Range(0f, 360f);
                _emitParams.angularVelocity = Random.Range(-280f, 280f);
                _emitParams.startColor = Color.Lerp(gA, gB, Random.value);
                _grassPs.Emit(_emitParams, 1);
            }
        }

        private void EmitSpray(
            ref float accum,
            float rate,
            float dt,
            int maxBurst,
            Vector3 origin,
            Vector3 wheelRight,
            Vector3 normal,
            Vector3 backDir,
            float kickSpeed,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax,
            float intensity)
        {
            if (_sprayPs == null || rate <= 0f) return;
            accum += rate * dt;
            int count = Mathf.Min(maxBurst, Mathf.FloorToInt(accum));
            if (count <= 0) return;
            accum -= count;

            Color wA = new Color(0.86f, 0.92f, 0.98f, Mathf.Lerp(0.14f, 0.26f, intensity));
            Color wB = new Color(0.94f, 0.97f, 1.0f, Mathf.Lerp(0.10f, 0.20f, intensity));
            for (int k = 0; k < count; k++)
            {
                float lat = Random.Range(-0.11f, 0.11f);
                _emitParams.position = origin + wheelRight * lat + backDir * Random.Range(0.02f, 0.12f);
                _emitParams.velocity =
                    backDir * (kickSpeed * Random.Range(0.80f, 1.35f)) +
                    normal * Random.Range(0.75f, 1.95f) +
                    wheelRight * Random.Range(-0.45f, 0.45f);
                _emitParams.startSize = Random.Range(sizeMin, sizeMax);
                _emitParams.startLifetime = Random.Range(lifeMin, lifeMax);
                _emitParams.rotation = 0f;
                _emitParams.angularVelocity = 0f;
                _emitParams.startColor = Color.Lerp(wA, wB, Random.value);
                _sprayPs.Emit(_emitParams, 1);
            }
        }

        private void ResetWheelAccumulators(int i)
        {
            _smokeAccum[i] = 0f;
            _dustAccum[i] = 0f;
            _debrisAccum[i] = 0f;
            _grassAccum[i] = 0f;
            _sprayAccum[i] = 0f;
        }

        private void WriteSkidQuad(Vector3 pl, Vector3 pr, Vector3 cl, Vector3 cr, Color col)
        {
            int vi = _nextQuad * 4;
            _vertices[vi + 0] = pl;
            _vertices[vi + 1] = pr;
            _vertices[vi + 2] = cl;
            _vertices[vi + 3] = cr;

            _colors[vi + 0] = col;
            _colors[vi + 1] = col;
            _colors[vi + 2] = col;
            _colors[vi + 3] = col;

            _nextQuad = (_nextQuad + 1) % maxSkidQuads;
            _meshDirty = true;
        }

        private static Material EnsureUrpParticleMaterial(Material mat, Texture2D tex, string name)
        {
            if (mat != null) return mat;
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            var m = new Material(sh) { name = name };
            ConfigureUrpParticleMaterial(m, tex);
            return m;
        }

        public static void ConfigureUrpParticleMaterial(Material m, Texture2D tex)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);       // Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);           // Alpha
            if (m.HasProperty("_BlendOp")) m.SetFloat("_BlendOp", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)CullMode.Off);
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
            if (m.HasProperty("_ColorMode")) m.SetFloat("_ColorMode", 0f);   // Multiply
            if (m.HasProperty("_SoftParticlesEnabled")) m.SetFloat("_SoftParticlesEnabled", 0f); // No depth texture needed!
            if (m.HasProperty("_CameraFadingEnabled")) m.SetFloat("_CameraFadingEnabled", 0f);
            if (m.HasProperty("_DistortionEnabled")) m.SetFloat("_DistortionEnabled", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_SOFTPARTICLES_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        private static Texture2D CreateSoftCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                name = "SoftSmokeFallback"
            };
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - r + 0.5f) / r;
                    float dy = (y - r + 0.5f) / r;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float a = d * d * (3f - 2f * d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, true);
            return tex;
        }

        public void Bind(CarController targetCar, Material skidMat, Material smokeMat)
        {
            car = targetCar;
            skidMaterial = skidMat;
            smokeMaterial = smokeMat;
        }

        public void BindTextures(Texture2D dust, Texture2D debris, Texture2D grass, Texture2D spray)
        {
            softDustTexture = dust;
            debrisAtlasTexture = debris;
            grassAtlasTexture = grass;
            sprayDropTexture = spray;
        }

        public void BindMaterials(Material smoke, Material dust, Material debris, Material grass, Material spray)
        {
            smokeMaterial = smoke;
            dustMaterial = dust;
            debrisMaterial = debris;
            grassMaterial = grass;
            sprayMaterial = spray;
        }
    }
}
