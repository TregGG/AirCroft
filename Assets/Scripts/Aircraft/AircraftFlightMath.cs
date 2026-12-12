using System;
using UnityEngine;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Deterministic aircraft simulation state synced across prediction and reconciliation ticks.
    /// </summary>
    [Serializable]
    public struct AircraftFlightState
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 AngularVelocity;
        public float Speed;
        public float Throttle;
        public float ManualRollCooldown;
    }

    /// <summary>
    /// Pure, deterministic arcade dogfight simulation step.
    /// Shared identically by local prediction and server authority.
    /// </summary>
    public static class AircraftFlightMath
    {
        public static AircraftFlightState Step(
            AircraftFlightState state,
            AircraftStatsSO stats,
            Vector3 aimDirection,
            float throttleInput,
            float rollInput,
            float dt,
            float maxTurnSpeedDeg,
            float turnSmoothness,
            float turnRampAngleDeg,
            FlightModifier modifier)
        {
            if (stats == null || dt <= 0f)
                return state;

            float speedMult = modifier.SpeedMultiplier > 0f ? modifier.SpeedMultiplier : 1f;
            float turnMult = modifier.TurnMultiplier > 0f ? modifier.TurnMultiplier : 1f;
            float rollMult = modifier.RollMultiplier > 0f ? modifier.RollMultiplier : 1f;

            throttleInput = Mathf.Clamp(throttleInput, -1f, 1f);
            rollInput = Mathf.Clamp(rollInput, -1f, 1f);

            // 1. Sanitize aim direction + soft horizontal arena boundary return guard.
            Vector3 forward = state.Rotation * Vector3.forward;
            if (aimDirection.sqrMagnitude < 0.0001f)
                aimDirection = forward;
            else
                aimDirection.Normalize();

            Vector2 flatPos = new Vector2(state.Position.x, state.Position.z);
            float arenaDist = flatPos.magnitude;
            const float softBoundaryRadius = 4500f;
            if (arenaDist > softBoundaryRadius)
            {
                Vector3 toCenter = new Vector3(-state.Position.x, 0f, -state.Position.z).normalized;
                float returnBlend = Mathf.Clamp01((arenaDist - softBoundaryRadius) / 800f);
                aimDirection = Vector3.Slerp(aimDirection, toCenter, returnBlend).normalized;
            }

            // Soft upper altitude ceiling pitch-level guard (gently eases upward aim level approaching MaxAltitude).
            float maxAlt = stats.MaxAltitude > 100f ? stats.MaxAltitude : 2000f;
            float softCeilStart = maxAlt - 120f;
            if (state.Position.y > softCeilStart && aimDirection.y > 0f)
            {
                float ceilT = Mathf.Clamp01((state.Position.y - softCeilStart) / 120f);
                Vector3 levelAim = new Vector3(aimDirection.x, 0f, aimDirection.z);
                if (levelAim.sqrMagnitude > 0.0001f)
                    aimDirection = Vector3.Slerp(aimDirection, levelAim.normalized, ceilT).normalized;
            }

            // 2. Smoothly damped pitch/yaw steering toward cursor aim direction.
            float effectiveTurnSpeed = maxTurnSpeedDeg * turnMult;
            float angleToAim = Vector3.Angle(forward, aimDirection);
            Vector3 desiredAngularVelocity = Vector3.zero;
            if (angleToAim > 0.05f)
            {
                Vector3 turnAxis = Vector3.Cross(forward, aimDirection);
                if (turnAxis.sqrMagnitude > 0.000001f)
                {
                    turnAxis.Normalize();
                    float rampScale = Mathf.Clamp01(angleToAim / Mathf.Max(1f, turnRampAngleDeg));
                    desiredAngularVelocity = turnAxis * (effectiveTurnSpeed * rampScale);
                }
            }

            float smoothT = 1f - Mathf.Exp(-Mathf.Max(0.5f, turnSmoothness) * dt);
            state.AngularVelocity = Vector3.Lerp(state.AngularVelocity, desiredAngularVelocity, smoothT);

            float turnStepDeg = state.AngularVelocity.magnitude * dt;
            if (turnStepDeg > 0.0001f)
            {
                Quaternion turnDelta = Quaternion.AngleAxis(turnStepDeg, state.AngularVelocity.normalized);
                state.Rotation = turnDelta * state.Rotation;
            }

            // 3. Throttle + turn induced drag (bleeds speed proportionally during sustained hard turns).
            state.Throttle = Mathf.Clamp01(state.Throttle + throttleInput * stats.ThrottleChangeRate * dt);
            float minAirspeed = stats.MinSpeed * speedMult;
            float baseTargetSpeed = Mathf.Lerp(minAirspeed, stats.MaxSpeed * speedMult, state.Throttle);
            float turnLoad = effectiveTurnSpeed > 0.1f
                ? Mathf.Clamp01(state.AngularVelocity.magnitude / effectiveTurnSpeed)
                : 0f;
            float turnPenalty = Mathf.Clamp01(stats.TurnSpeedPenaltyFraction) * turnLoad;
            float targetSpeed = Mathf.Max(minAirspeed, baseTargetSpeed * (1f - turnPenalty));

            float accel = stats.AccelerationRate * Mathf.Max(1f, speedMult);
            if (speedMult < 1f && state.Speed > targetSpeed)
            {
                float brakeBoost = speedMult < 0.25f
                    ? 16f
                    : Mathf.Lerp(7f, 1f, Mathf.Clamp01(speedMult));
                accel = stats.AccelerationRate * brakeBoost;
            }
            else if (turnLoad > 0.01f && state.Speed > targetSpeed)
            {
                accel += stats.TurnDragRate * turnLoad;
            }
            state.Speed = Mathf.MoveTowards(state.Speed, targetSpeed, accel * dt);

            // 4. Roll handling: manual A/D overrides auto-bank; releasing returns gently to banked/level flight.
            Vector3 currentForward = state.Rotation * Vector3.forward;
            if (Mathf.Abs(rollInput) > 0.01f)
            {
                float rollSign = -rollInput; // -1 = A (left wing down), +1 = D (right wing down)
                Quaternion rollDelta = Quaternion.AngleAxis(rollSign * stats.ManualRollSpeedDeg * rollMult * dt, Vector3.forward);
                state.Rotation = state.Rotation * rollDelta;
                state.ManualRollCooldown = stats.ManualRollOverrideCooldown;
            }
            else
            {
                if (state.ManualRollCooldown > 0f)
                    state.ManualRollCooldown = Mathf.Max(0f, state.ManualRollCooldown - dt);

                if (state.ManualRollCooldown <= 0f)
                {
                    float verticalDot = Mathf.Abs(Vector3.Dot(currentForward, Vector3.up));
                    if (verticalDot < 0.96f)
                    {
                        Vector3 localAim = Quaternion.Inverse(state.Rotation) * aimDirection;
                        float bankFraction = Mathf.Clamp(localAim.x * stats.AutoBankSensitivity, -1f, 1f);
                        float targetBankDeg = -bankFraction * stats.MaxAutoBankDeg;

                        Vector3 desiredUp = Quaternion.AngleAxis(targetBankDeg, currentForward) * Vector3.up;
                        Vector3 projectedUp = Vector3.ProjectOnPlane(desiredUp, currentForward);
                        if (projectedUp.sqrMagnitude > 0.0001f)
                        {
                            projectedUp.Normalize();
                            Vector3 currentUp = state.Rotation * Vector3.up;
                            float rollError = Vector3.SignedAngle(currentUp, projectedUp, currentForward);
                            float maxRollStep = stats.AutoRollSpeedDeg * rollMult * dt;
                            float appliedRoll = Mathf.Clamp(rollError, -maxRollStep, maxRollStep);
                            state.Rotation = Quaternion.AngleAxis(appliedRoll, currentForward) * state.Rotation;
                        }
                    }
                }
            }

            state.Rotation = Quaternion.Normalize(state.Rotation);

            // 5. Advance along forward vector.
            Vector3 newForward = state.Rotation * Vector3.forward;
            state.Position += newForward * (state.Speed * dt);

            // 6. Optional soft floor guard (disabled in Victoria Bay so diving into water/land crashes cleanly).
            if (stats.EnforceMinAltitudeFloor && state.Position.y < stats.MinAltitude)
            {
                state.Position.y = stats.MinAltitude;
                if (newForward.y < 0f)
                {
                    Vector3 flatForward = new Vector3(newForward.x, 0f, newForward.z);
                    if (flatForward.sqrMagnitude > 0.0001f)
                    {
                        Quaternion levelDelta = Quaternion.FromToRotation(newForward, flatForward.normalized);
                        state.Rotation = Quaternion.Normalize(levelDelta * state.Rotation);
                    }
                }
            }
            else if (state.Position.y < -30f)
            {
                // Deep emergency safety net beneath the ocean floor.
                state.Position.y = -30f;
            }

            // 7. Hard upper operational ceiling (2 km default) so aircraft cannot climb into orbit.
            if (state.Position.y > maxAlt)
            {
                state.Position.y = maxAlt;
                if (newForward.y > 0f)
                {
                    Vector3 flatForward = new Vector3(newForward.x, 0f, newForward.z);
                    if (flatForward.sqrMagnitude > 0.0001f)
                    {
                        Quaternion levelDelta = Quaternion.FromToRotation(newForward, flatForward.normalized);
                        state.Rotation = Quaternion.Normalize(levelDelta * state.Rotation);
                    }
                }
            }

            return state;
        }
    }
}
