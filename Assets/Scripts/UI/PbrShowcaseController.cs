using System;
using System.Collections.Generic;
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

        [Header("Theme-Swappable City Renderers")]
        [SerializeField] private List<ThemeMaterialSlot> _themeSlots = new List<ThemeMaterialSlot>();

        [Header("Camera Bookmarks")]
        [SerializeField] private List<CameraBookmark> _bookmarks = new List<CameraBookmark>();

        [Header("Free-Fly Settings")]
        [SerializeField] private float _flySpeed = 24f;
        [SerializeField] private float _boostMultiplier = 3.0f;
        [SerializeField] private float _lookSensitivity = 0.22f;

        private int _activeTheme = 0; // 0=Day, 1=Sunset, 2=Night
        private float _yaw;
        private float _pitch;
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
            List<CameraBookmark> bookmarks)
        {
            _keyLight = keyLight;
            _fillLight = fillLight;
            _rimLight = rimLight;
            _daySkybox = daySky;
            _sunsetSkybox = sunsetSky;
            _nightSkybox = nightSky;
            _themeSlots = themeSlots ?? new List<ThemeMaterialSlot>();
            _bookmarks = bookmarks ?? new List<CameraBookmark>();
        }

        private void Start()
        {
            Vector3 e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            ApplyTheme(0); // Start in bright Coastal Day so PBR normals & roughness are crystal-clear
            if (_bookmarks.Count > 0)
                JumpToBookmark(0);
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

                if (kb.f1Key.wasPressedThisFrame && _bookmarks.Count > 0) JumpToBookmark(0);
                if (kb.f2Key.wasPressedThisFrame && _bookmarks.Count > 1) JumpToBookmark(1);
                if (kb.f3Key.wasPressedThisFrame && _bookmarks.Count > 2) JumpToBookmark(2);
                if (kb.f4Key.wasPressedThisFrame && _bookmarks.Count > 3) JumpToBookmark(3);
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
                    transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }
            }

            if (kb != null)
            {
                Vector3 move = Vector3.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    move += transform.forward;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  move -= transform.forward;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += transform.right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  move -= transform.right;
                if (kb.eKey.isPressed) move += Vector3.up;
                if (kb.qKey.isPressed) move -= Vector3.up;

                if (move.sqrMagnitude > 0.001f)
                {
                    float mult = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? _boostMultiplier : 1f;
                    transform.position += move.normalized * (_flySpeed * mult * Time.deltaTime);
                }
            }
        }

        public void JumpToBookmark(int index)
        {
            if (index < 0 || index >= _bookmarks.Count)
                return;

            CameraBookmark b = _bookmarks[index];
            transform.position = b.Position;
            transform.LookAt(b.LookAt);
            Vector3 e = transform.eulerAngles;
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

            DynamicGI.UpdateEnvironment();
        }

        private static void SetLight(Light l, Vector3 euler, Color col, float intensity)
        {
            if (l == null) return;
            l.transform.rotation = Quaternion.Euler(euler);
            l.color = col;
            l.intensity = intensity;
        }

        private void OnGUI()
        {
            EnsureStyles();

            GUILayout.BeginArea(new Rect(14f, 14f, 560f, 118f), _boxStyle);
            GUILayout.Label("AIRCROFT PBR INSPECTION GALLERY  |  RMB + WASD/QE FLY  •  SHIFT BOOST  •  SCROLL SPEED", _labelStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("[1] DAY", _activeTheme == 0 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(0);
            if (GUILayout.Button("[2] SUNSET", _activeTheme == 1 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(1);
            if (GUILayout.Button("[3] NIGHT", _activeTheme == 2 ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f))) ApplyTheme(2);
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
