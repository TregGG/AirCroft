using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirCroft.Audio
{
    /// <summary>
    /// Decoupled, auto-bootstrapped Cyberpunk Audio Manager for AirCroft.
    /// Manages a pooled 3D spatial voice bank, 2D UI/radar voice, seamless Victoria Bay
    /// dark-synth ambient bed, ScriptableObject AudioClip overrides, procedural synth caching,
    /// and 5 PlayerPrefs-persisted volume buses (Master, SFX, Engines, UI, Ambience).
    /// </summary>
    public class AirCroftAudioManager : MonoBehaviour
    {
        private const string AudioBankResourcePath = "Audio/DefaultAudioBank";
        private const string PrefPrefix = "AirCroft_Vol_";
        private const string PrefMuted = "AirCroft_Audio_Muted";
        private const int SpatialPoolSize = 28;

        public static AirCroftAudioManager Instance { get; private set; }
        public static event Action VolumesChanged;

        private AirCroftAudioBankSO _bank;
        private readonly Dictionary<AirCroftSfxId, AudioClip> _clipCache = new Dictionary<AirCroftSfxId, AudioClip>(40);
        private readonly Dictionary<AirCroftSfxId, float> _lastPlayedTime = new Dictionary<AirCroftSfxId, float>(32);

        private AudioSource[] _spatialPool;
        private int _nextPoolIdx;
        private AudioSource _uiSource;
        private AudioSource _ambienceSource;

        private readonly float[] _busVolumes = { 0.85f, 0.90f, 0.72f, 0.80f, 0.36f };
        private bool _muted;
        private float _ambienceFade01;

        public bool IsMuted => _muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapOnLoad()
        {
            EnsureInstance();
        }

        public static AirCroftAudioManager EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            AirCroftAudioManager existing = FindFirstObjectByType<AirCroftAudioManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            GameObject go = new GameObject("AirCroftAudioManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<AirCroftAudioManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            _bank = Resources.Load<AirCroftAudioBankSO>(AudioBankResourcePath);
            LoadSavedVolumes();
            BuildAudioSources();
            if (GetComponent<CockpitRadarAudio>() == null)
                gameObject.AddComponent<CockpitRadarAudio>();
            EnsureSceneAudioListener();
            SceneManager.sceneLoaded += OnSceneLoaded;
            StartAmbienceBed();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this)
                Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureSceneAudioListener();
        }

        private static void EnsureSceneAudioListener()
        {
            if (FindFirstObjectByType<AudioListener>() != null)
                return;

            Camera cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (cam != null)
                cam.gameObject.AddComponent<AudioListener>();
        }

        private void Update()
        {
            if (_ambienceSource != null)
            {
                _ambienceFade01 = Mathf.MoveTowards(_ambienceFade01, 1f, Time.unscaledDeltaTime * 0.65f);
                float targetVol = GetEffectiveBusVolume(AirCroftAudioBus.Ambience) * 0.24f * _ambienceFade01;
                _ambienceSource.volume = targetVol;
                if (targetVol > 0.001f && !_ambienceSource.isPlaying && _ambienceSource.clip != null)
                    _ambienceSource.Play();
                else if (targetVol <= 0.0005f && _ambienceSource.isPlaying)
                    _ambienceSource.Pause();
            }
        }

        private void BuildAudioSources()
        {
            _spatialPool = new AudioSource[SpatialPoolSize];
            for (int i = 0; i < SpatialPoolSize; i++)
            {
                GameObject voiceGo = new GameObject($"SpatialVoice_{i:00}");
                voiceGo.transform.SetParent(transform, false);
                AudioSource src = voiceGo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.dopplerLevel = 0.22f;
                src.minDistance = 24f;
                src.maxDistance = 850f;
                src.priority = 128;
                _spatialPool[i] = src;
            }

            GameObject uiGo = new GameObject("UiRadarVoice");
            uiGo.transform.SetParent(transform, false);
            _uiSource = uiGo.AddComponent<AudioSource>();
            _uiSource.playOnAwake = false;
            _uiSource.loop = false;
            _uiSource.spatialBlend = 0f;
            _uiSource.priority = 64;

            GameObject ambGo = new GameObject("CyberAmbienceBed");
            ambGo.transform.SetParent(transform, false);
            _ambienceSource = ambGo.AddComponent<AudioSource>();
            _ambienceSource.playOnAwake = false;
            _ambienceSource.loop = true;
            _ambienceSource.spatialBlend = 0f;
            _ambienceSource.priority = 220;
            _ambienceSource.volume = 0f;
        }

        private void StartAmbienceBed()
        {
            if (_ambienceSource == null)
                return;

            AudioClip amb = GetClip(AirCroftSfxId.LoopCyberAmbience);
            if (amb != null)
            {
                _ambienceSource.clip = amb;
                _ambienceFade01 = 0f;
                if (GetEffectiveBusVolume(AirCroftAudioBus.Ambience) > 0.001f)
                    _ambienceSource.Play();
            }
        }

        // =========================================================================
        // CLIP RESOLUTION & CACHING
        // =========================================================================
        public AudioClip GetClip(AirCroftSfxId id)
        {
            return GetClipWithMeta(id, out _, out _);
        }

        public AudioClip GetClipWithMeta(AirCroftSfxId id, out float bankVolScale, out float bankPitchJitter)
        {
            bankVolScale = 1f;
            bankPitchJitter = DefaultPitchJitter(id);

            if (_bank != null && _bank.TryGetOverride(id, out AudioClip overrideClip, out float ovVol, out float ovJitter))
            {
                bankVolScale = ovVol;
                bankPitchJitter = ovJitter;
                return overrideClip;
            }

            if (_clipCache.TryGetValue(id, out AudioClip cached) && cached != null)
                return cached;

            AudioClip synth = CyberpunkAudioSynth.Synthesize(id);
            if (synth != null)
                _clipCache[id] = synth;
            return synth;
        }

        // =========================================================================
        // PLAYBACK API (3D WORLD & 2D UI)
        // =========================================================================
        public static void PlayWorld(
            AirCroftSfxId id,
            Vector3 worldPos,
            float volume = 1f,
            float minDistance = 28f,
            float maxDistance = 900f,
            float basePitch = 1f,
            AirCroftAudioBus bus = AirCroftAudioBus.Sfx)
        {
            AirCroftAudioManager mgr = EnsureInstance();
            if (mgr == null)
                return;
            mgr.PlayWorldInternal(id, worldPos, volume, minDistance, maxDistance, basePitch, bus);
        }

        public static void PlayUi(AirCroftSfxId id, float volume = 1f, float pitch = 1f)
        {
            AirCroftAudioManager mgr = EnsureInstance();
            if (mgr == null)
                return;
            mgr.PlayUiInternal(id, volume, pitch);
        }

        private void PlayWorldInternal(
            AirCroftSfxId id,
            Vector3 worldPos,
            float volume,
            float minDistance,
            float maxDistance,
            float basePitch,
            AirCroftAudioBus bus)
        {
            float busVol = GetEffectiveBusVolume(bus);
            if (busVol <= 0.0005f || volume <= 0.0005f)
                return;

            float cooldown = GetAntiSpamCooldown(id);
            float now = Time.unscaledTime;
            if (cooldown > 0f && _lastPlayedTime.TryGetValue(id, out float prev) && (now - prev) < cooldown)
                return;
            _lastPlayedTime[id] = now;

            AudioClip clip = GetClipWithMeta(id, out float bankScale, out float jitter);
            if (clip == null)
                return;

            AudioSource src = AcquireSpatialVoice();
            if (src == null)
                return;

            src.transform.position = worldPos;
            src.clip = clip;
            src.minDistance = Mathf.Max(6f, minDistance);
            src.maxDistance = Mathf.Max(src.minDistance + 20f, maxDistance);
            src.pitch = Mathf.Clamp(basePitch + UnityEngine.Random.Range(-jitter, jitter), 0.55f, 1.85f);
            src.volume = Mathf.Clamp01(volume * bankScale * busVol);
            src.spatialBlend = 1f;
            src.Play();
        }

        private void PlayUiInternal(AirCroftSfxId id, float volume, float pitch)
        {
            float busVol = GetEffectiveBusVolume(AirCroftAudioBus.Ui);
            if (busVol <= 0.0005f || volume <= 0.0005f || _uiSource == null)
                return;

            float cooldown = GetAntiSpamCooldown(id);
            float now = Time.unscaledTime;
            if (cooldown > 0f && _lastPlayedTime.TryGetValue(id, out float prev) && (now - prev) < cooldown)
                return;
            _lastPlayedTime[id] = now;

            AudioClip clip = GetClipWithMeta(id, out float bankScale, out _);
            if (clip == null)
                return;

            _uiSource.pitch = Mathf.Clamp(pitch, 0.7f, 1.5f);
            _uiSource.PlayOneShot(clip, Mathf.Clamp01(volume * bankScale * busVol));
        }

        private AudioSource AcquireSpatialVoice()
        {
            if (_spatialPool == null || _spatialPool.Length == 0)
                return null;

            // Prefer an idle voice first so active long explosions aren't stolen prematurely.
            for (int i = 0; i < _spatialPool.Length; i++)
            {
                int idx = (_nextPoolIdx + i) % _spatialPool.Length;
                if (!_spatialPool[idx].isPlaying)
                {
                    _nextPoolIdx = (idx + 1) % _spatialPool.Length;
                    return _spatialPool[idx];
                }
            }

            AudioSource fallback = _spatialPool[_nextPoolIdx];
            _nextPoolIdx = (_nextPoolIdx + 1) % _spatialPool.Length;
            return fallback;
        }

        // =========================================================================
        // MIXER BUS VOLUMES (PERSISTED TO PLAYERPREFS)
        // =========================================================================
        public float GetBusVolume(AirCroftAudioBus bus)
        {
            int idx = (int)bus;
            return (idx >= 0 && idx < _busVolumes.Length) ? _busVolumes[idx] : 1f;
        }

        public float GetEffectiveBusVolume(AirCroftAudioBus bus)
        {
            if (_muted)
                return 0f;

            float master = _busVolumes[(int)AirCroftAudioBus.Master];
            if (bus == AirCroftAudioBus.Master)
                return master;

            return master * GetBusVolume(bus);
        }

        public void SetBusVolume(AirCroftAudioBus bus, float value)
        {
            int idx = (int)bus;
            if (idx < 0 || idx >= _busVolumes.Length)
                return;

            float clamped = Mathf.Clamp01(value);
            if (Mathf.Abs(_busVolumes[idx] - clamped) < 0.0005f)
                return;

            _busVolumes[idx] = clamped;
            PlayerPrefs.SetFloat(PrefPrefix + bus.ToString(), clamped);
            PlayerPrefs.Save();
            VolumesChanged?.Invoke();
        }

        public void SetMuted(bool muted)
        {
            if (_muted == muted)
                return;

            _muted = muted;
            PlayerPrefs.SetInt(PrefMuted, muted ? 1 : 0);
            PlayerPrefs.Save();
            VolumesChanged?.Invoke();
        }

        private void LoadSavedVolumes()
        {
            float defMaster   = _bank != null ? _bank.DefaultMasterVolume   : 0.85f;
            float defSfx      = _bank != null ? _bank.DefaultSfxVolume      : 0.90f;
            float defEngines  = _bank != null ? _bank.DefaultEnginesVolume  : 0.72f;
            float defUi       = _bank != null ? _bank.DefaultUiVolume       : 0.80f;
            float defAmbience = _bank != null ? _bank.DefaultAmbienceVolume : 0.36f;

            _busVolumes[(int)AirCroftAudioBus.Master]   = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Master", defMaster));
            _busVolumes[(int)AirCroftAudioBus.Sfx]      = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Sfx", defSfx));
            _busVolumes[(int)AirCroftAudioBus.Engines]  = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Engines", defEngines));
            _busVolumes[(int)AirCroftAudioBus.Ui]       = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Ui", defUi));
            _busVolumes[(int)AirCroftAudioBus.Ambience] = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Ambience", defAmbience));
            _muted = PlayerPrefs.GetInt(PrefMuted, 0) != 0;
        }

        private static float GetAntiSpamCooldown(AirCroftSfxId id)
        {
            switch (id)
            {
                case AirCroftSfxId.AutocannonShot:     return 0.032f;
                case AirCroftSfxId.PhantomWingmanShot: return 0.042f;
                case AirCroftSfxId.WallSparkImpact:    return 0.045f;
                case AirCroftSfxId.MissileLaunchLight: return 0.055f;
                case AirCroftSfxId.ExplosionSmall:     return 0.045f;
                case AirCroftSfxId.HitMarker:          return 0.045f;
                case AirCroftSfxId.UiHover:            return 0.040f;
                default:                               return 0.020f;
            }
        }

        private static float DefaultPitchJitter(AirCroftSfxId id)
        {
            switch (id)
            {
                case AirCroftSfxId.AutocannonShot:     return 0.07f;
                case AirCroftSfxId.WallSparkImpact:    return 0.12f;
                case AirCroftSfxId.ExplosionSmall:
                case AirCroftSfxId.ExplosionLarge:     return 0.08f;
                case AirCroftSfxId.MissileLaunchLight:
                case AirCroftSfxId.MissileLaunchHeavy: return 0.06f;
                case AirCroftSfxId.UiHover:
                case AirCroftSfxId.UiClick:
                case AirCroftSfxId.KillConfirm:
                case AirCroftSfxId.MissileWarningBeep: return 0.0f;
                default:                               return 0.04f;
            }
        }
    }
}
