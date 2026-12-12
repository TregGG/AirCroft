using System;
using UnityEngine;

namespace AirCroft.Audio
{
    public enum AirCroftAudioBus
    {
        Master = 0,
        Sfx = 1,
        Engines = 2,
        Ui = 3,
        Ambience = 4
    }

    public enum AirCroftSfxId
    {
        // Weapons & Impacts
        AutocannonShot = 0,
        RailgunFire = 1,
        MissileLaunchLight = 2,
        MissileLaunchHeavy = 3,
        WallSparkImpact = 4,
        MissileSwarmSalvo = 5,
        PhantomWingmanShot = 6,
        KamikazeIgnite = 7,

        // Explosions & EMP
        ExplosionSmall = 10,
        ExplosionLarge = 11,
        EmpNovaStorm = 12,
        ShockStunImpact = 13,

        // Signature Abilities
        CobraVortex = 20,
        PhaseBlinkWarp = 21,
        SpatialSwitchSwap = 22,
        TemporalAnchorSet = 23,
        TemporalRewind = 24,
        OverdriveSonicBoom = 25,
        StealthCloakEngage = 26,
        HoloDeploy = 27,
        CyberHackBreach = 28,
        PulseGeneric = 29,

        // Cockpit Radar / Combat UI
        UiHover = 40,
        UiClick = 41,
        UiMenuOpen = 42,
        UiMenuClose = 43,
        HitMarker = 44,
        KillConfirm = 45,
        TargetLockAcquire = 46,
        TargetInRangeChirp = 47,
        MissileWarningBeep = 48,
        LowHullWarningBeep = 49,

        // Seamless Loops
        LoopJetTurbine = 60,
        LoopJetAfterburner = 61,
        LoopCanopyWind = 62,
        LoopKamikazeHum = 63,
        LoopCyberAmbience = 64
    }

    /// <summary>
    /// Modular ScriptableObject audio bank for AirCroft.
    /// Any unassigned AudioClip slot automatically falls back to CyberpunkAudioSynth's 44.1 kHz
    /// procedural clip, allowing instant zero-dependency playback while letting designers swap
    /// in custom WAV/OGG clips per sound ID at any time.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultAudioBank", menuName = "AirCroft/Audio Bank")]
    public class AirCroftAudioBankSO : ScriptableObject
    {
        [Serializable]
        public struct ClipOverrideEntry
        {
            public AirCroftSfxId Id;
            public AudioClip Clip;
            [Range(0.05f, 2f)] public float VolumeScale;
            [Range(0f, 0.25f)] public float PitchJitter;
        }

        [Header("Default Mixer Bus Volumes (0-1)")]
        [Range(0f, 1f)] public float DefaultMasterVolume = 0.85f;
        [Range(0f, 1f)] public float DefaultSfxVolume = 0.90f;
        [Range(0f, 1f)] public float DefaultEnginesVolume = 0.72f;
        [Range(0f, 1f)] public float DefaultUiVolume = 0.80f;
        [Range(0f, 1f)] public float DefaultAmbienceVolume = 0.36f;

        [Header("Optional Custom AudioClip Overrides (Leave empty for procedural Cyberpunk synth)")]
        public ClipOverrideEntry[] Overrides = Array.Empty<ClipOverrideEntry>();

        public bool TryGetOverride(AirCroftSfxId id, out AudioClip clip, out float volumeScale, out float pitchJitter)
        {
            if (Overrides != null)
            {
                for (int i = 0; i < Overrides.Length; i++)
                {
                    if (Overrides[i].Id == id && Overrides[i].Clip != null)
                    {
                        clip = Overrides[i].Clip;
                        volumeScale = Overrides[i].VolumeScale > 0.01f ? Overrides[i].VolumeScale : 1f;
                        pitchJitter = Overrides[i].PitchJitter;
                        return true;
                    }
                }
            }

            clip = null;
            volumeScale = 1f;
            pitchJitter = 0.04f;
            return false;
        }
    }
}
