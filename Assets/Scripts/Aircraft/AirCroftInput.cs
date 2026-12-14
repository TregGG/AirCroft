using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Aircraft
{
    public enum AirCroftInputMode
    {
        KeyboardMouse = 0,
        Gamepad = 1
    }

    /// <summary>
    /// Centralized, decoupled input helper supporting seamless hot-switching between
    /// Mouse + Keyboard and Xbox / PlayStation / generic Gamepads (Unity Input System).
    ///
    /// Combat Triggers Gamepad Layout:
    ///   Left Stick          : Pitch & Yaw steering (Normal default; Invert Y toggle persisted via PlayerPrefs)
    ///   Right Stick X / Y   : Manual Roll (X) & Camera Zoom (Y); 360° Camera Orbit while Free-Looking or Rail-Aiming
    ///   RT / LT             : Basic Fire (Autocannon) / Secondary Fire (Hold & Release for 360 Rail Gun)
    ///   RB / LB             : Throttle Up / Throttle Down
    ///   A (South)           : Tactical Ability
    ///   X (West)            : Ultimate Ability
    ///   Y (North)           : Target Lock / Switch
    ///   B (East) or R3      : Hold 360° Free-Look
    ///   Start / Menu        : Toggle Pause Menu
    ///   Select / View       : Hold Leaderboard
    /// </summary>
    public static class AirCroftInput
    {
        private const string PrefInvertPitchY = "AirCroft.Input.InvertPitchY";
        private const float StickDeadzone = 0.14f;
        private const float SwitchStickThreshold = 0.22f;
        private const float TriggerThreshold = 0.25f;

        private static int _lastPolledFrame = -1;
        private static Vector2 _lastMousePos;
        private static bool _hasLastMousePos;
        private static bool _prevRtDown;
        private static bool _currRtDown;
        private static bool _prevLtDown;
        private static bool _currLtDown;
        private static bool _prefsLoaded;
        private static bool _invertPitchY;

        public static AirCroftInputMode ActiveMode { get; private set; } = AirCroftInputMode.KeyboardMouse;
        public static bool IsGamepadActive => ActiveMode == AirCroftInputMode.Gamepad && Gamepad.current != null;
        public static bool HasGamepadConnected => Gamepad.current != null;

        public static string ConnectedGamepadName =>
            Gamepad.current != null ? Gamepad.current.displayName : "NONE";

        public static bool InvertPitchY
        {
            get
            {
                EnsurePrefsLoaded();
                return _invertPitchY;
            }
            set
            {
                EnsurePrefsLoaded();
                if (_invertPitchY == value)
                    return;
                _invertPitchY = value;
                PlayerPrefs.SetInt(PrefInvertPitchY, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        private static void EnsurePrefsLoaded()
        {
            if (_prefsLoaded)
                return;
            _prefsLoaded = true;
            _invertPitchY = PlayerPrefs.GetInt(PrefInvertPitchY, 0) != 0;
        }

        /// <summary>
        /// Updates active device detection and analog trigger edge states once per frame.
        /// Safe to call from multiple MonoBehaviours in the same frame.
        /// </summary>
        public static void Poll()
        {
            if (_lastPolledFrame == Time.frameCount)
                return;
            _lastPolledFrame = Time.frameCount;
            EnsurePrefsLoaded();

            Gamepad gp = Gamepad.current;
            _prevRtDown = _currRtDown;
            _prevLtDown = _currLtDown;
            if (gp != null)
            {
                _currRtDown = gp.rightTrigger.ReadValue() >= TriggerThreshold;
                _currLtDown = gp.leftTrigger.ReadValue() >= TriggerThreshold;
            }
            else
            {
                _currRtDown = false;
                _currLtDown = false;
                ActiveMode = AirCroftInputMode.KeyboardMouse;
            }

            // Detect Gamepad activity
            bool gamepadActivity = false;
            if (gp != null)
            {
                if (_currRtDown || _currLtDown
                    || gp.leftStick.ReadValue().sqrMagnitude > SwitchStickThreshold * SwitchStickThreshold
                    || gp.rightStick.ReadValue().sqrMagnitude > SwitchStickThreshold * SwitchStickThreshold
                    || gp.buttonSouth.wasPressedThisFrame
                    || gp.buttonNorth.wasPressedThisFrame
                    || gp.buttonEast.wasPressedThisFrame
                    || gp.buttonWest.wasPressedThisFrame
                    || gp.leftShoulder.wasPressedThisFrame
                    || gp.rightShoulder.wasPressedThisFrame
                    || gp.startButton.wasPressedThisFrame
                    || gp.selectButton.wasPressedThisFrame
                    || gp.leftStickButton.wasPressedThisFrame
                    || gp.rightStickButton.wasPressedThisFrame
                    || gp.dpad.ReadValue().sqrMagnitude > 0.25f)
                {
                    gamepadActivity = true;
                }
            }

            // Detect Mouse/Keyboard activity
            bool kbMouseActivity = false;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
                kbMouseActivity = true;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                if (_hasLastMousePos && (mp - _lastMousePos).sqrMagnitude > 36f)
                    kbMouseActivity = true;
                _lastMousePos = mp;
                _hasLastMousePos = true;

                if (mouse.leftButton.wasPressedThisFrame
                    || mouse.rightButton.wasPressedThisFrame
                    || mouse.middleButton.wasPressedThisFrame
                    || Mathf.Abs(mouse.scroll.ReadValue().y) > 0.1f)
                {
                    kbMouseActivity = true;
                }
            }

            if (gamepadActivity)
                ActiveMode = AirCroftInputMode.Gamepad;
            else if (kbMouseActivity)
                ActiveMode = AirCroftInputMode.KeyboardMouse;
        }

        public static Vector2 ApplyRadialDeadzone(Vector2 raw, float deadzone = StickDeadzone, float responseLinearBlend = 0.45f)
        {
            float mag = raw.magnitude;
            if (mag <= deadzone)
                return Vector2.zero;

            float remapped = Mathf.Clamp01((mag - deadzone) / Mathf.Max(0.001f, 1f - deadzone));
            float curved = Mathf.Lerp(remapped * remapped, remapped, responseLinearBlend);
            return (raw / mag) * curved;
        }

        // --- Flight Axes ---

        public static Vector2 GetSteerStick()
        {
            Poll();
            Gamepad gp = Gamepad.current;
            if (gp == null)
                return Vector2.zero;
            return ApplyRadialDeadzone(gp.leftStick.ReadValue(), StickDeadzone, 0.45f);
        }

        public static Vector2 GetRightStick(float deadzone = StickDeadzone)
        {
            Poll();
            Gamepad gp = Gamepad.current;
            if (gp == null)
                return Vector2.zero;
            return ApplyRadialDeadzone(gp.rightStick.ReadValue(), deadzone, 0.55f);
        }

        public static float GetGamepadThrottleInput()
        {
            Poll();
            Gamepad gp = Gamepad.current;
            if (gp == null)
                return 0f;

            float throttle = 0f;
            if (gp.rightShoulder.isPressed) throttle += 1f;
            if (gp.leftShoulder.isPressed) throttle -= 1f;
            return throttle;
        }

        public static float GetGamepadRollInput(bool isFreeAiming)
        {
            if (isFreeAiming)
                return 0f;

            Vector2 right = GetRightStick(0.18f);
            return Mathf.Abs(right.x) > 0.05f ? right.x : 0f;
        }

        public static float GetGamepadZoomAxis(bool isFreeAiming)
        {
            if (isFreeAiming)
                return 0f;

            Vector2 right = GetRightStick(0.22f);
            return Mathf.Abs(right.y) > 0.05f ? right.y : 0f;
        }

        // --- Combat & Ability Buttons ---

        public static bool IsGamepadBasicFireHeld() { Poll(); return _currRtDown; }
        public static bool WasGamepadBasicFirePressed() { Poll(); return _currRtDown && !_prevRtDown; }

        public static bool IsGamepadSecondaryFireHeld() { Poll(); return _currLtDown; }
        public static bool WasGamepadSecondaryFirePressed() { Poll(); return _currLtDown && !_prevLtDown; }

        public static bool IsGamepadTacticalHeld() { Poll(); return Gamepad.current != null && Gamepad.current.buttonSouth.isPressed; }
        public static bool WasGamepadTacticalPressed() { Poll(); return Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame; }

        public static bool IsGamepadUltimateHeld() { Poll(); return Gamepad.current != null && Gamepad.current.buttonWest.isPressed; }
        public static bool WasGamepadUltimatePressed() { Poll(); return Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame; }

        public static bool WasGamepadTargetLockPressed() { Poll(); return Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame; }

        public static bool IsGamepadFreeLookHeld()
        {
            Poll();
            Gamepad gp = Gamepad.current;
            return gp != null && (gp.buttonEast.isPressed || gp.rightStickButton.isPressed);
        }

        public static bool WasGamepadPausePressed() { Poll(); return Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame; }
        public static bool IsGamepadLeaderboardHeld() { Poll(); return Gamepad.current != null && Gamepad.current.selectButton.isPressed; }

        // --- Dynamic UI Prompt Labels ---

        public static string GetBasicPrompt() => IsGamepadActive ? "RT" : "LMB";
        public static string GetSecondaryPrompt() => IsGamepadActive ? "LT" : "RMB";
        public static string GetTacticalPrompt() => IsGamepadActive ? "A" : "SPC";
        public static string GetUltimatePrompt() => IsGamepadActive ? "X" : "E";
        public static string GetLockPrompt() => IsGamepadActive ? "Y" : "MMB";
        public static string GetFreeLookPrompt() => IsGamepadActive ? "B/R3" : "C";
        public static string GetPausePrompt() => IsGamepadActive ? "START" : "ESC";
        public static string GetLeaderboardPrompt() => IsGamepadActive ? "VIEW" : "TAB";
    }
}
