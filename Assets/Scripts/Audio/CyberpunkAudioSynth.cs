using System;
using UnityEngine;

namespace AirCroft.Audio
{
    /// <summary>
    /// Procedural 44.1 kHz PCM synthesizer for AirCroft's cyberpunk soundscape.
    /// Generates and normalizes layered weapons, explosions, EMP storms, signature abilities,
    /// Kiroshi UI/radar cues, seamless jet turbine loops, and a dark-synth city ambience bed.
    /// </summary>
    public static class CyberpunkAudioSynth
    {
        private const int SampleRate = 44100;
        private const float TwoPi = Mathf.PI * 2f;

        public static AudioClip Synthesize(AirCroftSfxId id)
        {
            switch (id)
            {
                case AirCroftSfxId.AutocannonShot:     return CreateClip("Synth_Autocannon", GenAutocannon());
                case AirCroftSfxId.RailgunFire:        return CreateClip("Synth_Railgun", GenRailgun());
                case AirCroftSfxId.MissileLaunchLight: return CreateClip("Synth_MissileLight", GenMissileLaunch(heavy: false));
                case AirCroftSfxId.MissileLaunchHeavy: return CreateClip("Synth_MissileHeavy", GenMissileLaunch(heavy: true));
                case AirCroftSfxId.WallSparkImpact:    return CreateClip("Synth_WallSpark", GenWallSpark());
                case AirCroftSfxId.MissileSwarmSalvo:  return CreateClip("Synth_MissileSwarm", GenMissileSwarmSalvo());
                case AirCroftSfxId.PhantomWingmanShot: return CreateClip("Synth_PhantomShot", GenPhantomShot());
                case AirCroftSfxId.KamikazeIgnite:     return CreateClip("Synth_KamikazeIgnite", GenKamikazeIgnite());

                case AirCroftSfxId.ExplosionSmall:     return CreateClip("Synth_ExplosionSmall", GenExplosion(large: false));
                case AirCroftSfxId.ExplosionLarge:     return CreateClip("Synth_ExplosionLarge", GenExplosion(large: true));
                case AirCroftSfxId.EmpNovaStorm:       return CreateClip("Synth_EmpNova", GenEmpStorm(fullNova: true));
                case AirCroftSfxId.ShockStunImpact:    return CreateClip("Synth_ShockStun", GenEmpStorm(fullNova: false));

                case AirCroftSfxId.CobraVortex:        return CreateClip("Synth_CobraVortex", GenCobraVortex());
                case AirCroftSfxId.PhaseBlinkWarp:     return CreateClip("Synth_PhaseBlink", GenPhaseBlink());
                case AirCroftSfxId.SpatialSwitchSwap:  return CreateClip("Synth_SpatialSwitch", GenSpatialSwitch());
                case AirCroftSfxId.TemporalAnchorSet:  return CreateClip("Synth_TemporalAnchor", GenTemporalAnchor());
                case AirCroftSfxId.TemporalRewind:     return CreateClip("Synth_TemporalRewind", GenTemporalRewind());
                case AirCroftSfxId.OverdriveSonicBoom: return CreateClip("Synth_OverdriveBoom", GenOverdriveBoom());
                case AirCroftSfxId.StealthCloakEngage: return CreateClip("Synth_StealthCloak", GenStealthCloak());
                case AirCroftSfxId.HoloDeploy:         return CreateClip("Synth_HoloDeploy", GenHoloDeploy());
                case AirCroftSfxId.CyberHackBreach:    return CreateClip("Synth_CyberHack", GenCyberHack());
                case AirCroftSfxId.PulseGeneric:       return CreateClip("Synth_Pulse", GenGenericPulse());

                case AirCroftSfxId.UiHover:            return CreateClip("Synth_UiHover", GenUiTone(1180f, 1340f, 0.045f, 0.35f));
                case AirCroftSfxId.UiClick:            return CreateClip("Synth_UiClick", GenUiClick());
                case AirCroftSfxId.UiMenuOpen:         return CreateClip("Synth_UiMenuOpen", GenUiSweep(360f, 920f, 0.16f));
                case AirCroftSfxId.UiMenuClose:        return CreateClip("Synth_UiMenuClose", GenUiSweep(780f, 290f, 0.14f));
                case AirCroftSfxId.HitMarker:          return CreateClip("Synth_HitMarker", GenHitMarker());
                case AirCroftSfxId.KillConfirm:        return CreateClip("Synth_KillConfirm", GenKillConfirm());
                case AirCroftSfxId.TargetLockAcquire:  return CreateClip("Synth_LockAcquire", GenTargetLock());
                case AirCroftSfxId.TargetInRangeChirp: return CreateClip("Synth_InRangeChirp", GenUiTone(1560f, 2080f, 0.075f, 0.55f));
                case AirCroftSfxId.MissileWarningBeep: return CreateClip("Synth_RwrWarning", GenMissileWarningBeep());
                case AirCroftSfxId.LowHullWarningBeep: return CreateClip("Synth_LowHullWarn", GenLowHullBeep());

                case AirCroftSfxId.LoopJetTurbine:     return CreateClip("Synth_LoopTurbine", GenLoopJetTurbine());
                case AirCroftSfxId.LoopJetAfterburner: return CreateClip("Synth_LoopAfterburner", GenLoopAfterburner());
                case AirCroftSfxId.LoopCanopyWind:     return CreateClip("Synth_LoopCanopyWind", GenLoopCanopyWind());
                case AirCroftSfxId.LoopKamikazeHum:    return CreateClip("Synth_LoopKamikaze", GenLoopKamikazeHum());
                case AirCroftSfxId.LoopCyberAmbience:  return CreateClip("Synth_LoopAmbience", GenLoopCyberAmbience());
                default:                               return CreateClip("Synth_Fallback", GenGenericPulse());
            }
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            NormalizeAndSoftClip(samples, 0.92f);
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // =========================================================================
        // 1. WEAPONS & IMPACTS
        // =========================================================================
        private static float[] GenAutocannon()
        {
            int n = Samples(0.14f);
            float[] buf = new float[n];
            uint rng = 0x1A2B3C4Du;
            float lp = 0f, hpPrev = 0f, phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = ExpEnv(t, 0.002f, 0.038f);
                float freq = Mathf.Lerp(175f, 52f, Mathf.Clamp01(t / 0.055f));
                phase += TwoPi * freq / SampleRate;
                float punch = Mathf.Sin(phase) * ExpEnv(t, 0.001f, 0.032f) * 1.15f;

                float white = NextNoise(ref rng);
                lp += 0.28f * (white - lp);
                float crack = (white - hpPrev) * ExpEnv(t, 0.0005f, 0.012f) * 0.72f;
                hpPrev = white;

                float body = lp * env * 0.85f;
                float boltClick = Mathf.Sin(TwoPi * 2150f * t) * ExpEnv(t, 0.0008f, 0.007f) * 0.35f;
                buf[i] = SoftSat((punch + body + crack + boltClick) * 1.35f);
            }
            return buf;
        }

