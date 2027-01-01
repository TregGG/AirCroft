using System;
using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Rendering;
using AirCroft.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace AirCroft.UI
{
    /// <summary>
    /// Interactive Play-Mode inspection controller for Assets/Scenes/PbrShowcase.unity.
    /// - Hold RMB + WASD/Q/E to free-fly around jets, material swatches, and skyscrapers (Shift boosts, Scroll adjusts speed).
    /// - Press 1 = Day, 2 = Sunset, 3 = Night to switch lighting, skybox, fog, and swap all City PBR materials live.
    /// - Press F1..F4 (or click top buttons) to jump straight to Jets, Material Swatches, Skyscrapers, or Bridges/Overview.
    /// </summary>
    public class PbrShowcaseController : MonoBehaviour
    {
        [Serializable]
        public struct ThemeMaterialSlot
        {
            public Renderer TargetRenderer;
            public int MaterialIndex;
            public Material DayMaterial;
            public Material SunsetMaterial;
            public Material NightMaterial;
        }

        [Serializable]
        public struct CameraBookmark
        {
            public string Label;
            public Vector3 Position;
            public Vector3 LookAt;
        }

        [Header("Scene Lights & Skyboxes")]
        [SerializeField] private Light _keyLight;
        [SerializeField] private Light _fillLight;
        [SerializeField] private Light _rimLight;
        [SerializeField] private Material _daySkybox;
        [SerializeField] private Material _sunsetSkybox;
        [SerializeField] private Material _nightSkybox;

        [Header("Baked Sky IBL Cubemaps (Phase 16A)")]
        [SerializeField] private Cubemap _dayReflectionCube;
        [SerializeField] private Cubemap _sunsetReflectionCube;
        [SerializeField] private Cubemap _nightReflectionCube;
        [SerializeField, Range(0f, 2f)] private float _dayReflectionIntensity = 1.15f;
        [SerializeField, Range(0f, 2f)] private float _sunsetReflectionIntensity = 1.25f;
        [SerializeField, Range(0f, 2f)] private float _nightReflectionIntensity = 1.55f;

        [Header("Per-Theme URP Volume Profiles (Phase 16B.2)")]
        [SerializeField] private Volume _globalVolume;
        [SerializeField] private VolumeProfile _dayVolumeProfile;
        [SerializeField] private VolumeProfile _sunsetVolumeProfile;
        [SerializeField] private VolumeProfile _nightVolumeProfile;

        [Header("Theme-Swappable City Renderers")]
        [SerializeField] private List<ThemeMaterialSlot> _themeSlots = new List<ThemeMaterialSlot>();

        [Header("Camera Bookmarks")]
        [SerializeField] private List<CameraBookmark> _bookmarks = new List<CameraBookmark>();

        [Header("Phase 16C Jet VFX Preview Rigs")]
        [SerializeField] private List<AircraftThrusterVfx> _jetVfxRigs = new List<AircraftThrusterVfx>();

        [Header("Free-Fly Settings")]
        [SerializeField] private float _flySpeed = 24f;
        [SerializeField] private float _boostMultiplier = 3.0f;
        [SerializeField] private float _lookSensitivity = 0.22f;

        private int _activeTheme = 0; // 0=Day, 1=Sunset, 2=Night
        private bool _iblEnabled = true;
        private int _thrustModeIndex = 1; // 0=Cruise, 1=Afterburner, 2=Kamikaze
        private bool _highGVortexEnabled = true;
        private float _yaw;
        private float _pitch;
        private Vector3 _baseCamPos;
        private Quaternion _baseCamRot = Quaternion.identity;
        private float _baseCamFov = 52f;
        private Camera _cam;
        private GUIStyle _btnStyle;
        private GUIStyle _btnActiveStyle;
        private GUIStyle _boxStyle;
        private GUIStyle _labelStyle;

        public void Configure(
            Light keyLight,
            Light fillLight,
            Light rimLight,
            Material daySky,
            Material sunsetSky,
            Material nightSky,
            List<ThemeMaterialSlot> themeSlots,
            List<CameraBookmark> bookmarks,
            Cubemap dayRefl = null,
            Cubemap sunsetRefl = null,
            Cubemap nightRefl = null,
            Volume globalVolume = null,
            VolumeProfile dayProfile = null,
            VolumeProfile sunsetProfile = null,
            VolumeProfile nightProfile = null,
            List<AircraftThrusterVfx> jetVfxRigs = null)
        {
            _keyLight = keyLight;
            _fillLight = fillLight;
            _rimLight = rimLight;
            _daySkybox = daySky;
            _sunsetSkybox = sunsetSky;
            _nightSkybox = nightSky;
            _dayReflectionCube = dayRefl;
            _sunsetReflectionCube = sunsetRefl;
            _nightReflectionCube = nightRefl;
            _globalVolume = globalVolume;
            _dayVolumeProfile = dayProfile;
            _sunsetVolumeProfile = sunsetProfile;
            _nightVolumeProfile = nightProfile;
            _themeSlots = themeSlots ?? new List<ThemeMaterialSlot>();
            _bookmarks = bookmarks ?? new List<CameraBookmark>();
            _jetVfxRigs = jetVfxRigs ?? new List<AircraftThrusterVfx>();
        }

        private void Start()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null)
                _baseCamFov = _cam.fieldOfView;
            _baseCamPos = transform.position;
            _baseCamRot = transform.rotation;
            Vector3 e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            ApplyTheme(0); // Start in bright Coastal Day so PBR normals & roughness are crystal-clear
            AirCroftGraphicsQuality.ApplyToActiveScene();
            ApplyJetVfxDemoState();
            if (_bookmarks.Count > 0)
                JumpToBookmark(0);
        }

        private void OnDisable()
        {
            AirCroftCameraFeel.ResetAll();
            AirCroftGraphicsQuality.ResetPostFxImpulses();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) ApplyTheme(0);
                if (kb.digit2Key.wasPressedThisFrame) ApplyTheme(1);
                if (kb.digit3Key.wasPressedThisFrame) ApplyTheme(2);
                if (kb.iKey.wasPressedThisFrame) { _iblEnabled = !_iblEnabled; ApplyTheme(_activeTheme); }
                if (kb.tKey.wasPressedThisFrame) { _thrustModeIndex = (_thrustModeIndex + 1) % 3; ApplyJetVfxDemoState(); }
                if (kb.vKey.wasPressedThisFrame) { _highGVortexEnabled = !_highGVortexEnabled; ApplyJetVfxDemoState(); }
                if (kb.kKey.wasPressedThisFrame) { TriggerShowcaseImpactTest(); }
                if (kb.gKey.wasPressedThisFrame) { AirCroftVolumetricFogFeature.RuntimeEnabled = !AirCroftVolumetricFogFeature.RuntimeEnabled; }
                if (kb.qKey.wasPressedThisFrame && (mouse == null || !mouse.rightButton.isPressed)) { AirCroftGraphicsQuality.CycleTier(); }

                if (kb.f1Key.wasPressedThisFrame && _bookmarks.Count > 0) JumpToBookmark(0);
                if (kb.f2Key.wasPressedThisFrame && _bookmarks.Count > 1) JumpToBookmark(1);
                if (kb.f3Key.wasPressedThisFrame && _bookmarks.Count > 2) JumpToBookmark(2);
                if (kb.f4Key.wasPressedThisFrame && _bookmarks.Count > 3) JumpToBookmark(3);
                if (kb.f5Key.wasPressedThisFrame && _bookmarks.Count > 4) JumpToBookmark(4);
                if (kb.f6Key.wasPressedThisFrame && _bookmarks.Count > 5) JumpToBookmark(5);
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _flySpeed = Mathf.Clamp(_flySpeed * (scroll > 0f ? 1.18f : 0.85f), 4f, 180f);

                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * _lookSensitivity;
                    _pitch = Mathf.Clamp(_pitch - delta.y * _lookSensitivity, -85f, 85f);
                    _baseCamRot = Quaternion.Euler(_pitch, _yaw, 0f);
                }
            }

            if (kb != null)
            {
                Vector3 fwd   = _baseCamRot * Vector3.forward;
                Vector3 right = _baseCamRot * Vector3.right;
                Vector3 move  = Vector3.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    move += fwd;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  move -= fwd;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  move -= right;
                if (kb.eKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed) move -= Vector3.up;

                if (move.sqrMagnitude > 0.001f)
                {
                    float mult = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? _boostMultiplier : 1f;
                    _baseCamPos += move.normalized * (_flySpeed * mult * Time.deltaTime);
                }
            }

            // Apply Phase 16D/16E Perlin-noise camera feel & chromatic impulse cleanly without drifting free-fly pose
            AirCroftGraphicsQuality.StepPostFxImpulse(Time.unscaledDeltaTime, paused: false);
            AirCroftCameraFeel.StepAndSample(
                Time.unscaledDeltaTime,
                paused: false,
                traumaDecayRate: 1.65f,
                shakeFrequency: 24f,
                maxShakeAnglesDeg: new Vector3(2.4f, 2.0f, 3.6f),
                maxShakeOffset: new Vector3(0.45f, 0.38f, 0.30f),
                out Vector3 shakePos,
                out Vector3 shakeEuler,
                out float fovDelta);

            transform.position = _baseCamPos + _baseCamRot * shakePos;
            transform.rotation = _baseCamRot * Quaternion.Euler(shakeEuler);
            if (_cam != null)
                _cam.fieldOfView = Mathf.Clamp(_baseCamFov + fovDelta, 24f, 92f);
        }

        private static void TriggerShowcaseImpactTest()
        {
            AirCroftCameraFeel.TriggerTier(CameraFeedbackTier.Large, customFovPunch: 6.5f, localKick: new Vector3(0.18f, -0.14f, -0.75f));
            AirCroftGraphicsQuality.TriggerChromaticImpulse(0.36f);
        }

        public void JumpToBookmark(int index)
        {
            if (index < 0 || index >= _bookmarks.Count)
                return;

            CameraBookmark b = _bookmarks[index];
            _baseCamPos = b.Position;
            _baseCamRot = Quaternion.LookRotation((b.LookAt - b.Position).normalized, Vector3.up);
            transform.position = _baseCamPos;
            transform.rotation = _baseCamRot;
            Vector3 e = _baseCamRot.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        public void ApplyTheme(int themeIndex)
        {
            _activeTheme = Mathf.Clamp(themeIndex, 0, 2);

            if (_activeTheme == 0)
            {
                // COASTAL NOON (DAY)
                RenderSettings.skybox = _daySkybox;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.56f, 0.72f, 0.92f);
                RenderSettings.ambientEquatorColor = new Color(0.52f, 0.58f, 0.66f);
                RenderSettings.ambientGroundColor = new Color(0.24f, 0.25f, 0.28f);
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.68f, 0.80f, 0.92f);
                RenderSettings.fogDensity = 0.0018f;

                SetLight(_keyLight, new Vector3(48f, -34f, 0f), new Color(1.0f, 0.97f, 0.90f), 2.15f);
                SetLight(_fillLight, new Vector3(26f, 145f, 0f), new Color(0.62f, 0.82f, 1.0f), 0.75f);
                SetLight(_rimLight, new Vector3(18f, -155f, 0f), new Color(1.0f, 0.92f, 0.82f), 0.45f);
            }
            else if (_activeTheme == 1)
            {
                // GOLDEN HOUR (SUNSET)
                RenderSettings.skybox = _sunsetSkybox;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.42f, 0.32f, 0.52f);
                RenderSettings.ambientEquatorColor = new Color(0.68f, 0.36f, 0.28f);
                RenderSettings.ambientGroundColor = new Color(0.18f, 0.12f, 0.16f);
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.64f, 0.34f, 0.34f);
                RenderSettings.fogDensity = 0.0022f;

                SetLight(_keyLight, new Vector3(18f, -52f, 0f), new Color(1.0f, 0.62f, 0.32f), 2.35f);
                SetLight(_fillLight, new Vector3(32f, 130f, 0f), new Color(0.48f, 0.42f, 0.78f), 0.85f);
                SetLight(_rimLight, new Vector3(14f, 165f, 0f), new Color(1.0f, 0.45f, 0.58f), 0.80f);
            }
            else
            {
                // NEON NIGHT
                RenderSettings.skybox = _nightSkybox;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.14f, 0.18f, 0.32f);
                RenderSettings.ambientEquatorColor = new Color(0.24f, 0.10f, 0.20f);
                RenderSettings.ambientGroundColor = new Color(0.06f, 0.05f, 0.09f);
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.07f, 0.05f, 0.12f);
                RenderSettings.fogDensity = 0.0026f;

                SetLight(_keyLight, new Vector3(38f, -35f, 0f), new Color(0.68f, 0.82f, 1.0f), 1.35f);
                SetLight(_fillLight, new Vector3(24f, 145f, 0f), new Color(0.24f, 0.92f, 1.0f), 1.05f);
                SetLight(_rimLight, new Vector3(18f, -140f, 0f), new Color(1.0f, 0.20f, 0.48f), 0.95f);
            }

            // Swap city architectural materials live so Night / Day / Sunset palettes can be judged side-by-side
            Dictionary<Renderer, Material[]> cache = new Dictionary<Renderer, Material[]>();
            for (int i = 0; i < _themeSlots.Count; i++)
            {
                ThemeMaterialSlot slot = _themeSlots[i];
                if (slot.TargetRenderer == null) continue;

                Material targetMat = _activeTheme == 0 ? slot.DayMaterial
                    : (_activeTheme == 1 ? slot.SunsetMaterial : slot.NightMaterial);
                if (targetMat == null) continue;

                if (!cache.TryGetValue(slot.TargetRenderer, out Material[] arr))
                {
                    arr = slot.TargetRenderer.sharedMaterials;
                    cache[slot.TargetRenderer] = arr;
                }
                if (slot.MaterialIndex >= 0 && slot.MaterialIndex < arr.Length)
                    arr[slot.MaterialIndex] = targetMat;
            }
            foreach (KeyValuePair<Renderer, Material[]> kvp in cache)
                kvp.Key.sharedMaterials = kvp.Value;

            // Phase 16A: Bind baked GGX-convolved HDR sky cubemap for crisp metallic/canopy/steel IBL reflections
            Cubemap targetCube = _activeTheme == 0 ? _dayReflectionCube
                : (_activeTheme == 1 ? _sunsetReflectionCube : _nightReflectionCube);
            float targetIntensity = _activeTheme == 0 ? _dayReflectionIntensity
                : (_activeTheme == 1 ? _sunsetReflectionIntensity : _nightReflectionIntensity);

            if (_iblEnabled && targetCube != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = targetCube;
                RenderSettings.reflectionIntensity = targetIntensity;
            }
            else
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                RenderSettings.customReflectionTexture = null;
                RenderSettings.reflectionIntensity = _iblEnabled ? targetIntensity : 0f;
            }

            if (_globalVolume != null)
            {
                VolumeProfile targetProfile = _activeTheme == 0 ? _dayVolumeProfile
                    : (_activeTheme == 1 ? _sunsetVolumeProfile : _nightVolumeProfile);
                if (targetProfile != null)
                {
                    _globalVolume.sharedProfile = targetProfile;
                    AirCroftGraphicsQuality.ResetPostFxImpulses();
                }
            }

            DynamicGI.UpdateEnvironment();
        }

        private static void SetLight(Light l, Vector3 euler, Color col, float intensity)
        {
            if (l == null) return;
            l.transform.rotation = Quaternion.Euler(euler);
            l.color = col;
            l.intensity = intensity;
        }

        private void ApplyJetVfxDemoState()
        {
            ThrusterVisualMode mode = _thrustModeIndex == 0
                ? ThrusterVisualMode.Cruise
                : (_thrustModeIndex == 1 ? ThrusterVisualMode.Afterburner : ThrusterVisualMode.Kamikaze);
            float throttle = _thrustModeIndex == 0 ? 0.65f : 1.0f;

            for (int i = 0; i < _jetVfxRigs.Count; i++)
            {
                if (_jetVfxRigs[i] != null)
                    _jetVfxRigs[i].SetDemoState(mode, throttle, damaged: false, showTemporalBeacon: false, Vector3.zero,
                        highGVortex: _highGVortexEnabled, windTunnelVortex: true);
            }
        }

        private void OnGUI()
        {
            EnsureStyles();

            GUILayout.BeginArea(new Rect(14f, 14f, 760f, 146f), _boxStyle);
            GUILayout.Label("AIRCROFT VISUAL SHOWCASE  |  RMB + WASD/QE FLY  •  SHIFT BOOST  •  SCROLL SPEED", _labelStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("[1] DAY", _activeTheme == 0 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(0);
            if (GUILayout.Button("[2] SUNSET", _activeTheme == 1 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(1);
            if (GUILayout.Button("[3] NIGHT", _activeTheme == 2 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(2);
            if (GUILayout.Button(_iblEnabled ? "[I] SKY IBL: ON" : "[I] SKY IBL: OFF", _iblEnabled ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f)))
            {
                _iblEnabled = !_iblEnabled;
                ApplyTheme(_activeTheme);
            }
            bool volOn = AirCroftVolumetricFogFeature.RuntimeEnabled;
            if (GUILayout.Button(volOn ? "[G] VOL FOG: ON" : "[G] VOL FOG: OFF", volOn ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f)))
            {
                AirCroftVolumetricFogFeature.RuntimeEnabled = !volOn;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            string thrustLabel = _thrustModeIndex == 0 ? "[T] THRUST: CRUISE" : (_thrustModeIndex == 1 ? "[T] THRUST: AFTERBURNER" : "[T] THRUST: KAMIKAZE");
            if (GUILayout.Button(thrustLabel, _thrustModeIndex > 0 ? _btnActiveStyle : _btnStyle, GUILayout.Height(24f)))
            {
                _thrustModeIndex = (_thrustModeIndex + 1) % 3;
                ApplyJetVfxDemoState();
            }
            if (GUILayout.Button(_highGVortexEnabled ? "[V] HIGH-G VORTEX: ON" : "[V] HIGH-G VORTEX: OFF", _highGVortexEnabled ? _btnActiveStyle : _btnStyle, GUILayout.Height(24f)))
            {
                _highGVortexEnabled = !_highGVortexEnabled;
                ApplyJetVfxDemoState();
            }
            if (GUILayout.Button("[K] TEST IMPACT SHAKE", _btnStyle, GUILayout.Height(24f)))
            {
                TriggerShowcaseImpactTest();
            }
            int shakePct = Mathf.RoundToInt(AirCroftCameraFeel.ShakeScale * 100f);
            if (GUILayout.Button($"SHAKE: {shakePct}%", shakePct > 0 ? _btnActiveStyle : _btnStyle, GUILayout.Height(24f)))
            {
                AirCroftCameraFeel.ShakeScale = shakePct >= 90 ? 0.5f : (shakePct >= 40 ? 0f : 1f);
            }
            if (GUILayout.Button($"QUALITY: {AirCroftGraphicsQuality.CurrentLabel}", _btnStyle, GUILayout.Height(24f)))
            {
                AirCroftGraphicsQuality.CycleTier();
            }
            GUILayout.EndHorizontal();

            if (_bookmarks.Count > 0)
            {
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                for (int i = 0; i < _bookmarks.Count; i++)
                {
                    if (GUILayout.Button($"[F{i + 1}] {_bookmarks[i].Label}", _btnStyle, GUILayout.Height(24f)))
                        JumpToBookmark(i);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        private void EnsureStyles()
        {
            if (_boxStyle != null) return;
            _boxStyle = new GUIStyle(GUI.skin.box);
            _boxStyle.padding = new RectOffset(10, 10, 8, 8);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 11;
            _labelStyle.fontStyle = FontStyle.Bold;
            _labelStyle.normal.textColor = new Color(0.95f, 0.96f, 0.98f);

            _btnStyle = new GUIStyle(GUI.skin.button);
            _btnStyle.fontSize = 11;
            _btnStyle.fontStyle = FontStyle.Bold;

            _btnActiveStyle = new GUIStyle(_btnStyle);
            _btnActiveStyle.normal.textColor = new Color(0.99f, 0.93f, 0.04f);
        }
    }
}
