using UnityEngine;

namespace Overdrive.Car
{
    public enum DriveMode
    {
        Neutral = 0,
        Drive = 1,
        Reverse = -1
    }

    public enum EngineState
    {
        Off = 0,
        Starting = 1,
        Running = 2,
        Stopping = 3
    }

    /// <summary>
    /// Live telemetry snapshot exposed by CarController for UI, Camera, Lights, Audio, and Test Mode.
    /// </summary>
    [System.Serializable]
    public struct CarPhysicsState
    {
        public float SpeedKmh;
        public float ForwardSpeedMs;
        public float ForwardSpeedKmh;
        public float Rpm;
        public float NormalizedRpm;
        public DriveMode Mode;
        public EngineState EngineState;
        /// <summary>1..8 in Drive, 0 in Neutral, -1 in Reverse.</summary>
        public int GearIndex;
        public string GearLabel;
        public bool IsShifting;
        public bool IsReversing;
        public bool IsBraking;

        public float ThrottleInput;
        public float BrakeInput;
        public float SteerInput;
        public float SteerAngleDeg;
        public bool HandbrakeActive;

        public bool IsAbsActive;
        public bool IsTcsActive;
        public bool IsEspActive;

        public float MaxForwardSlip;
        public float MaxSidewaysSlip;
        public int GroundedWheels;
        public SurfaceType PrimarySurface;

        public bool IsFlipped;
        public float FlipTimer;
        public float YawRateDegPerSec;
    }
}
