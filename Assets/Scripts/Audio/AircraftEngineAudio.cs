using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Audio
{
    /// <summary>
    /// Decoupled multi-layer jet engine audio controller attached automatically to NetworkAircraft.
    /// Drives turbine core, afterburner roar, high-G canopy wind (local pilot), Kamikaze reactor hum,
    /// stealth acoustic dampening, and 3D Doppler flyby audio for enemy jets.
    /// </summary>
    public class AircraftEngineAudio : MonoBehaviour
    {
        private NetworkAircraft _aircraft;
        private NetworkAircraftHealth _health;

        private AudioSource _turbineSrc;
        private AudioSource _afterburnerSrc;
        private AudioSource _windSrc;
        private AudioSource _kamikazeSrc;

        private bool _sourcesReady;
        private float _smoothThrottle = 0.55f;
        private float _smoothSpeed01 = 0.45f;
        private float _smoothTurn01;
        private float _smoothAlive = 1f;
        private bool _configuredAsOwner;
        private bool _configuredOnce;

        private void Awake()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _health = GetComponent<NetworkAircraftHealth>();
        }

        private void Start()
        {
            EnsureSources();
        }

        private void EnsureSources()
        {
            if (_sourcesReady)
                return;

            AirCroftAudioManager mgr = AirCroftAudioManager.EnsureInstance();
            if (mgr == null)
                return;

            _turbineSrc     = CreateLoopSource("Engine_Turbine",     mgr.GetClip(AirCroftSfxId.LoopJetTurbine),     priority: 96);
            _afterburnerSrc = CreateLoopSource("Engine_Afterburner", mgr.GetClip(AirCroftSfxId.LoopJetAfterburner), priority: 100);
            _windSrc        = CreateLoopSource("Engine_CanopyWind",  mgr.GetClip(AirCroftSfxId.LoopCanopyWind),     priority: 120);
            _kamikazeSrc    = CreateLoopSource("Engine_KamikazeHum", mgr.GetClip(AirCroftSfxId.LoopKamikazeHum),    priority: 90);
            _sourcesReady = true;
        }

        private AudioSource CreateLoopSource(string childName, AudioClip clip, int priority)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.volume = 0f;
            src.priority = priority;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 26f;
            src.maxDistance = 680f;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0.72f;
            return src;
        }

        private void ApplySpatialProfile(bool isOwner)
        {
            if (_configuredOnce && _configuredAsOwner == isOwner)
                return;

            _configuredOnce = true;
            _configuredAsOwner = isOwner;

            float blend = isOwner ? 0.18f : 1.0f;
            float doppler = isOwner ? 0.0f : 0.78f;

            ConfigureSource(_turbineSrc, blend, doppler, isOwner ? 35f : 28f, isOwner ? 200f : 680f);
            ConfigureSource(_afterburnerSrc, blend, doppler, isOwner ? 35f : 34f, isOwner ? 200f : 780f);
            ConfigureSource(_windSrc, 0.0f, 0.0f, 30f, 150f);
            ConfigureSource(_kamikazeSrc, isOwner ? 0.15f : 1.0f, doppler, 40f, 920f);
        }

        private static void ConfigureSource(AudioSource src, float spatialBlend, float doppler, float minDist, float maxDist)
        {
            if (src == null) return;
            src.spatialBlend = spatialBlend;
            src.dopplerLevel = doppler;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
        }

        private void Update()
        {
            if (_aircraft == null || !_aircraft.IsSpawned)
            {
                SilenceAll();
                return;
            }

            if (!_sourcesReady)
                EnsureSources();
            if (!_sourcesReady)
                return;

            AirCroftAudioManager mgr = AirCroftAudioManager.Instance;
            float engineBus = mgr != null ? mgr.GetEffectiveBusVolume(AirCroftAudioBus.Engines) : 0.6f;

            bool isOwner = _aircraft.IsOwner;
            ApplySpatialProfile(isOwner);

            bool isAlive = _health == null || _health.IsAlive;
            bool hiddenEnemyStealth = _aircraft.IsStealthed && !isOwner;
            bool localStealth = _aircraft.IsStealthed && isOwner;
            bool kamikaze = _aircraft.IsKamikazeActive;

            float targetAlive = (isAlive && !hiddenEnemyStealth) ? 1f : 0f;
            float dt = Time.deltaTime;
            _smoothAlive = Mathf.MoveTowards(_smoothAlive, targetAlive, dt * (targetAlive > 0.5f ? 3.5f : 8.5f));

            if (engineBus <= 0.0005f || _smoothAlive <= 0.001f)
            {
                SilenceAll();
                return;
            }

            AircraftFlightState st = _aircraft.CurrentState;
            float minSpd = _aircraft.Stats != null ? _aircraft.Stats.MinSpeed : 28f;
            float maxSpd = _aircraft.Stats != null ? _aircraft.Stats.MaxSpeed : 115f;
            float rawSpeed01 = Mathf.Clamp01((st.Speed - minSpd) / Mathf.Max(1f, maxSpd - minSpd));
            bool boosting = st.Speed > maxSpd * 1.12f || kamikaze;
            float rawTurn01 = Mathf.Clamp01(st.AngularVelocity.magnitude / 75f);

            float lerpT = 1f - Mathf.Exp(-7.5f * dt);
            _smoothThrottle = Mathf.Lerp(_smoothThrottle, Mathf.Clamp01(st.Throttle), lerpT);
            _smoothSpeed01  = Mathf.Lerp(_smoothSpeed01, boosting ? 1.25f : rawSpeed01, lerpT);
            _smoothTurn01   = Mathf.Lerp(_smoothTurn01, rawTurn01, lerpT);

            float stealthScale = localStealth ? 0.42f : 1f;
            float ownerBalance = isOwner ? 1.0f : 0.82f;
            float masterGain = engineBus * _smoothAlive * stealthScale * ownerBalance;

            // 1. Twin-shaft turbine core
            float turbVol = Mathf.Lerp(0.14f, 0.30f, _smoothThrottle) * masterGain;
            float turbPitch = Mathf.Lerp(0.76f, 1.38f, Mathf.Clamp01(_smoothSpeed01)) + (boosting ? 0.16f : 0f) - (localStealth ? 0.14f : 0f);
            DriveLoop(_turbineSrc, turbVol, turbPitch);

            // 2. Deep afterburner rumble (kicks in above 60% throttle or during boost/overdrive/kamikaze)
            float abFactor = boosting ? 1.0f : Mathf.InverseLerp(0.58f, 1.0f, _smoothThrottle);
            float abVol = abFactor * (boosting ? 0.40f : 0.28f) * masterGain;
            float abPitch = Mathf.Lerp(0.86f, 1.26f, Mathf.Clamp01(_smoothSpeed01));
            DriveLoop(_afterburnerSrc, abVol, abPitch);

            // 3. Local high-G canopy slipstream wind
            float windVol = isOwner
                ? (Mathf.Lerp(0.03f, 0.15f, Mathf.Clamp01(_smoothSpeed01)) + _smoothTurn01 * 0.14f) * masterGain
                : 0f;
            float windPitch = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(_smoothSpeed01 * 0.7f + _smoothTurn01 * 0.45f));
            DriveLoop(_windSrc, windVol, windPitch);

            // 4. Kamikaze unstable plasma reactor hum
            float kamiVol = kamikaze ? (0.42f * engineBus * _smoothAlive) : 0f;
            float kamiPitch = 1.0f + Mathf.Clamp01(_smoothSpeed01 - 0.5f) * 0.25f;
            DriveLoop(_kamikazeSrc, kamiVol, kamiPitch);
        }

        private static void DriveLoop(AudioSource src, float targetVolume, float targetPitch)
        {
            if (src == null || src.clip == null)
                return;

            src.volume = Mathf.Clamp01(targetVolume);
            src.pitch = Mathf.Clamp(targetPitch, 0.5f, 2.0f);

            if (targetVolume > 0.002f)
            {
                if (!src.isPlaying)
                    src.Play();
            }
            else if (src.isPlaying)
            {
                src.Pause();
            }
        }

        private void SilenceAll()
        {
            PauseIfPlaying(_turbineSrc);
            PauseIfPlaying(_afterburnerSrc);
            PauseIfPlaying(_windSrc);
            PauseIfPlaying(_kamikazeSrc);
        }

        private static void PauseIfPlaying(AudioSource src)
        {
            if (src != null)
            {
                src.volume = 0f;
                if (src.isPlaying)
                    src.Pause();
            }
        }
    }
}
