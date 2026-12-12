using UnityEngine;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Tunable flight parameters for an aircraft archetype.
    /// Kept separate from networking and weapons so each aircraft can define its own handling.
    /// </summary>
    [CreateAssetMenu(fileName = "AircraftStats", menuName = "AirCroft/Aircraft Stats")]
    public class AircraftStatsSO : ScriptableObject
    {
        [Header("Speed & Throttle")]
        [Tooltip("Minimum airborne cruise speed (units/sec) at 0% throttle.")]
        [Min(1f)]
        public float MinSpeed = 28f;

        [Tooltip("Maximum forward airspeed (units/sec) at 100% throttle.")]
        [Min(5f)]
        public float MaxSpeed = 115f;

        [Tooltip("Initial throttle percentage (0-1) on spawn.")]
        [Range(0f, 1f)]
        public float DefaultThrottle = 0.55f;

        [Tooltip("How fast throttle (0-1) changes per second while holding W or S.")]
        [Min(0.05f)]
        public float ThrottleChangeRate = 0.5f;

        [Tooltip("How quickly forward airspeed accelerates/decelerates toward target throttle speed (units/sec^2).")]
        [Min(1f)]
        public float AccelerationRate = 32f;

        [Tooltip("Maximum fraction of target airspeed lost during a sustained maximum-rate turn (0.25 = 25% slower).")]
        [Range(0f, 0.6f)]
        public float TurnSpeedPenaltyFraction = 0.25f;

        [Tooltip("Extra deceleration (units/sec^2) applied at full turn load to bleed energy in sharp turns.")]
        [Min(0f)]
        public float TurnDragRate = 18f;

        [Header("Mouse-Aim Steering (War Thunder Style)")]
        [Tooltip("Maximum angular speed (degrees/sec) the nose turns toward the mouse aim direction.")]
        [Min(5f)]
        public float MaxTurnSpeedDeg = 75f;

        [Tooltip("How smoothly the aircraft eases into and out of turns (lower = smoother/heavier, higher = snappier).")]
        [Range(1f, 25f)]
        public float TurnSmoothness = 6f;

        [Tooltip("Aim angle (degrees) at which full turn speed is reached; smaller angles ease proportionally.")]
        [Range(5f, 60f)]
        public float TurnRampAngleDeg = 22f;

        [Tooltip("Normalized viewport radius from screen center where the aircraft stops turning.")]
        [Range(0f, 0.25f)]
        public float AimDeadzone = 0.06f;

        [Tooltip("How far ahead (units) the mouse cursor ray projects the 3D aim target.")]
        [Min(20f)]
        public float AimProjectionDistance = 300f;

        [Tooltip("Multiplier for turning horizontal aim offset into automatic wing bank.")]
        [Range(0f, 4f)]
        public float AutoBankSensitivity = 1.6f;

        [Tooltip("Maximum bank angle (degrees) applied automatically during mouse-aim turns.")]
        [Range(0f, 85f)]
        public float MaxAutoBankDeg = 62f;

        [Tooltip("Roll speed (degrees/sec) used when auto-banking or gently leveling wings.")]
        [Min(5f)]
        public float AutoRollSpeedDeg = 75f;

        [Header("Manual Roll (A / D)")]
        [Tooltip("Manual roll speed (degrees/sec) when holding A or D.")]
        [Min(10f)]
        public float ManualRollSpeedDeg = 165f;

        [Tooltip("Seconds after releasing A/D before gentle auto-bank/leveling resumes.")]
        [Min(0f)]
        public float ManualRollOverrideCooldown = 0.35f;

        [Header("Arena Bounds & Environment Collision")]
        [Tooltip("If enabled, keeps aircraft above MinAltitude instead of colliding with water/ground.")]
        public bool EnforceMinAltitudeFloor = false;

        [Tooltip("Minimum altitude when EnforceMinAltitudeFloor is enabled.")]
        public float MinAltitude = 4f;

        [Tooltip("Maximum operational flight ceiling (units/meters, e.g. 2000 = 2 km).")]
        [Min(100f)]
        public float MaxAltitude = 2000f;

        [Tooltip("Enable server-authoritative crash explosions when colliding with buildings, islands, bridges, or water.")]
        public bool EnableEnvironmentCollision = true;

        [Tooltip("Forgiving fuselage sphere-cast radius (units) for environment crash detection so tight canyon weaves feel fair.")]
        [Range(0.8f, 6f)]
        public float EnvironmentCollisionRadius = 2.6f;

        [Tooltip("Seconds after taking enemy damage during which a terrain crash awards kill credit to the last attacker.")]
        [Range(0f, 15f)]
        public float CrashKillCreditWindowSeconds = 6f;

        [Header("Combat & Health")]
        [Min(1f)]
        public float MaxHealth = 100f;

        [Min(0.5f)]
        public float RespawnDelaySeconds = 3.5f;

        [Min(0f)]
        public float SpawnProtectionSeconds = 2.0f;

        [Header("Chase Camera")]
        public Vector3 CameraOffset = new Vector3(0f, 3.4f, -12.5f);
        public float CameraPositionFollowSpeed = 14f;
        public float CameraRotationFollowSpeed = 10f;
        public float BaseFov = 62f;
        public float MaxSpeedFov = 78f;
    }
}
