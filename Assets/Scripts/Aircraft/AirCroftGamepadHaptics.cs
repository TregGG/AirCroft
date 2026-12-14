using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Decoupled dual-motor controller rumble manager for AirCroft.
    /// Automatically stops motors when focus is lost, Pause Menu opens, input switches to Mouse/KB,
    /// or the user disables Rumble in the Pause Menu (persisted via PlayerPrefs).
    /// </summary>
    public static class AirCroftGamepadHaptics
    {
        private const string PrefRumbleEnabled = "AirCroft.Input.RumbleEnabled";

        private static bool _prefsLoaded;
        private static bool _enabled = true;
        private static float _activeLow;
        private static float _activeHigh;
        private static float _activeUntil;
        private static bool _motorsRunning;
        private static bool _hookedAppEvents;

        public static bool Enabled
        {
            get
            {
                EnsurePrefsLoaded();
                return _enabled;
            }
            set
            {
                EnsurePrefsLoaded();
                if (_enabled == value)
                    return;
                _enabled = value;
                PlayerPrefs.SetInt(PrefRumbleEnabled, value ? 1 : 0);
                PlayerPrefs.Save();
                if (!value)
                    StopImmediate();
            }
        }

        private static void EnsurePrefsLoaded()
        {
            if (_prefsLoaded)
                return;
            _prefsLoaded = true;
            _enabled = PlayerPrefs.GetInt(PrefRumbleEnabled, 1) != 0;

            if (!_hookedAppEvents)
            {
                _hookedAppEvents = true;
                Application.quitting += StopImmediate;
                Application.focusChanged += focused =>
                {
                    if (!focused)
                        StopImmediate();
                };
            }
        }

        /// <summary>
        /// Triggers a dual-motor rumble burst. Stronger active pulses take precedence so light
        /// autocannon ticks never cancel explosions, EMP hits, or kill confirmations.
        /// </summary>
        public static void Pulse(float lowFreq, float highFreq, float durationSeconds)
        {
            EnsurePrefsLoaded();
            if (!_enabled || !AirCroftInput.IsGamepadActive || !Application.isFocused)
                return;

            Gamepad gp = Gamepad.current;
            if (gp == null)
                return;

            float now = Time.unscaledTime;
            float clampedLow = Mathf.Clamp01(lowFreq);
            float clampedHigh = Mathf.Clamp01(highFreq);
            float newUntil = now + Mathf.Clamp(durationSeconds, 0.02f, 1.0f);

            if (now < _activeUntil)
            {
                float curStrength = _activeLow + _activeHigh;
                float newStrength = clampedLow + clampedHigh;
                if (newStrength < curStrength * 0.85f)
                    return;

                _activeLow = Mathf.Max(_activeLow, clampedLow);
                _activeHigh = Mathf.Max(_activeHigh, clampedHigh);
                _activeUntil = Mathf.Max(_activeUntil, newUntil);
            }
            else
            {
                _activeLow = clampedLow;
                _activeHigh = clampedHigh;
                _activeUntil = newUntil;
            }

            gp.SetMotorSpeeds(_activeLow, _activeHigh);
            _motorsRunning = true;
        }

        public static void PulseForSlot(byte slotIndex, string abilityId)
        {
            if (slotIndex == 0)
            {
                // Autocannon rapid crisp pulse
                Pulse(0.10f, 0.22f, 0.055f);
                return;
            }

            if (slotIndex == 1)
            {
                if (!string.IsNullOrEmpty(abilityId) && abilityId.Contains("rail"))
                    Pulse(0.58f, 0.48f, 0.16f);
                else if (!string.IsNullOrEmpty(abilityId) && abilityId.Contains("shock"))
                    Pulse(0.45f, 0.62f, 0.16f);
                else
                    Pulse(0.42f, 0.26f, 0.13f);
                return;
            }

            if (slotIndex == 2)
            {
                Pulse(0.36f, 0.50f, 0.17f);
                return;
            }

            // Ultimate activation heavy surge
            Pulse(0.68f, 0.58f, 0.28f);
        }

        public static void PulseHullHit(float damageAmount)
        {
            float scale = Mathf.Clamp01(damageAmount / 45f);
            Pulse(Mathf.Lerp(0.35f, 0.78f, scale), Mathf.Lerp(0.28f, 0.62f, scale), Mathf.Lerp(0.12f, 0.24f, scale));
        }

        public static void PulseEmpShock() => Pulse(0.34f, 0.88f, 0.28f);
        public static void PulseKillConfirm() => Pulse(0.58f, 0.75f, 0.24f);
        public static void PulseDeathExplosion() => Pulse(0.92f, 0.65f, 0.40f);
        public static void PulseUiClick() => Pulse(0.08f, 0.18f, 0.04f);

        /// <summary>
        /// Call once per frame from the active UI/session controller to decay and stop motors cleanly.
        /// </summary>
        public static void Tick()
        {
            if (!_motorsRunning)
                return;

            Gamepad gp = Gamepad.current;
            if (gp == null || !_enabled || !AirCroftInput.IsGamepadActive || !Application.isFocused)
            {
                StopImmediate();
                return;
            }

            float remaining = _activeUntil - Time.unscaledTime;
            if (remaining <= 0f)
            {
                StopImmediate();
                return;
            }

            // Smooth exponential tail-off over final 60ms so rumble never cuts abruptly
            if (remaining < 0.06f)
            {
                float t = Mathf.Clamp01(remaining / 0.06f);
                gp.SetMotorSpeeds(_activeLow * t, _activeHigh * t);
            }
        }

        public static void StopImmediate()
        {
            _activeLow = 0f;
            _activeHigh = 0f;
            _activeUntil = 0f;
            _motorsRunning = false;

            Gamepad gp = Gamepad.current;
            if (gp != null)
                gp.SetMotorSpeeds(0f, 0f);
        }
    }
}
