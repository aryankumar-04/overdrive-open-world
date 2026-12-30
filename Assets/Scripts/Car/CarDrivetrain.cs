using UnityEngine;

namespace Overdrive.Car
{
    /// <summary>
    /// Handles 2024 RS6 Avant GT engine torque curve, RPM, 8-speed automatic shifting without hunting,
    /// reverse interlock (brake first, reverse only when stopped), and speed governors.
    /// </summary>
    public class CarDrivetrain
    {
        public DriveMode Mode { get; private set; } = DriveMode.Drive;
        /// <summary>1..8 in Drive, 0 in Neutral, -1 in Reverse.</summary>
        public int GearIndex { get; private set; } = 1;
        public float EngineRpm { get; private set; } = 800f;
        public bool IsShifting { get; private set; }

        private float _shiftTimer;
        private float _shiftCooldown;

        public void Reset(CarSpecSO spec)
        {
            Mode = DriveMode.Drive;
            GearIndex = 1;
            EngineRpm = spec != null ? spec.IdleRpm : 800f;
            IsShifting = false;
            _shiftTimer = 0f;
            _shiftCooldown = 0f;
        }

        public string GetGearLabel()
        {
            if (Mode == DriveMode.Neutral) return "N";
            if (Mode == DriveMode.Reverse) return "R";
            return "D" + Mathf.Clamp(GearIndex, 1, 8);
        }

        public float GetCurrentGearRatio(CarSpecSO spec)
        {
            if (Mode == DriveMode.Reverse) return spec.ReverseGearRatio;
            if (Mode == DriveMode.Neutral) return 0f;
            int idx = Mathf.Clamp(GearIndex - 1, 0, spec.ForwardGearRatios.Length - 1);
            return spec.ForwardGearRatios[idx];
        }