        private static float[] GenRailgun()
        {
            int n = Samples(0.92f);
            float[] buf = new float[n];
            uint rng = 0x77119933u;
            float subPhase = 0f, plasmaPhase = 0f, lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Sub-bass electromagnetic rail slam
                float subFreq = 135f * Mathf.Exp(-t * 6.5f) + 28f;
                subPhase += TwoPi * subFreq / SampleRate;
                float sub = Mathf.Sin(subPhase) * ExpEnv(t, 0.002f, 0.24f) * 1.3f;

                // Hyper-velocity supersonic crack
                float white = NextNoise(ref rng);
                lp += 0.16f * (white - lp);
                float crack = white * ExpEnv(t, 0.0008f, 0.025f) * 1.1f;
                float airRip = (white - lp) * ExpEnv(t, 0.004f, 0.16f) * 0.65f;

                // Resonant cyberpunk plasma whine tail
                float pFreq = 1650f * Mathf.Exp(-t * 3.8f) + 210f;
                plasmaPhase += TwoPi * pFreq / SampleRate;
                float fm = Mathf.Sin(plasmaPhase + 2.4f * Mathf.Sin(TwoPi * 310f * t) * Mathf.Exp(-t * 3f));
                float plasma = fm * ExpEnv(t, 0.006f, 0.28f) * 0.55f;

                buf[i] = SoftSat((sub + crack + airRip + plasma) * 1.15f);
            }
            return buf;
        }

        private static float[] GenMissileLaunch(bool heavy)
        {
            float dur = heavy ? 0.82f : 0.58f;
            int n = Samples(dur);
            float[] buf = new float[n];
            uint rng = heavy ? 0x9933CC11u : 0x4488BB22u;
            float lpLow = 0f, lpMid = 0f, popPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);

                // Ignition rail pop
                float popFreq = (heavy ? 120f : 165f) * Mathf.Exp(-t * 14f) + 42f;
                popPhase += TwoPi * popFreq / SampleRate;
                float pop = Mathf.Sin(popPhase) * ExpEnv(t, 0.002f, heavy ? 0.075f : 0.048f) * (heavy ? 1.1f : 0.85f);

