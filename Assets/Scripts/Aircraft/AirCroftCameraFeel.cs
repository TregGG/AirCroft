using UnityEngine;

namespace AirCroft.Aircraft
{
    public enum CameraFeedbackTier
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    /// <summary>
    /// 100% client-side, decoupled camera feel ("juice") impulse hub following trauma-based
    /// Perlin-noise shake (shake = trauma^2), real-time unscaled decay, critically damped FOV punch
    /// and directional recoil kick springs, and a persisted 0%-100% accessibility ShakeScale toggle.
    /// Never modifies Time.timeScale, physics, or FishNet simulation state.
    /// </summary>
    public static class AirCroftCameraFeel
    {
        private const string PrefShakeScale = "AirCroft.Camera.ShakeScale";

        private static bool _prefsLoaded;
        private static float _shakeScale = 1.0f;

        private static float _trauma;
        private static float _noiseClock;
        private static float _fovPunch;
        private static float _fovPunchVel;
        private static Vector3 _recoilOffset;
        private static Vector3 _recoilVel;
        private static float _lastAutocannonTime = -10f;

        /// <summary>
        /// Accessibility multiplier in [0..1] persisted via PlayerPrefs.
        /// 0 disables all camera shake and recoil jitter while preserving clear gameplay readability.
        /// </summary>
        public static float ShakeScale
        {
            get
            {
                EnsurePrefsLoaded();
                return _shakeScale;
            }
            set
            {
                EnsurePrefsLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_shakeScale, clamped))
                    return;
                _shakeScale = clamped;
                PlayerPrefs.SetFloat(PrefShakeScale, _shakeScale);
                PlayerPrefs.Save();
                if (_shakeScale <= 0.001f)
                    ResetAll();
            }
        }

        public static float CurrentTrauma => _trauma;

        private static void EnsurePrefsLoaded()
        {
            if (_prefsLoaded)
                return;
            _prefsLoaded = true;
            _shakeScale = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefShakeScale, 1.0f));
        }

        public static void ResetAll()
        {
            _trauma = 0f;
            _fovPunch = 0f;
            _fovPunchVel = 0f;
            _recoilOffset = Vector3.zero;
            _recoilVel = Vector3.zero;
        }

        public static void AddTrauma(float amount)
        {
            EnsurePrefsLoaded();
            if (_shakeScale <= 0.001f || amount <= 0f)
                return;
            _trauma = Mathf.Clamp01(_trauma + amount);
        }

        public static void AddFovPunch(float deltaFov)
        {
            EnsurePrefsLoaded();
            if (Mathf.Abs(deltaFov) < 0.01f)
                return;
            // Scale subtle FOV punches gently when shake is reduced, but keep boost readability
            float scale = Mathf.Lerp(0.35f, 1.0f, _shakeScale);
            _fovPunch = Mathf.Clamp(_fovPunch + deltaFov * scale, -10f, 14f);
        }

        public static void AddRecoilKick(Vector3 localKick)
        {
            EnsurePrefsLoaded();
            if (_shakeScale <= 0.001f)
                return;
            _recoilOffset = Vector3.ClampMagnitude(_recoilOffset + localKick * _shakeScale, 1.6f);
        }

        /// <summary>
        /// Fires a proportional feedback bundle by tier (Small / Medium / Large).
        /// </summary>
        public static void TriggerTier(CameraFeedbackTier tier, float customFovPunch = 0f, Vector3? localKick = null)
        {
            switch (tier)
            {
                case CameraFeedbackTier.Small:
                    AddTrauma(0.14f);
                    break;
                case CameraFeedbackTier.Medium:
                    AddTrauma(0.38f);
                    break;
                case CameraFeedbackTier.Large:
                    AddTrauma(0.82f);
                    break;
            }

            if (Mathf.Abs(customFovPunch) > 0.01f)
                AddFovPunch(customFovPunch);
            if (localKick.HasValue)
                AddRecoilKick(localKick.Value);
        }

        public static void TriggerSlotFire(byte slotIndex, string abilityId)
        {
            if (slotIndex == 0)
            {
                // Autocannon: crisp Small-tier mechanical kick, rate-clamped so held fire never feels nauseating
                float now = Time.unscaledTime;
                if (now - _lastAutocannonTime >= 0.075f)
                {
                    _lastAutocannonTime = now;
                    // Cap continuous autocannon trauma ceiling at 0.28 so heavy hits still punch clearly above it
                    if (_trauma < 0.28f)
                        AddTrauma(Mathf.Min(0.11f, 0.28f - _trauma));
                    AddRecoilKick(new Vector3(0f, -0.02f, -0.09f));
                }
                return;
            }

            if (slotIndex == 1)
            {
                if (!string.IsNullOrEmpty(abilityId) && abilityId.Contains("rail"))
                {
                    // 360 Rail Gun: heavy crisp electromagnetic recoil kick + tight FOV snap
                    TriggerTier(CameraFeedbackTier.Medium, customFovPunch: -3.2f, localKick: new Vector3(0f, 0.08f, -0.68f));
                    AddTrauma(0.14f);
                }
                else if (!string.IsNullOrEmpty(abilityId) && abilityId.Contains("shock"))
                {
                    TriggerTier(CameraFeedbackTier.Medium, customFovPunch: 2.2f, localKick: new Vector3(0f, 0.05f, -0.40f));
                }
                else
                {
                    // Rocket Salvo / Homing / Manual Missile launch
                    TriggerTier(CameraFeedbackTier.Medium, customFovPunch: 1.5f, localKick: new Vector3(0f, -0.04f, -0.28f));
                }
                return;
            }

            if (slotIndex == 2)
            {
                // Tactical surge (Afterburner, Phase Blink, Cobra Snap-Turn, Spatial Switch, Temporal Rewind)
                if (!string.IsNullOrEmpty(abilityId) && (abilityId.Contains("blink") || abilityId.Contains("switch") || abilityId.Contains("temporal")))
                {
                    TriggerTier(CameraFeedbackTier.Medium, customFovPunch: 6.5f, localKick: new Vector3(0f, 0f, -0.55f));
                    AirCroftGraphicsQuality.TriggerChromaticImpulse(0.28f);
                }
                else
                {
                    TriggerTier(CameraFeedbackTier.Medium, customFovPunch: 5.0f, localKick: new Vector3(0f, -0.05f, -0.42f));
                }
                return;
            }

            // Ultimate activation: Large-tier surge!
            TriggerTier(CameraFeedbackTier.Large, customFovPunch: 7.5f, localKick: new Vector3(0f, 0.06f, -0.75f));
            AirCroftGraphicsQuality.TriggerChromaticImpulse(0.26f);
        }

        public static void TriggerHullHit(float damageAmount)
        {
            float dmg01 = Mathf.Clamp01(damageAmount / 45f);
            float traumaAdd = Mathf.Lerp(0.32f, 0.72f, dmg01);
            AddTrauma(traumaAdd);
            AddFovPunch(Mathf.Lerp(-1.4f, -3.6f, dmg01));
            // Slight lateral/downward jolt so hull hits feel physically distinct from forward weapon recoil
            float side = (Time.frameCount % 2 == 0) ? 1f : -1f;
            AddRecoilKick(new Vector3(side * Mathf.Lerp(0.18f, 0.45f, dmg01), -0.16f, -0.22f));
            if (dmg01 > 0.35f)
                AirCroftGraphicsQuality.TriggerChromaticImpulse(Mathf.Lerp(0.14f, 0.32f, dmg01));
        }

        public static void TriggerEmpShock()
        {
            TriggerTier(CameraFeedbackTier.Large, customFovPunch: -4.2f, localKick: new Vector3(0.25f, -0.20f, -0.35f));
            AirCroftGraphicsQuality.TriggerChromaticImpulse(0.42f);
        }

        public static void TriggerKillConfirm()
        {
            // Clean celebratory micro-punch (Medium-low trauma + slight crisp FOV snap)
            AddTrauma(0.24f);
            AddFovPunch(2.4f);
        }

        public static void TriggerDeathBlast()
        {
            TriggerTier(CameraFeedbackTier.Large, customFovPunch: 9.0f, localKick: new Vector3(0f, 0.35f, -1.1f));
            AddTrauma(0.25f);
            AirCroftGraphicsQuality.TriggerChromaticImpulse(0.45f);
        }

        /// <summary>
        /// Distance-attenuated explosion rumble relative to the active Main Camera.
        /// </summary>
        public static void TriggerNearbyExplosion(Vector3 worldPos, float blastRadius)
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            float maxHearDist = Mathf.Clamp(blastRadius * 6.5f, 85f, 340f);
            float dist = Vector3.Distance(cam.transform.position, worldPos);
            if (dist >= maxHearDist)
                return;

            float proximity = 1f - Mathf.Clamp01(dist / maxHearDist);
            float falloff = proximity * proximity;
            float sizeFactor = Mathf.Clamp01(blastRadius / 40f);
            float traumaAdd = Mathf.Lerp(0.26f, 0.88f, sizeFactor) * falloff;
            AddTrauma(traumaAdd);
            if (falloff > 0.35f)
                AddFovPunch(2.5f * falloff * sizeFactor);
        }

        /// <summary>
        /// Advances trauma and spring physics in REAL TIME (Time.unscaledDeltaTime) and outputs
        /// smooth Perlin-noise rotational angles (degrees), local positional offset, and FOV delta.
        /// </summary>
        public static void StepAndSample(
            float unscaledDeltaTime,
            bool paused,
            float traumaDecayRate,
            float shakeFrequency,
            Vector3 maxShakeAnglesDeg,
            Vector3 maxShakeOffset,
            out Vector3 outLocalPosOffset,
            out Vector3 outLocalEulerDeg,
            out float outFovDelta)
        {
            EnsurePrefsLoaded();
            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.05f);

            // Always decay trauma in real time so effects never freeze off-center
            if (_trauma > 0f)
                _trauma = Mathf.Max(0f, _trauma - Mathf.Max(0.2f, traumaDecayRate) * dt);

            // Critically damped spring return for FOV punch & directional recoil offset (snaps to 0 at rest)
            _fovPunch = Mathf.SmoothDamp(_fovPunch, 0f, ref _fovPunchVel, 0.14f, Mathf.Infinity, dt);
            if (Mathf.Abs(_fovPunch) < 0.005f && Mathf.Abs(_fovPunchVel) < 0.01f)
            {
                _fovPunch = 0f;
                _fovPunchVel = 0f;
            }

            _recoilOffset = Vector3.SmoothDamp(_recoilOffset, Vector3.zero, ref _recoilVel, 0.11f, Mathf.Infinity, dt);
            if (_recoilOffset.sqrMagnitude < 0.00001f && _recoilVel.sqrMagnitude < 0.0001f)
            {
                _recoilOffset = Vector3.zero;
                _recoilVel = Vector3.zero;
            }

            if (paused)
            {
                outLocalPosOffset = Vector3.zero;
                outLocalEulerDeg = Vector3.zero;
                outFovDelta = 0f;
                return;
            }

            _noiseClock += dt * Mathf.Max(4f, shakeFrequency);

            float shake = _trauma * _trauma * _shakeScale;
            if (shake > 0.0001f)
            {
                // 3 decorrelated Perlin noise channels mapped to [-1..1] — organic cockpit rumble, zero harsh static buzz
                float nx = Mathf.PerlinNoise(_noiseClock, 11.3f) * 2f - 1f;
                float ny = Mathf.PerlinNoise(_noiseClock, 47.9f) * 2f - 1f;
                float nz = Mathf.PerlinNoise(_noiseClock, 89.1f) * 2f - 1f;

                float px = Mathf.PerlinNoise(_noiseClock * 1.15f, 131.7f) * 2f - 1f;
                float py = Mathf.PerlinNoise(_noiseClock * 1.15f, 173.4f) * 2f - 1f;
                float pz = Mathf.PerlinNoise(_noiseClock * 1.15f, 219.8f) * 2f - 1f;

                outLocalEulerDeg = new Vector3(
                    nx * maxShakeAnglesDeg.x * shake,
                    ny * maxShakeAnglesDeg.y * shake,
                    nz * maxShakeAnglesDeg.z * shake);

                outLocalPosOffset = _recoilOffset + new Vector3(
                    px * maxShakeOffset.x * shake,
                    py * maxShakeOffset.y * shake,
                    pz * maxShakeOffset.z * shake);
            }
            else
            {
                outLocalEulerDeg = Vector3.zero;
                outLocalPosOffset = _recoilOffset;
            }

            outFovDelta = _fovPunch;
        }
    }
}