        /// <summary>
        /// Computes drive/brake intent (ensuring S brakes first before reversing) and returns total axle torque before AWD split.
        /// </summary>
        public void Step(
            CarSpecSO spec,
            float dt,
            float throttleIn,
            float brakeIn,
            float forwardSpeedMs,
            float avgDrivenWheelRpm,
            out float motorThrottle,
            out float serviceBrake,
            out float totalWheelTorqueNm,
            out bool isEngineBraking,
            bool engineRunning = true)
        {
            float forwardKmh = forwardSpeedMs * 3.6f;
            float absSpeedKmh = Mathf.Abs(forwardKmh);

            if (_shiftCooldown > 0f) _shiftCooldown -= dt;
            if (_shiftTimer > 0f)
            {
                _shiftTimer -= dt;
                if (_shiftTimer <= 0f) IsShifting = false;
            }

            // When the engine is Off, Starting, or Stopping: block all drive/reverse torque,
            // let the car coast naturally, and keep service braking functional in either travel direction.
            if (!engineRunning)
            {
                motorThrottle = 0f;
                isEngineBraking = false;
                totalWheelTorqueNm = 0f;
                if (forwardKmh > spec.ReverseEngageMaxSpeedKmh)
                    serviceBrake = brakeIn;
                else if (forwardKmh < -spec.ReverseEngageMaxSpeedKmh)
                    serviceBrake = throttleIn;
                else
                    serviceBrake = brakeIn;

                EngineRpm = Mathf.Lerp(EngineRpm, 0f, 1f - Mathf.Exp(-spec.RpmFallRate * dt));
                return;
            }

            // Direction / Reverse interlock: S always brakes while moving forward; only shifts to R once stopped.
            motorThrottle = 0f;
            serviceBrake = 0f;

            if (Mode == DriveMode.Reverse)
            {
                if (throttleIn > 0.05f)
                {
                    if (forwardKmh < -spec.ReverseEngageMaxSpeedKmh)
                    {
                        serviceBrake = throttleIn;
                    }
                    else
                    {
                        Mode = DriveMode.Drive;
                        GearIndex = 1;
                        _shiftCooldown = spec.ShiftCooldownSeconds;
                        motorThrottle = throttleIn;
                    }
                }
                else
                {
                    motorThrottle = brakeIn;
                    // Return to D1 smoothly when sitting idle with no reverse held is optional; keep R ready until W pressed.
                }
            }
            else
            {
                if (brakeIn > 0.05f && throttleIn <= 0.05f)
                {
                    if (forwardKmh > spec.ReverseEngageMaxSpeedKmh)
                    {
                        serviceBrake = brakeIn;
                    }
                    else if (absSpeedKmh <= spec.ReverseEngageMaxSpeedKmh && Mode != DriveMode.Reverse)
                    {
                        Mode = DriveMode.Reverse;
                        GearIndex = -1;
                        _shiftCooldown = spec.ShiftCooldownSeconds;
                        motorThrottle = brakeIn;
                    }
                }
                else
                {
                    if (Mode == DriveMode.Neutral && throttleIn > 0.05f)
                    {
                        Mode = DriveMode.Drive;
                        GearIndex = 1;
                    }
                    motorThrottle = throttleIn;
                    serviceBrake = brakeIn;
                }
            }

            // Update RPM from wheel speed (with torque converter slip floor on launch)
            float gearRatio = Mathf.Abs(GetCurrentGearRatio(spec));
            float wheelBasedRpm = Mathf.Abs(avgDrivenWheelRpm) * gearRatio * spec.FinalDriveRatio;
            float groundWheelRpm = (absSpeedKmh / 3.6f) / (2f * Mathf.PI * Mathf.Max(0.1f, spec.WheelRadius)) * 60f;
            float groundBasedRpm = groundWheelRpm * gearRatio * spec.FinalDriveRatio;
            // Use ground-consistent RPM for shift logic so brief wheel-spin spikes at launch cannot trigger fake upshifts.
            float shiftRpm = Mathf.Min(wheelBasedRpm, groundBasedRpm * 1.12f + 150f);

            float converterFloor = (Mode != DriveMode.Neutral && motorThrottle > 0.1f && absSpeedKmh < 35f)
                ? Mathf.Lerp(spec.IdleRpm, spec.LaunchRpm, motorThrottle)
                : spec.IdleRpm;
            float targetRpm = Mathf.Clamp(Mathf.Max(shiftRpm, converterFloor), spec.IdleRpm, spec.MaxRpm + 250f);

            float rpmRate = targetRpm > EngineRpm ? spec.RpmRiseRate : spec.RpmFallRate;
            EngineRpm = Mathf.Lerp(EngineRpm, targetRpm, 1f - Mathf.Exp(-rpmRate * dt));

            // Automatic 8-speed shifting (with hysteresis, min speed guard, & cooldown to eliminate gear hunting)
            if (Mode == DriveMode.Drive && !IsShifting && _shiftCooldown <= 0f)
            {
                int gearCount = spec.ForwardGearRatios.Length;
                float upshiftRpm = Mathf.Lerp(spec.UpshiftRpmLowThrottle, spec.UpshiftRpmHighThrottle, motorThrottle);
                float downshiftRpm = motorThrottle > 0.85f ? spec.DownshiftRpmKickdown : spec.DownshiftRpmNormal;
                float minUpshiftKmh = GearIndex == 1 ? 22f : 10f;

                if (GearIndex < gearCount && absSpeedKmh >= minUpshiftKmh && shiftRpm >= upshiftRpm && motorThrottle > 0.05f)
                {
                    GearIndex++;
                    IsShifting = true;
                    _shiftTimer = spec.ShiftDurationSeconds;
                    _shiftCooldown = spec.ShiftCooldownSeconds;
                }
                else if (GearIndex > 1 && shiftRpm <= downshiftRpm && serviceBrake < 0.05f)
                {
                    float nextRatio = spec.ForwardGearRatios[GearIndex - 2];
                    float projectedRpm = groundWheelRpm * nextRatio * spec.FinalDriveRatio;
                    if (projectedRpm < upshiftRpm - 650f)
                    {
                        GearIndex--;
                        IsShifting = true;
                        _shiftTimer = spec.ShiftDurationSeconds * 0.7f;
                        _shiftCooldown = spec.ShiftCooldownSeconds;
                    }
                }
                else if (GearIndex > 1 && serviceBrake > 0.1f && shiftRpm < spec.DownshiftRpmNormal + 400f)
                {
                    GearIndex--;
                    _shiftCooldown = spec.ShiftCooldownSeconds * 0.8f;
                }
            }

            // Compute wheel torque
            isEngineBraking = false;
            if (IsShifting || Mode == DriveMode.Neutral)
            {
                totalWheelTorqueNm = 0f;
                return;
            }

            float sign = Mode == DriveMode.Reverse ? -1f : 1f;
            float activeRatio = Mathf.Abs(GetCurrentGearRatio(spec)) * spec.FinalDriveRatio;

            if (motorThrottle > 0.02f)
            {
                float engineTorque = spec.TorqueCurve.Evaluate(Mathf.Clamp(EngineRpm, spec.IdleRpm, spec.MaxRpm + 200f));

                // Soft electronic speed governor (305 km/h forward, 40 km/h reverse)
                float limitKmh = Mode == DriveMode.Reverse ? spec.ReverseSpeedLimitKmh : spec.TopSpeedKmh;
                float govStart = limitKmh - spec.GovernorSoftBandKmh;
                float governorScale = 1f;
                if (absSpeedKmh >= govStart)
                {
                    governorScale = Mathf.Clamp01((limitKmh - absSpeedKmh) / Mathf.Max(0.5f, spec.GovernorSoftBandKmh));
                }

                // Soft rev limiter near max RPM
                float revCut = EngineRpm > spec.MaxRpm - 150f
                    ? Mathf.Clamp01((spec.MaxRpm + 150f - EngineRpm) / 300f)
                    : 1f;

                totalWheelTorqueNm = sign * engineTorque * motorThrottle * activeRatio * spec.DrivetrainEfficiency * governorScale * revCut;
            }
            else if (absSpeedKmh > 3f && serviceBrake < 0.05f)
            {
                isEngineBraking = true;
                totalWheelTorqueNm = -sign * spec.EngineBrakingTorqueNm * activeRatio * 0.12f;
            }
            else
            {
                totalWheelTorqueNm = 0f;
            }
        }
    }
}