                // Sweeping rocket exhaust roar (bandpass-like difference of two LPFs)
                float cutHigh = Mathf.Lerp(heavy ? 0.22f : 0.32f, 0.06f, Mathf.Clamp01(t / dur));
                float cutLow = heavy ? 0.025f : 0.04f;
                lpMid += cutHigh * (white - lpMid);
                lpLow += cutLow * (white - lpLow);
                float exhaust = (lpMid - lpLow * 0.45f) * ExpEnv(t, 0.015f, dur * 0.36f) * 1.6f;
                float rumble = lpLow * ExpEnv(t, 0.01f, dur * 0.42f) * (heavy ? 1.45f : 0.9f);

                buf[i] = SoftSat(pop + exhaust + rumble);
            }
            return buf;
        }

        private static float[] GenWallSpark()
        {
            int n = Samples(0.15f);
            float[] buf = new float[n];
            uint rng = 0x55AA1122u;
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(3200f, 1180f, Mathf.Clamp01(t / 0.09f));
                phase += TwoPi * freq / SampleRate;
                float ping = Mathf.Sin(phase) * ExpEnv(t, 0.001f, 0.032f) * 0.65f;
                float spark = NextNoise(ref rng) * ExpEnv(t, 0.0005f, 0.018f) * 0.55f;
                buf[i] = SoftSat(ping + spark);
            }
            return buf;
        }

        private static float[] GenMissileSwarmSalvo()
        {
            // Rapid Ace-Combat style 5-missile staggered ripple whoosh!
            int n = Samples(0.95f);
            float[] buf = new float[n];
            uint rng = 0x54A20123u;
            float lpMid = 0f, lpLow = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);
                lpMid += 0.24f * (white - lpMid);
                lpLow += 0.035f * (white - lpLow);

                float sig = 0f;
                for (int m = 0; m < 5; m++)
                {
                    float mt = t - m * 0.075f;
                    if (mt < 0f) continue;
                    float pop = Mathf.Sin(TwoPi * (155f + m * 14f) * mt) * ExpEnv(mt, 0.002f, 0.042f) * 0.55f;
                    float hiss = (lpMid - lpLow * 0.4f) * ExpEnv(mt, 0.01f, 0.16f) * 0.72f;
                    sig += pop + hiss;
                }
                buf[i] = SoftSat(sig * 1.15f);
            }
            return buf;
        }

        private static float[] GenPhantomShot()
        {
            // Sleek high-tech crimson/violet phantom plasma burst distinct from pilot autocannon
            int n = Samples(0.14f);
            float[] buf = new float[n];
            uint rng = 0xFA070011u;
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(920f, 240f, Mathf.Clamp01(t / 0.075f));
                phase += TwoPi * freq / SampleRate;
                float laser = (Mathf.Sin(phase) + 0.45f * Mathf.Sin(phase * 2.05f)) * ExpEnv(t, 0.001f, 0.038f) * 0.85f;
                float snap = NextNoise(ref rng) * ExpEnv(t, 0.0006f, 0.012f) * 0.45f;
                buf[i] = SoftSat((laser + snap) * 1.25f);
            }
            return buf;
        }

        private static float[] GenKamikazeIgnite()
        {
            // Massive living-missile ignition slam + rising unstable overdrive turbine roar
            int n = Samples(1.05f);
            float[] buf = new float[n];
            uint rng = 0xCA41CA2Eu;
            float subP = 0f, riseP = 0f, lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float subF = 140f * Mathf.Exp(-t * 5.2f) + 34f;
                subP += TwoPi * subF / SampleRate;
                float slam = Mathf.Sin(subP) * ExpEnv(t, 0.003f, 0.28f) * 1.35f;

                float riseF = Mathf.Lerp(180f, 960f, Mathf.Clamp01(t / 0.85f));
                riseP += TwoPi * riseF / SampleRate;
                float pulse = 0.72f + 0.28f * Mathf.Sin(TwoPi * 16f * t);
                float scream = (Mathf.Sin(riseP) + 0.45f * Mathf.Sin(riseP * 1.5f)) * pulse * ExpEnv(t, 0.04f, 0.42f) * 0.65f;

                float white = NextNoise(ref rng);
                lp += 0.14f * (white - lp);
                float flame = lp * ExpEnv(t, 0.01f, 0.36f) * 1.15f;

                buf[i] = SoftSat((slam + scream + flame) * 1.1f);
            }
            return buf;
        }

        // =========================================================================
        // 2. EXPLOSIONS & EMP
        // =========================================================================
        private static float[] GenExplosion(bool large)
        {
            float dur = large ? 1.68f : 1.05f;
            int n = Samples(dur);
            float[] buf = new float[n];
            uint rng = large ? 0xDEAD1337u : 0xCAFE2077u;
            float lpSub = 0f, lpMid = 0f, subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);

                // Chest-punching sub shockwave
                float subFreq = (large ? 88f : 112f) * Mathf.Exp(-t * (large ? 4.2f : 6.0f)) + 21f;
                subPhase += TwoPi * subFreq / SampleRate;
                float sub = Mathf.Sin(subPhase) * ExpEnv(t, 0.003f, large ? 0.34f : 0.19f) * 1.45f;

                // Initial white-hot flash crack
                float crack = white * ExpEnv(t, 0.001f, 0.03f) * 0.95f;

                // Rolling multi-band fire & debris roar
                float midCut = Mathf.Lerp(0.18f, 0.025f, Mathf.Clamp01(t / dur));
                lpMid += midCut * (white - lpMid);
                lpSub += 0.016f * (white - lpSub);

                float roarEnv = ExpEnv(t, 0.014f, large ? 0.52f : 0.28f);
                // Subtle crackling debris pops during tail
                float debris = (Mathf.Abs(white) > 0.965f ? white * 0.65f : 0f) * ExpEnv(t, 0.04f, large ? 0.45f : 0.25f);

                float sig = sub + crack + lpMid * roarEnv * 1.45f + lpSub * roarEnv * 2.1f + debris;
                buf[i] = SoftSat(sig * 1.15f);
            }
            return buf;
        }

        private static float[] GenEmpStorm(bool fullNova)
        {
            float dur = fullNova ? 1.42f : 0.56f;
            int n = Samples(dur);
            float[] buf = new float[n];
            uint rng = fullNova ? 0x00E1EC77u : 0x1234E1ECu;
            float subPhase = 0f, carrierPhase = 0f, lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);

                // Iconic EMP bass-drop
                float dropFreq = (fullNova ? 190f : 260f) * Mathf.Exp(-t * (fullNova ? 4.6f : 9.5f)) + 26f;
                subPhase += TwoPi * dropFreq / SampleRate;
                float bassDrop = Mathf.Sin(subPhase) * ExpEnv(t, 0.003f, fullNova ? 0.38f : 0.14f) * (fullNova ? 1.35f : 0.9f);

                // High-voltage FM electric lightning arcs
                float modFreq = fullNova ? (62f + 180f * Mathf.Sin(TwoPi * 11f * t)) : 120f;
                float carFreq = Mathf.Lerp(fullNova ? 1450f : 2200f, 320f, Mathf.Clamp01(t / dur));
                carrierPhase += TwoPi * carFreq / SampleRate;
                float zap = Mathf.Sin(carrierPhase + 3.6f * Mathf.Sin(TwoPi * modFreq * t));

                // Choppy arc-discharge gating
                float stutter = 0.55f + 0.45f * Mathf.Sign(Mathf.Sin(TwoPi * (fullNova ? 26f : 44f) * t + Mathf.Sin(TwoPi * 7f * t) * 2f));
                float arcEnv = ExpEnv(t, 0.004f, fullNova ? 0.42f : 0.18f);

                lp += 0.22f * (white - lp);
                float staticCrackle = (white - lp) * stutter * arcEnv * 0.72f;

                buf[i] = SoftSat((bassDrop + zap * stutter * arcEnv * 0.68f + staticCrackle) * 1.1f);
            }
            return buf;
        }

        // =========================================================================
        // 3. SIGNATURE ABILITIES
        // =========================================================================
        private static float[] GenCobraVortex()
        {
            int n = Samples(0.68f);
            float[] buf = new float[n];
            uint rng = 0xC0B4A111u;
            float lp1 = 0f, lp2 = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / 0.68f;
                float white = NextNoise(ref rng);

                float bell = Mathf.Sin(Mathf.Clamp01(norm) * Mathf.PI);
                float cut = Mathf.Lerp(0.05f, 0.26f, bell);
                lp1 += cut * (white - lp1);
                lp2 += (cut * 0.35f) * (white - lp2);

                float airShear = (lp1 - lp2) * bell * 2.1f;
                float gRumble = lp2 * ExpEnv(t, 0.05f, 0.24f) * 1.4f;
                buf[i] = SoftSat(airShear + gRumble);
            }
            return buf;
        }

        private static float[] GenPhaseBlink()
        {
            int n = Samples(0.46f);
            float[] buf = new float[n];
            uint rng = 0xB114B114u;
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Quick upward space-tear into crisp arrival drop
                float freq = t < 0.11f
                    ? Mathf.Lerp(280f, 2400f, t / 0.11f)
                    : Mathf.Lerp(2400f, 160f, Mathf.Clamp01((t - 0.11f) / 0.32f));
                phase += TwoPi * freq / SampleRate;
                float zip = Mathf.Sin(phase + 1.5f * Mathf.Sin(TwoPi * 440f * t)) * ExpEnv(t, 0.005f, 0.14f);
                float arrivalThump = Mathf.Sin(TwoPi * 68f * Mathf.Max(0f, t - 0.09f)) * ExpEnv(Mathf.Max(0f, t - 0.09f), 0.002f, 0.08f) * 0.9f;
                float shimmer = NextNoise(ref rng) * ExpEnv(t, 0.01f, 0.09f) * 0.28f;
                buf[i] = SoftSat(zip * 0.85f + arrivalThump + shimmer);
            }
            return buf;
        }

        private static float[] GenSpatialSwitch()
        {
            int n = Samples(0.68f);
            float[] buf = new float[n];
            float pA = 0f, pB = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = Mathf.Clamp01(t / 0.68f);
                // Dual counter-sweeping quantum frequencies crossing in the middle
                float fA = Mathf.Lerp(320f, 1280f, u);
                float fB = Mathf.Lerp(1440f, 360f, u);
                pA += TwoPi * fA / SampleRate;
                pB += TwoPi * fB / SampleRate;

                float env = ExpEnv(t, 0.01f, 0.22f);
                float chord = (Mathf.Sin(pA) + Mathf.Sin(pB)) * 0.55f * env;
                float snap = Mathf.Sin(TwoPi * 110f * t) * ExpEnv(t, 0.002f, 0.065f) * 0.85f;
                buf[i] = SoftSat(chord + snap);
            }
            return buf;
        }

        private static float[] GenTemporalAnchor()
        {
            int n = Samples(0.48f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = ExpEnv(t, 0.004f, 0.16f);
                float bell = (Mathf.Sin(TwoPi * 587.33f * t)
                            + 0.65f * Mathf.Sin(TwoPi * 880f * t)
                            + 0.40f * Mathf.Sin(TwoPi * 1174.66f * t)) * env * 0.55f;
                buf[i] = SoftSat(bell);
            }
            return buf;
        }

        private static float[] GenTemporalRewind()
        {
            int n = Samples(0.74f);
            float[] buf = new float[n];
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Reverse-style rising swell up to t=0.52s, then crisp time-lock snap!
                if (t < 0.52f)
                {
                    float u = t / 0.52f;
                    float freq = Mathf.Lerp(180f, 1680f, u * u);
                    phase += TwoPi * freq / SampleRate;
                    float revEnv = Mathf.Pow(u, 1.7f);
                    float shimmer = Mathf.Sin(phase) + 0.45f * Mathf.Sin(phase * 1.5f);
                    buf[i] = SoftSat(shimmer * revEnv * 0.72f);
                }
                else
                {
                    float lt = t - 0.52f;
                    float lockChime = (Mathf.Sin(TwoPi * 880f * lt) + 0.6f * Mathf.Sin(TwoPi * 1318.5f * lt)) * ExpEnv(lt, 0.002f, 0.075f);
                    float lockThump = Mathf.Sin(TwoPi * 95f * lt) * ExpEnv(lt, 0.001f, 0.045f);
                    buf[i] = SoftSat(lockChime * 0.65f + lockThump * 0.85f);
                }
            }
            return buf;
        }

        private static float[] GenOverdriveBoom()
        {
            int n = Samples(0.95f);
            float[] buf = new float[n];
            uint rng = 0x07E4D12Eu;
            float subPhase = 0f, risePhase = 0f, lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);

                // Double Mach sonic boom crack
                float boom1 = Mathf.Sin(subPhase) * ExpEnv(t, 0.002f, 0.18f) * 1.25f;
                float fSub = 115f * Mathf.Exp(-t * 6.5f) + 32f;
                subPhase += TwoPi * fSub / SampleRate;

                float t2 = Mathf.Max(0f, t - 0.065f);
                float boom2 = (t > 0.065f ? Mathf.Sin(TwoPi * 72f * t2) * ExpEnv(t2, 0.002f, 0.14f) : 0f) * 0.9f;

                // Rising turbine overdrive whine
                float fRise = Mathf.Lerp(260f, 1180f, Mathf.Clamp01(t / 0.82f));
                risePhase += TwoPi * fRise / SampleRate;
                float surge = Mathf.Sin(risePhase) * ExpEnv(t, 0.04f, 0.34f) * 0.42f;

                lp += 0.12f * (white - lp);
                float blast = lp * ExpEnv(t, 0.005f, 0.28f) * 1.15f;

                buf[i] = SoftSat(boom1 + boom2 + surge + blast);
            }
            return buf;
        }

        private static float[] GenStealthCloak()
        {
            int n = Samples(0.60f);
            float[] buf = new float[n];
            uint rng = 0x57EA174u;
            float phase = 0f, lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = Mathf.Clamp01(t / 0.60f);
                float freq = Mathf.Lerp(1420f, 210f, Mathf.Pow(u, 0.7f));
                phase += TwoPi * freq / SampleRate;

                float shimmer = (Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * 2.02f)) * ExpEnv(t, 0.018f, 0.20f) * 0.65f;
                float white = NextNoise(ref rng);
                lp += Mathf.Lerp(0.18f, 0.02f, u) * (white - lp);
                float whisper = lp * ExpEnv(t, 0.02f, 0.22f) * 0.85f;
                buf[i] = SoftSat(shimmer + whisper);
            }
            return buf;
        }

        private static float[] GenHoloDeploy()
        {
            int n = Samples(0.48f);
            float[] buf = new float[n];
            uint rng = 0x4010C10Eu;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = ExpEnv(t, 0.006f, 0.15f);
                float triad = Mathf.Sin(TwoPi * 523.25f * t)
                            + 0.7f * Mathf.Sin(TwoPi * 783.99f * t)
                            + 0.45f * Mathf.Sin(TwoPi * 1046.5f * t);
                float holo = triad * 0.42f * env * (0.78f + 0.22f * Mathf.Sin(TwoPi * 36f * t));
                float staticDust = NextNoise(ref rng) * ExpEnv(t, 0.004f, 0.07f) * 0.22f;
                buf[i] = SoftSat(holo + staticDust);
            }
            return buf;
        }

        private static float[] GenCyberHack()
        {
            int n = Samples(0.68f);
            float[] buf = new float[n];
            uint rng = 0x4AC42077u;
            float[] notes = { 980f, 1420f, 740f, 1860f, 1180f, 2120f, 860f, 1580f };
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                int stepIdx = Mathf.Clamp((int)(t / 0.055f), 0, notes.Length - 1);
                float freq = notes[stepIdx];
                phase += TwoPi * freq / SampleRate;

                // Digital stepped glitch FM + low netrunner pulse
                float digital = Mathf.Sign(Mathf.Sin(phase)) * 0.32f + Mathf.Sin(phase * 1.5f) * 0.35f;
                float gate = ((t % 0.055f) < 0.042f) ? 1f : 0.15f;
                float env = ExpEnv(t, 0.004f, 0.24f);
                float sub = Mathf.Sin(TwoPi * 88f * t) * ExpEnv(t, 0.006f, 0.22f) * 0.65f;
                float glitchNoise = NextNoise(ref rng) * (gate > 0.5f ? 0.18f : 0.02f) * env;

                buf[i] = SoftSat(digital * gate * env * 0.72f + sub + glitchNoise);
            }
            return buf;
        }

        private static float[] GenGenericPulse()
        {
            int n = Samples(0.36f);
            float[] buf = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(520f, 140f, Mathf.Clamp01(t / 0.32f));
                phase += TwoPi * freq / SampleRate;
                buf[i] = SoftSat(Mathf.Sin(phase) * ExpEnv(t, 0.004f, 0.11f));
            }
            return buf;
        }

        // =========================================================================
        // 4. COCKPIT RADAR, RWR & KIROSHI UI CUES
        // =========================================================================
        private static float[] GenUiTone(float startHz, float endHz, float dur, float gain)
        {
            int n = Samples(dur);
            float[] buf = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(startHz, endHz, Mathf.Clamp01(t / dur));
                phase += TwoPi * freq / SampleRate;
                float env = ExpEnv(t, 0.002f, dur * 0.38f);
                buf[i] = Mathf.Sin(phase) * env * gain;
            }
            return buf;
        }

        private static float[] GenUiClick()
        {
            int n = Samples(0.065f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float click = Mathf.Sin(TwoPi * 1680f * t) * ExpEnv(t, 0.0008f, 0.012f) * 0.7f
                            + Mathf.Sin(TwoPi * 720f * t) * ExpEnv(t, 0.001f, 0.020f) * 0.5f;
                buf[i] = SoftSat(click);
            }
            return buf;
        }

        private static float[] GenUiSweep(float startHz, float endHz, float dur)
        {
            int n = Samples(dur);
            float[] buf = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = Mathf.Clamp01(t / dur);
                float freq = Mathf.Lerp(startHz, endHz, u);
                phase += TwoPi * freq / SampleRate;
                float env = Mathf.Sin(u * Mathf.PI) * 0.65f;
                buf[i] = (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f)) * env;
            }
            return buf;
        }

        private static float[] GenHitMarker()
        {
            int n = Samples(0.075f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float crisp = Mathf.Sin(TwoPi * 2450f * t) * ExpEnv(t, 0.0006f, 0.016f) * 0.75f
                            + Mathf.Sin(TwoPi * 1220f * t) * ExpEnv(t, 0.001f, 0.022f) * 0.55f;
                buf[i] = SoftSat(crisp);
            }
            return buf;
        }

        private static float[] GenKillConfirm()
        {
            int n = Samples(0.42f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Iconic two-step cyberpunk flatline confirmation: punchy sub + ascending power-fifth synth chime
                float sub = Mathf.Sin(TwoPi * 82f * t) * ExpEnv(t, 0.002f, 0.085f) * 0.85f;
                float tone1 = Mathf.Sin(TwoPi * 659.25f * t) * ExpEnv(t, 0.002f, 0.08f) * 0.6f;
                float t2 = Mathf.Max(0f, t - 0.065f);
                float tone2 = (t > 0.065f
                    ? (Mathf.Sin(TwoPi * 987.77f * t2) + 0.55f * Mathf.Sin(TwoPi * 1318.51f * t2)) * ExpEnv(t2, 0.002f, 0.14f)
                    : 0f) * 0.65f;
                buf[i] = SoftSat(sub + tone1 + tone2);
            }
            return buf;
        }

        private static float[] GenTargetLock()
        {
            int n = Samples(0.16f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float f = t < 0.055f ? 1120f : 1680f;
                float localT = t < 0.055f ? t : (t - 0.055f);
                float env = ExpEnv(localT, 0.002f, 0.032f);
                buf[i] = (Mathf.Sin(TwoPi * f * t) + 0.25f * Mathf.Sin(TwoPi * f * 2f * t)) * env * 0.62f;
            }
            return buf;
        }

        private static float[] GenMissileWarningBeep()
        {
            int n = Samples(0.11f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = (t < 0.075f) ? Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((0.075f - t) / 0.012f) : 0f;
                float tone = Mathf.Sin(TwoPi * 1940f * t) * 0.72f + Mathf.Sin(TwoPi * 970f * t) * 0.35f;
                buf[i] = SoftSat(tone * env);
            }
            return buf;
        }

        private static float[] GenLowHullBeep()
        {
            int n = Samples(0.16f);
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.16f) * Mathf.PI);
                float tone = Mathf.Sin(TwoPi * 520f * t) * 0.7f + Mathf.Sin(TwoPi * 780f * t) * 0.25f;
                buf[i] = tone * env * 0.65f;
            }
            return buf;
        }

        // =========================================================================
        // 5. SEAMLESS LOOPING ENGINE BEDS & CYBERPUNK CITY AMBIENCE
        // =========================================================================
        private static float[] GenLoopJetTurbine()
        {
            float dur = 2.0f;
            int n = Samples(dur);
            float[] raw = new float[n + Samples(0.35f)];
            uint rng = 0x702B14Eu;
            float lp1 = 0f, lp2 = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);
                lp1 += 0.11f * (white - lp1);
                lp2 += 0.03f * (white - lp2);
                float air = (lp1 - lp2 * 0.5f) * 1.15f;

                // Sleek twin-shaft jet turbine harmonics (exact integer Hz for clean loop phase)
                float hum = Mathf.Sin(TwoPi * 168f * t) * 0.32f
                          + Mathf.Sin(TwoPi * 336f * t) * 0.22f
                          + Mathf.Sin(TwoPi * 672f * t) * 0.10f
                          + Mathf.Sin(TwoPi * 84f * t) * 0.26f;

                raw[i] = SoftSat(hum + air);
            }
            return MakeSeamlessLoop(raw, n);
        }

        private static float[] GenLoopAfterburner()
        {
            float dur = 2.0f;
            int n = Samples(dur);
            float[] raw = new float[n + Samples(0.40f)];
            uint rng = 0xAF7E2B2u;
            float lpLow = 0f, lpSub = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);
                lpLow += 0.065f * (white - lpLow);
                lpSub += 0.018f * (white - lpSub);
                float flutter = 0.85f + 0.15f * Mathf.Sin(TwoPi * 14f * t);
                float roar = (lpLow * 1.5f + lpSub * 2.4f + Mathf.Sin(TwoPi * 64f * t) * 0.22f) * flutter;
                raw[i] = SoftSat(roar);
            }
            return MakeSeamlessLoop(raw, n);
        }

        private static float[] GenLoopCanopyWind()
        {
            float dur = 2.5f;
            int n = Samples(dur);
            float[] raw = new float[n + Samples(0.45f)];
            uint rng = 0x1114D55u;
            float lpHi = 0f, lpLo = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                float white = NextNoise(ref rng);
                float sway = 0.09f + 0.025f * Mathf.Sin(TwoPi * 0.8f * t);
                lpHi += sway * (white - lpHi);
                lpLo += 0.015f * (white - lpLo);
                raw[i] = SoftSat((lpHi - lpLo) * 1.65f);
            }
            return MakeSeamlessLoop(raw, n);
        }

        private static float[] GenLoopKamikazeHum()
        {
            float dur = 1.5f;
            int n = Samples(dur);
            float[] raw = new float[n + Samples(0.30f)];
            uint rng = 0xFA570099u;
            float lp = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                float pulse = 0.65f + 0.35f * Mathf.Sin(TwoPi * 10f * t);
                float core = Mathf.Sin(TwoPi * 96f * t) * 0.55f
                           + Mathf.Sin(TwoPi * 192f * t + 1.4f * Mathf.Sin(TwoPi * 48f * t)) * 0.38f
                           + Mathf.Sin(TwoPi * 384f * t) * 0.18f;
                float white = NextNoise(ref rng);
                lp += 0.08f * (white - lp);
                raw[i] = SoftSat((core + lp * 0.9f) * pulse * 1.25f);
            }
            return MakeSeamlessLoop(raw, n);
        }

        private static float[] GenLoopCyberAmbience()
        {
            // 8-second dark-synth Victoria Bay nocturnal atmospheric drone (D2 + A2 + F3 warm fifth pad + subtle distant city wind)
            float dur = 8.0f;
            int n = Samples(dur);
            float[] raw = new float[n + Samples(1.4f)];
            uint rng = 0x2077C179u;
            float windLpHi = 0f, windLpLo = 0f, padLp = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                // Slow-breathing detuned analog saw/sine pad in D minor (73.42 Hz, 110.0 Hz, 174.61 Hz, 220.0 Hz)
                float breathe = 0.72f + 0.28f * Mathf.Sin(TwoPi * 0.125f * t);
                float pad = Mathf.Sin(TwoPi * 73.42f * t) * 0.45f
                          + Mathf.Sin(TwoPi * 73.78f * t) * 0.30f
                          + Mathf.Sin(TwoPi * 110.00f * t) * 0.30f
                          + Mathf.Sin(TwoPi * 174.61f * t) * 0.16f * (0.5f + 0.5f * Mathf.Sin(TwoPi * 0.25f * t))
                          + Mathf.Sin(TwoPi * 220.00f * t) * 0.10f * (0.5f + 0.5f * Mathf.Cos(TwoPi * 0.25f * t))
                          + Mathf.Sin(TwoPi * 36.71f * t) * 0.35f;

                padLp += (0.04f + 0.03f * breathe) * (pad - padLp);

                // Subtle distant high-altitude city harbor air
                float white = NextNoise(ref rng);
                windLpHi += 0.045f * (white - windLpHi);
                windLpLo += 0.009f * (white - windLpLo);
                float cityAir = (windLpHi - windLpLo) * 0.42f;

                raw[i] = SoftSat((padLp * breathe * 1.15f + cityAir) * 0.85f);
            }
            return MakeSeamlessLoop(raw, n);
        }

        // =========================================================================
        // DSP UTILITIES
        // =========================================================================
        private static int Samples(float seconds) => Mathf.Max(64, Mathf.RoundToInt(seconds * SampleRate));

        private static float ExpEnv(float t, float attackSec, float decaySec)
        {
            if (t < 0f) return 0f;
            float atk = attackSec > 0.0001f ? Mathf.Clamp01(t / attackSec) : 1f;
            float dec = Mathf.Exp(-t / Mathf.Max(0.001f, decaySec));
            return atk * dec;
        }

        private static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state / (float)uint.MaxValue) * 2f - 1f;
        }

        private static float SoftSat(float x) => (float)Math.Tanh(x);

        private static float[] MakeSeamlessLoop(float[] raw, int loopLength)
        {
            int overlap = Mathf.Min(raw.Length - loopLength, loopLength / 3);
            float[] dst = new float[loopLength];
            Array.Copy(raw, 0, dst, 0, loopLength);

            if (overlap > 16)
            {
                for (int i = 0; i < overlap; i++)
                {
                    float u = i / (float)overlap;
                    float fadeIn = Mathf.Sin(u * Mathf.PI * 0.5f);
                    float fadeOut = Mathf.Cos(u * Mathf.PI * 0.5f);
                    dst[i] = dst[i] * fadeIn + raw[loopLength + i] * fadeOut;
                }
            }

            return dst;
        }

        private static void NormalizeAndSoftClip(float[] samples, float targetPeak)
        {
            float peak = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
            {
                float a = Mathf.Abs(samples[i]);
                if (a > peak) peak = a;
            }

            float scale = targetPeak / peak;
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Clamp(samples[i] * scale, -1f, 1f);
        }
    }
}
