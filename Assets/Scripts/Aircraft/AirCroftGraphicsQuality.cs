using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AirCroft.Aircraft
{
    public enum GraphicsQualityTier
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Phase 16E — Persisted LOW / MED / HIGH graphics quality preset controller +
    /// client-side Chromatic Aberration combat impulse driver (EMP, Phase Blink, heavy hull hits).
    /// 100% client-side, zero physics/FishNet coupling. Uses Volume.profile (runtime instance)
    /// so disk VolumeProfile assets are never dirtied during Play Mode.
    /// </summary>
    public static class AirCroftGraphicsQuality
    {
        private const string PrefQualityTier = "AirCroft.Graphics.QualityTier";

        private static bool _prefsLoaded;
        private static GraphicsQualityTier _tier = GraphicsQualityTier.High;

        private static float _chromaticImpulse;
        private static Volume _cachedGlobalVolume;
        private static ChromaticAberration _cachedChromatic;

        public static GraphicsQualityTier CurrentTier
        {
            get
            {
                EnsurePrefsLoaded();
                return _tier;
            }
            set
            {
                EnsurePrefsLoaded();
                if (_tier == value)
                    return;
                _tier = value;
                PlayerPrefs.SetInt(PrefQualityTier, (int)_tier);
                PlayerPrefs.Save();
                ApplyToActiveScene();
            }
        }

        public static float VfxDistanceScale
        {
            get
            {
                switch (CurrentTier)
                {
                    case GraphicsQualityTier.Low:    return 0.55f;
                    case GraphicsQualityTier.Medium: return 0.80f;
                    default:                         return 1.00f;
                }
            }
        }

        public static string CurrentLabel
        {
            get
            {
                switch (CurrentTier)
                {
                    case GraphicsQualityTier.Low:    return "LOW";
                    case GraphicsQualityTier.Medium: return "MED";
                    default:                         return "HIGH";
                }
            }
        }

        public static void CycleTier()
        {
            switch (CurrentTier)
            {
                case GraphicsQualityTier.High:   CurrentTier = GraphicsQualityTier.Medium; break;
                case GraphicsQualityTier.Medium: CurrentTier = GraphicsQualityTier.Low;    break;
                default:                         CurrentTier = GraphicsQualityTier.High;   break;
            }
        }

        private static void EnsurePrefsLoaded()
        {
            if (_prefsLoaded)
                return;
            _prefsLoaded = true;
            int raw = PlayerPrefs.GetInt(PrefQualityTier, (int)GraphicsQualityTier.High);
            _tier = (GraphicsQualityTier)Mathf.Clamp(raw, 0, 2);
        }

        public static void ApplyToActiveScene()
        {
            EnsurePrefsLoaded();

            // 1. Scale URP shadow distance & cascade count cleanly for 60-120 FPS budgets
            UniversalRenderPipelineAsset urpAsset = UniversalRenderPipeline.asset;
            if (urpAsset != null && Application.isPlaying)
            {
                switch (_tier)
                {
                    case GraphicsQualityTier.Low:
                        urpAsset.shadowDistance = 240f;
                        urpAsset.shadowCascadeCount = 2;
                        break;
                    case GraphicsQualityTier.Medium:
                        urpAsset.shadowDistance = 480f;
                        urpAsset.shadowCascadeCount = 3;
                        break;
                    default:
                        urpAsset.shadowDistance = 700f;
                        urpAsset.shadowCascadeCount = 4;
                        break;
                }
            }

            // 2. Configure Main Camera anti-banding dithering & anti-aliasing tier
            Camera cam = Camera.main;
            if (cam != null && cam.TryGetComponent(out UniversalAdditionalCameraData camData))
            {
                camData.dithering = true; // 0ms blue-noise 8-bit anti-banding in skies & fog!
                switch (_tier)
                {
                    case GraphicsQualityTier.Low:
                        camData.antialiasing = AntialiasingMode.None;
                        break;
                    case GraphicsQualityTier.Medium:
                        camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        break;
                    default:
                        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        camData.antialiasingQuality = AntialiasingQuality.High;
                        break;
                }
            }

            // 3. Expose quality level to shaders (e.g. cloud / detail budgets)
            Shader.SetGlobalFloat("_AirCroftQualityTier", (float)_tier);
        }

        public static void TriggerChromaticImpulse(float peakIntensity01)
        {
            if (peakIntensity01 <= 0.001f)
                return;
            // Respect accessibility: scale chromatic impulse down when player reduces camera shake
            float scale = Mathf.Lerp(0.25f, 1.0f, AirCroftCameraFeel.ShakeScale);
            _chromaticImpulse = Mathf.Clamp(Mathf.Max(_chromaticImpulse, peakIntensity01 * scale), 0f, 0.48f);
        }

        public static void ResetPostFxImpulses()
        {
            _chromaticImpulse = 0f;
            if (_cachedChromatic != null)
            {
                _cachedChromatic.intensity.overrideState = true;
                _cachedChromatic.intensity.value = 0f;
            }
            _cachedGlobalVolume = null;
            _cachedChromatic = null;
        }

        /// <summary>
        /// Decays runtime Chromatic Aberration impulse in real time (Time.unscaledDeltaTime)
        /// on the active Global Volume's instantiated profile (never dirties disk assets).
        /// </summary>
        public static void StepPostFxImpulse(float unscaledDeltaTime, bool paused)
        {
            if (!Application.isPlaying)
                return;

            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.05f);
            if (_chromaticImpulse > 0f)
                _chromaticImpulse = Mathf.Max(0f, _chromaticImpulse - dt * 1.45f);

            if (_cachedGlobalVolume == null)
            {
                Volume[] vols = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None);
                for (int i = 0; i < vols.Length; i++)
                {
                    if (vols[i] != null && vols[i].enabled && vols[i].isGlobal)
                    {
                        _cachedGlobalVolume = vols[i];
                        break;
                    }
                }
                _cachedChromatic = null;
            }

            if (_cachedGlobalVolume == null)
                return;

            // Only touch runtime Volume.profile when an impulse is active (or returning to 0)
            if (_cachedChromatic == null && _chromaticImpulse > 0.001f)
            {
                VolumeProfile runtimeProfile = _cachedGlobalVolume.profile;
                if (runtimeProfile != null)
                {
                    if (!runtimeProfile.TryGet(out _cachedChromatic))
                        _cachedChromatic = runtimeProfile.Add<ChromaticAberration>(true);
                }
            }

            if (_cachedChromatic != null)
            {
                _cachedChromatic.active = true;
                _cachedChromatic.intensity.overrideState = true;
                _cachedChromatic.intensity.value = paused ? 0f : _chromaticImpulse;
            }
        }
    }
}
