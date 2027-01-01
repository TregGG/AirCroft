using System.Collections.Generic;
using AirCroft.Audio;
using AirCroft.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirCroft.Abilities
{
    public enum HudVisorFxKind
    {
        EmpArcs = 0,
        WarpSnap = 1,
        ChronoRewind = 2,
        CobraGForce = 3,
        OverdrivePulse = 4,
        CloakWave = 5,
        WeaponKick = 6,
        BlastGlare = 7,
        CyberHack = 8
    }

    /// <summary>
    /// Local-only Cyberpunk VFX engine for tracers, multi-layer explosions, Fresnel EMP shockwaves,
    /// Railgun plasma beams, Warp Rifts, and muzzle flashes. Uses Resources/VFX templates so all
    /// shaders survive standalone builds cleanly.
    /// </summary>
    public class LocalVisualEffectRunner : MonoBehaviour
    {
        /// <summary>
        /// Decoupled event bridge notifying local HUD visor overlays (AirCroftUIController & VfxShowcaseController)
        /// when a world VFX fires. Arguments: (kind, worldPos, tintColor, effectRadius).
        /// </summary>
        public static event System.Action<HudVisorFxKind, Vector3, Color, float> VisorFxTriggered;

        private static void EmitVisorFx(HudVisorFxKind kind, Vector3 worldPos, Color color, float radius)
        {
            VisorFxTriggered?.Invoke(kind, worldPos, color, radius);
        }
        private const string HeadMaterialResourcePath  = "VFX/AirCroft_TracerHead";
        private const string TrailMaterialResourcePath = "VFX/AirCroft_TracerTrail";
        private const string DomeMaterialResourcePath  = "VFX/AirCroft_ShockwaveDome";
        private const string RingMaterialResourcePath  = "VFX/AirCroft_ShockwaveRing";
        private const string SparkMaterialResourcePath = "VFX/AirCroft_VfxSpark";
        private const string SmokeMaterialResourcePath = "VFX/AirCroft_VfxSmoke";

        private static Material s_cachedHeadTemplate;
        private static Material s_cachedTrailTemplate;
        private static Material s_cachedDomeTemplate;
        private static Material s_cachedRingTemplate;
        private static Material s_cachedSparkTemplate;
        private static Material s_cachedSmokeTemplate;
        private static bool s_templatesLoaded;

        private Vector3 _velocity;
        private float _scaleRate;
        private float _startTime;
        private float _stopMovingAt;
        private float _destroyAt;
        private bool _headHidden;
        private bool _collideWithEnvironment;
        private Color _boltImpactColor = new Color(1f, 0.82f, 0.25f);
        private Renderer _headRenderer;
        private TrailRenderer _trailRenderer;
        private readonly List<Material> _ownedMaterials = new List<Material>(4);

        // Optional animated fade/expansion state for shockwaves, rings, beams, and flash lights
        private float _startScale;
        private float _endScale;
        private float _fadeDuration;
        private Color _baseHdrColor;
        private Material _fadeMaterial;
        private Light _flashLight;
        private float _flashPeakIntensity;
        private LineRenderer _beamLine;
        private float _beamStartWidth;

        // Live crackling 3D lightning bolt animation state (for EMP Nova & Shock stun arcs!)
        private bool _isLightningArc;
        private Vector3 _arcStart;
        private Vector3 _arcDir;
        private float _arcMaxLength;
        private float _arcJitterAmp;
        private float _nextArcJitterAt;

        // =========================================================================
        // 1. TRACERS & BOLTS (preserved 100% compatible with existing callers)
        // =========================================================================
        public static void SpawnBolt(Vector3 origin, Vector3 direction, float speed, float lifetime, Vector3 scale, Color color)
        {
            CreateBoltObject("LocalTracerFX", origin, direction, speed, lifetime, 0f, scale, color);
        }

        public static void SpawnTracerBolt(
            Vector3 origin,
            Vector3 direction,
            float speed,
            float flightLifetime,
            Vector3 headScale,
            Color headColor,
            Color tailColor,
            float trailWidth = 0.5f,
            float trailTime = 0.085f)
        {
            LocalVisualEffectRunner runner = CreateBoltObject(
                "LocalTracerFX",
                origin,
                direction,
                speed,
                flightLifetime,
                trailTime,
                headScale,
                headColor);

            TrailRenderer trail = runner.gameObject.AddComponent<TrailRenderer>();
            trail.time = Mathf.Max(0.02f, trailTime);
            trail.minVertexDistance = 0.5f;
            trail.autodestruct = false;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            trail.numCapVertices = 2;

            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, Mathf.Max(0.05f, trailWidth)),
                new Keyframe(0.35f, Mathf.Max(0.04f, trailWidth * 0.55f)),
                new Keyframe(1f, 0.04f));

            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(headColor, 0f),
                    new GradientColorKey(Color.Lerp(headColor, tailColor, 0.55f), 0.35f),
                    new GradientColorKey(tailColor, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.8f, 0.35f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = grad;

            Material trailMat = CreateTrailMaterial();
            if (trailMat != null)
            {
                trail.material = trailMat;
                runner._ownedMaterials.Add(trailMat);
            }

            runner._trailRenderer = trail;
        }

        // =========================================================================
        // 2. UPGRADED PULSE -> TRANSLUCENT FRESNEL SHOCKWAVE + RING + SPARKS
        // =========================================================================
        public static void SpawnPulse(Vector3 origin, float expandSpeed, float lifetime, Color color)
        {
            float maxDiameter = Mathf.Max(4f, 2f + expandSpeed * lifetime);
            if (maxDiameter >= 140f)
            {
                SpawnEmpShockwave(origin, maxDiameter * 0.5f, color);
                return;
            }

            // Translucent Fresnel shell (never an opaque primitive ball!)
            SpawnAnimatedShockwaveDome(origin, 1.5f, maxDiameter, Mathf.Max(0.18f, lifetime), color * 2.6f, 2.4f);

            // Expanding tilted shock ring
            Quaternion tilt = Quaternion.Euler(90f + Random.Range(-18f, 18f), Random.Range(0f, 360f), 0f);
            SpawnAnimatedShockwaveRing(origin, tilt, 1.5f, maxDiameter * 1.15f, Mathf.Max(0.18f, lifetime * 1.05f), color * 3.0f);

            // Crisp micro-spark spray
            int sparkCount = Mathf.Clamp(Mathf.RoundToInt(maxDiameter * 0.65f), 10, 32);
            SpawnSparkBurst(origin, color, sparkCount, Mathf.Clamp(maxDiameter * 1.1f, 12f, 55f), 0.25f + lifetime * 0.6f, 0.45f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.PulseGeneric, origin, 0.62f, 30f, 620f);
        }

        // =========================================================================
        // 3. MULTI-LAYER CYBERPUNK EXPLOSION (Kills, Kamikaze, Missiles, Rockets)
        // =========================================================================
        public static void SpawnExplosion(Vector3 center, float blastRadius, Color primaryColor, bool withSmoke = true)
        {
            float r = Mathf.Clamp(blastRadius, 5f, 95f);
            EmitVisorFx(HudVisorFxKind.BlastGlare, center, primaryColor, r * 3.2f);
            AirCroft.Aircraft.AirCroftCameraFeel.TriggerNearbyExplosion(center, r);
            AirCroftSfxId blastSfx = r >= 22f ? AirCroftSfxId.ExplosionLarge : AirCroftSfxId.ExplosionSmall;
            AirCroftAudioManager.PlayWorld(
                blastSfx,
                center,
                Mathf.Lerp(0.76f, 1.0f, Mathf.Clamp01(r / 42f)),
                Mathf.Clamp(r * 2.1f, 36f, 130f),
                Mathf.Clamp(r * 28f, 720f, 1800f));
            float scaleFactor = Mathf.Clamp(r / 18f, 0.45f, 3.2f);
            Color hotCore = Color.Lerp(primaryColor, new Color(1f, 0.95f, 0.78f), 0.65f);

            // 1. Blinding HDR Core Flash + Dynamic PointLight illuminating nearby city towers & bay water!
            SpawnAnimatedShockwaveDome(center, r * 0.25f, r * 1.15f, 0.22f, hotCore * 5.2f, 0.9f, lightIntensity: 18f * scaleFactor, lightRange: r * 4.5f);

            // 2. Expanding Fresnel Plasma Fireball Shell
            SpawnAnimatedShockwaveDome(center, r * 0.35f, r * 2.25f, 0.52f + scaleFactor * 0.12f, primaryColor * 3.4f, 2.2f);

            // 3. Primary Tilted Horizontal Blast Ring + Secondary Cross Ring
            Quaternion ringRotA = Quaternion.Euler(90f + Random.Range(-14f, 14f), Random.Range(0f, 360f), 0f);
            SpawnAnimatedShockwaveRing(center, ringRotA, r * 0.30f, r * 3.1f, 0.55f + scaleFactor * 0.10f, primaryColor * 3.8f);

            Quaternion ringRotB = Quaternion.Euler(Random.Range(15f, 45f), Random.Range(0f, 360f), Random.Range(-30f, 30f));
            SpawnAnimatedShockwaveRing(center, ringRotB, r * 0.20f, r * 2.4f, 0.44f + scaleFactor * 0.08f, hotCore * 3.2f);

            // 4. High-Velocity HDR Spark & Burning Debris Burst
            int sparks = Mathf.Clamp(Mathf.RoundToInt(28 * scaleFactor), 18, 72);
            SpawnSparkBurst(center, primaryColor, sparks, r * 2.6f, 0.65f + scaleFactor * 0.25f, Mathf.Clamp(0.65f * scaleFactor, 0.45f, 1.5f), gravity: 0.45f);

            // 5. Rising Dark Cyberpunk Smoke Plume
            if (withSmoke)
            {
                int puffs = Mathf.Clamp(Mathf.RoundToInt(14 * scaleFactor), 8, 28);
                SpawnSmokeBurst(center, puffs, r * 0.55f, Mathf.Clamp(3.6f * scaleFactor, 2.2f, 9.5f), 1.4f + scaleFactor * 0.45f);
            }
        }

        // =========================================================================
        // 4. EMP NOVA LIGHTNING STORM (10 Live-Crackling 3D Arcs + 3 Razor Wavefront Rings!)
        // =========================================================================
        public static void SpawnEmpShockwave(Vector3 center, float maxRadius, Color color)
        {
            float r = Mathf.Clamp(maxRadius, 20f, 260f);
            EmitVisorFx(HudVisorFxKind.EmpArcs, center, color, r * 1.25f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.EmpNovaStorm, center, 1.0f, Mathf.Clamp(r * 0.7f, 55f, 140f), 1600f);
            float dur = Mathf.Clamp(0.65f + r / 360f, 0.65f, 1.15f);
            Color iceWhite = new Color(0.85f, 0.98f, 1.0f);
            Color elecViolet = new Color(0.42f, 0.35f, 1.0f);

            // 1. Sharp electromagnetic core flash + crisp cyan PointLight (NO fireball dome!)
            SpawnAnimatedShockwaveDome(center, 2f, r * 0.45f, 0.18f, iceWhite * 4.8f, 1.4f, lightIntensity: 32f, lightRange: r * 1.6f);

            // 2. Three razor-sharp staggered electromagnetic wavefront rings sweeping outward cleanly!
            SpawnAnimatedShockwaveRing(center, Quaternion.Euler(90f, 0f, 0f), 3f, r * 2.30f, dur * 0.85f, color * 4.4f);
            SpawnAnimatedShockwaveRing(center, Quaternion.Euler(90f, 35f, 0f), 2f, r * 1.90f, dur * 1.05f, iceWhite * 3.8f);
            SpawnAnimatedShockwaveRing(center, Quaternion.Euler(90f, 70f, 0f), 2f, r * 1.50f, dur * 1.20f, elecViolet * 3.8f);

            // 3. Very subtle translucent outer EMP boundary shell (ultra-thin Fresnel = 5.2 so it NEVER looks like a blast ball!)
            SpawnAnimatedShockwaveDome(center, 4f, r * 1.95f, dur * 0.95f, color * 2.4f, 5.2f);

            // 4. 10 Live-Crackling 3D Branching Lightning Bolts radiating outward in all directions!
            int boltCount = r > 50f ? 10 : 6;
            for (int i = 0; i < boltCount; i++)
            {
                float az = (i / (float)boltCount) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                float elev = Random.Range(-0.48f, 0.48f);
                Vector3 boltDir = new Vector3(Mathf.Cos(az) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Sin(az) * Mathf.Cos(elev)).normalized;
                Color boltCol = (i % 3 == 0) ? iceWhite : ((i % 3 == 1) ? color : elecViolet);
                SpawnCracklingLightningArc(center, boltDir, r * Random.Range(0.72f, 1.05f), dur * Random.Range(0.70f, 1.0f),
                    width: Mathf.Clamp(r * 0.018f, 0.55f, 1.5f), jitterAmp: Mathf.Clamp(r * 0.08f, 2.2f, 9.5f), boltCol);
            }

            // 5. High-frequency static arc sparks
            SpawnSparkBurst(center, color, 42, Mathf.Clamp(r * 1.15f, 30f, 140f), dur * 0.9f, 0.72f, gravity: 0.02f);
        }

        /// <summary>
        /// Compact electric taser/stun impact for Shock EMP Cruise Rockets (distinct from full EMP Nova & fiery blasts).
        /// </summary>
        public static void SpawnShockImpact(Vector3 center, float radius, Color color)
        {
            float r = Mathf.Clamp(radius, 10f, 55f);
            EmitVisorFx(HudVisorFxKind.EmpArcs, center, color, r * 1.6f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.ShockStunImpact, center, 0.86f, 38f, 900f);
            Color iceWhite = new Color(0.85f, 0.98f, 1.0f);
            SpawnAnimatedShockwaveRing(center, Quaternion.Euler(Random.Range(0f, 180f), Random.Range(0f, 180f), 0f), 2f, r * 2.0f, 0.42f, color * 4.2f);
            SpawnAnimatedShockwaveDome(center, 2f, r * 1.15f, 0.28f, iceWhite * 3.2f, 3.6f, lightIntensity: 18f, lightRange: r * 2.8f);
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                SpawnCracklingLightningArc(center, dir, r * Random.Range(0.85f, 1.35f), 0.46f, 0.55f, r * 0.16f, i % 2 == 0 ? color : iceWhite);
            }
            SpawnSparkBurst(center, color, 26, r * 1.8f, 0.48f, 0.58f, gravity: 0.05f);
        }

        /// <summary>
        /// Jet wing-pylon missile launch ignition VFX: directional motor flame flare, backward exhaust backblast smoke,
        /// under-wing flash PointLight, rail ignition ring, and hot ignition sparks!
        /// </summary>
        public static void SpawnMissileLaunch(Vector3 pylonPos, Vector3 launchDir, Color color, bool isHeavy = false)
        {
            EmitVisorFx(HudVisorFxKind.WeaponKick, pylonPos, color, isHeavy ? 32f : 24f);
            AirCroftAudioManager.PlayWorld(
                isHeavy ? AirCroftSfxId.MissileLaunchHeavy : AirCroftSfxId.MissileLaunchLight,
                pylonPos,
                isHeavy ? 0.90f : 0.76f,
                32f,
                780f);
            Vector3 fwd = launchDir.sqrMagnitude > 0.001f ? launchDir.normalized : Vector3.forward;
            Vector3 back = -fwd;
            float scale = isHeavy ? 1.35f : 1.0f;
            Color hotCore = Color.Lerp(color, new Color(1f, 0.96f, 0.82f), 0.6f);

            // 1. Rail ignition shock-ring popping perpendicular to the launch rail
            Quaternion railRot = Quaternion.LookRotation(fwd, Vector3.up);
            SpawnAnimatedShockwaveRing(pylonPos, railRot, 0.6f * scale, 6.2f * scale, 0.24f, color * 4.2f);

            // 2. Bright under-wing ignition core flash + brief PointLight illuminating the jet's wings!
            SpawnAnimatedShockwaveDome(pylonPos, 0.7f * scale, 3.4f * scale, 0.16f, hotCore * 4.8f, 1.2f, lightIntensity: 10f * scale, lightRange: 18f * scale);

            // 3. Directional backward motor flame streak (jets cleanly out behind the launch pylon!)
            SpawnConnectingEnergyBeam(pylonPos + fwd * (0.6f * scale), pylonPos + back * (7.5f * scale),
                hotCore, color, startWidth: 1.15f * scale, duration: 0.22f, waveAmp: 0.25f, waveFreq: 3.0f);

            // 4. Directional Backblast Exhaust Smoke Puff Stream shooting backward (-launchDir)!
            SpawnDirectionalBackblast(pylonPos + back * 0.5f, back, color, isHeavy ? 14 : 9, 26f * scale, 1.65f * scale, 0.78f);
        }

        private static void SpawnCracklingLightningArc(
            Vector3 origin,
            Vector3 dir,
            float maxLength,
            float duration,
            float width,
            float jitterAmp,
            Color color)
        {
            GameObject go = new GameObject("EmpLightningArcFX");
            go.transform.position = origin;

            const int segs = 14;
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width * 0.25f;
            lr.startColor = Color.white;
            lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 2;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Material mat = CreateTrailMaterial();
            if (mat != null)
            {
                if (mat.HasProperty("_MainColor")) mat.SetColor("_MainColor", color);
                if (mat.HasProperty("_CoreColor")) mat.SetColor("_CoreColor", Color.white);
                if (mat.HasProperty("_EmissionIntensity")) mat.SetFloat("_EmissionIntensity", 5.4f);
                if (mat.HasProperty("_HeadFade")) mat.SetFloat("_HeadFade", 0.005f);
                lr.material = mat;
                runner._ownedMaterials.Add(mat);
                runner._fadeMaterial = mat;
            }

            runner._beamLine = lr;
            runner._beamStartWidth = width;
            runner._baseHdrColor = color;
            runner._isLightningArc = true;
            runner._arcStart = origin;
            runner._arcDir = dir.normalized;
            runner._arcMaxLength = maxLength;
            runner._arcJitterAmp = jitterAmp;
            runner._nextArcJitterAt = 0f;
            runner._startTime = Time.time;
            runner._fadeDuration = duration;
            runner._stopMovingAt = Time.time + duration;
            runner._destroyAt = Time.time + duration + 0.02f;
            runner.RebuildLightningArc(0.25f);
        }

        private void RebuildLightningArc(float progress01)
        {
            if (_beamLine == null) return;
            int count = _beamLine.positionCount;
            float curLen = Mathf.Lerp(_arcMaxLength * 0.25f, _arcMaxLength, Mathf.Clamp01(progress01 * 2.2f));

            Vector3 side = Vector3.Cross(_arcDir, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(_arcDir, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, _arcDir).normalized;

            for (int i = 0; i < count; i++)
            {
                float f = i / (float)(count - 1);
                float env = Mathf.Sin(f * Mathf.PI); // pinned at center, jagged in middle & tip!
                float jx = Random.Range(-1f, 1f) * _arcJitterAmp * (0.35f + 0.65f * env);
                float jy = Random.Range(-1f, 1f) * _arcJitterAmp * (0.35f + 0.65f * env);
                Vector3 pt = _arcStart + _arcDir * (curLen * f) + side * jx + up * jy;
                _beamLine.SetPosition(i, pt);
            }
        }

        private static void SpawnDirectionalBackblast(Vector3 origin, Vector3 backDir, Color sparkColor, int smokeCount, float speed, float smokeSize, float lifetime)
        {
            GameObject smokeGo = new GameObject("MissileBackblastSmokeFX");
            smokeGo.transform.position = origin;
            smokeGo.transform.rotation = Quaternion.LookRotation(backDir, Vector3.up);

            ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.55f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.35f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(smokeSize * 0.5f, smokeSize * 1.15f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.78f, 0.84f, 0.62f), new Color(0.35f, 0.36f, 0.42f, 0.55f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)smokeCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.25f;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.5f, 1.35f), new Keyframe(1f, 2.2f)));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.Lerp(sparkColor, Color.white, 0.5f), 0f), new GradientColorKey(new Color(0.55f, 0.58f, 0.64f), 0.25f), new GradientColorKey(new Color(0.18f, 0.19f, 0.24f), 1f) },
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.40f, 0.5f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.24f;
            drag.limit = 3f;

            var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            LocalVisualEffectRunner runner = smokeGo.AddComponent<LocalVisualEffectRunner>();
            Material sMat = CreateParticleMaterial(isSmoke: true, Color.white);
            if (sMat != null)
            {
                pr.material = sMat;
                runner._ownedMaterials.Add(sMat);
            }
            ps.Play();
            runner._stopMovingAt = Time.time + lifetime + 0.1f;
            runner._destroyAt = Time.time + lifetime + 0.2f;

            // Directional hot ignition sparks shooting behind the launch pylon
            GameObject spkGo = new GameObject("MissileBackblastSparksFX");
            spkGo.transform.position = origin;
            spkGo.transform.rotation = Quaternion.LookRotation(backDir, Vector3.up);
            ParticleSystem sps = spkGo.AddComponent<ParticleSystem>();
            var sm = sps.main;
            sm.playOnAwake = false;
            sm.loop = false;
            sm.duration = 0.32f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed * 1.45f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            sm.startColor = new ParticleSystem.MinMaxGradient(Color.white, sparkColor);
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var sem = sps.emission;
            sem.rateOverTime = 0f;
            sem.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(smokeCount + 6)) });
            var ssh = sps.shape;
            ssh.shapeType = ParticleSystemShapeType.Cone;
            ssh.angle = 22f;
            ssh.radius = 0.2f;
            var spr = spkGo.GetComponent<ParticleSystemRenderer>();
            spr.renderMode = ParticleSystemRenderMode.Stretch;
            spr.velocityScale = 0.06f;
            spr.shadowCastingMode = ShadowCastingMode.Off;
            LocalVisualEffectRunner sRunner = spkGo.AddComponent<LocalVisualEffectRunner>();
            Material pMat = CreateParticleMaterial(isSmoke: false, sparkColor * 3.2f);
            if (pMat != null)
            {
                spr.material = pMat;
                sRunner._ownedMaterials.Add(pMat);
            }
            sps.Play();
            sRunner._stopMovingAt = Time.time + 0.36f;
            sRunner._destroyAt = Time.time + 0.42f;
        }

        // =========================================================================
        // 5. RAILGUN PERSISTENT PLASMA BEAM + CONCENTRIC RECOIL SHOCK-RINGS
        // =========================================================================
        public static void SpawnRailgunBeam(Vector3 origin, Vector3 direction, float range, Color color)
        {
            EmitVisorFx(HudVisorFxKind.WeaponKick, origin, color, 34f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.RailgunFire, origin, 0.96f, 44f, 1200f);
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            float len = Mathf.Clamp(range, 30f, 900f);

            // Clamp railgun beam cleanly at the first solid map obstacle and spark on the wall!
            bool hitWall = Physics.Raycast(origin, dir, out RaycastHit envHit, len, AirCroftLayers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            if (hitWall)
            {
                len = Mathf.Max(2f, envHit.distance);
                Vector3 impactPt = envHit.point + envHit.normal * 0.45f;
                Quaternion wallRot = Quaternion.LookRotation(envHit.normal, Vector3.up);
                SpawnAnimatedShockwaveRing(impactPt, wallRot, 1.0f, 14f, 0.34f, color * 4.4f);
                SpawnSparkBurst(impactPt, color, 22, 34f, 0.42f, 0.55f, gravity: 0.25f);
                AirCroftAudioManager.PlayWorld(AirCroftSfxId.WallSparkImpact, impactPt, 0.65f, 24f, 450f, basePitch: 0.85f);
            }

            // 1. Blinding decaying HDR LineRenderer rail beam
            GameObject beamGo = new GameObject("RailgunPlasmaBeamFX");
            beamGo.transform.position = origin;

            LineRenderer lr = beamGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, origin);
            lr.SetPosition(1, origin + dir * len);
            lr.startWidth = 2.6f;
            lr.endWidth = 1.6f;
            lr.startColor = Color.white;
            lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 4;

            LocalVisualEffectRunner runner = beamGo.AddComponent<LocalVisualEffectRunner>();
            Material beamMat = CreateTrailMaterial();
            if (beamMat != null)
            {
                if (beamMat.HasProperty("_MainColor")) beamMat.SetColor("_MainColor", color);
                if (beamMat.HasProperty("_CoreColor")) beamMat.SetColor("_CoreColor", Color.white);
                if (beamMat.HasProperty("_EmissionIntensity")) beamMat.SetFloat("_EmissionIntensity", 5.2f);
                if (beamMat.HasProperty("_HeadFade")) beamMat.SetFloat("_HeadFade", 0.005f);
                lr.material = beamMat;
                runner._ownedMaterials.Add(beamMat);
                runner._fadeMaterial = beamMat;
            }
            runner._beamLine = lr;
            runner._beamStartWidth = 2.6f;
            runner._baseHdrColor = color;
            runner._startTime = Time.time;
            runner._fadeDuration = 0.55f;
            runner._stopMovingAt = Time.time + 0.55f;
            runner._destroyAt = Time.time + 0.56f;

            // 2. Four concentric shockwave rings spaced along the rail axis!
            Quaternion ringRot = Quaternion.LookRotation(dir, Vector3.up);
            float[] ringDists = { 8f, 28f, 62f, 110f };
            for (int i = 0; i < ringDists.Length; i++)
            {
                if (ringDists[i] > len) break;
                float ringSize = 11f + i * 3.5f;
                SpawnAnimatedShockwaveRing(origin + dir * ringDists[i], ringRot, 1.2f, ringSize, 0.34f + i * 0.05f, color * 3.8f);
            }

            // 3. Muzzle flash + spark recoil spray
            SpawnMuzzleFlash(origin, dir, color, 2.8f);
            SpawnSparkBurst(origin + dir * 2f, color, 22, 42f, 0.38f, 0.55f, gravity: 0.1f);
        }

        // =========================================================================
        // 6. PHASE BLINK / SPATIAL SWITCH / TEMPORAL REWIND WARP RIFT
        // =========================================================================
        public static void SpawnWarpRift(Vector3 pos, Color color, float radius = 16f)
        {
            float r = Mathf.Clamp(radius, 8f, 48f);

            // Twin crossed vertical portal rings + inner distortion dome
            SpawnAnimatedShockwaveRing(pos, Quaternion.Euler(0f, Random.Range(0f, 180f), 0f), 1.5f, r * 2.1f, 0.42f, color * 4.0f);
            SpawnAnimatedShockwaveRing(pos, Quaternion.Euler(0f, Random.Range(0f, 180f) + 60f, 18f), 1.5f, r * 1.75f, 0.36f, Color.Lerp(color, Color.white, 0.4f) * 3.6f);
            SpawnAnimatedShockwaveDome(pos, 1.5f, r * 1.35f, 0.32f, color * 3.2f, 2.6f, lightIntensity: 14f, lightRange: r * 3f);

            // High-energy glitch spark burst
            SpawnSparkBurst(pos, color, 26, r * 2.2f, 0.48f, 0.55f, gravity: 0.0f);
        }

        // =========================================================================
        // 7. CRISP AUTOCANNON / RAILGUN MUZZLE FLASH
        // =========================================================================
        public static void SpawnMuzzleFlash(Vector3 origin, Vector3 direction, Color color, float scale = 1.6f)
        {
            if (scale <= 2.1f)
                AirCroftAudioManager.PlayWorld(AirCroftSfxId.AutocannonShot, origin, 0.48f, 24f, 520f);
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "MuzzleFlashFX";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = origin + dir * (0.8f * scale);
            go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            go.transform.localScale = Vector3.one * (1.8f * scale);

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Material mat = CreateShockwaveMaterial(ringMode: true, color * 4.5f, Color.white * 4.8f, 1.8f);
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                if (mat != null)
                {
                    rend.material = mat;
                    runner._ownedMaterials.Add(mat);
                    runner._fadeMaterial = mat;
                }
            }
            runner._baseHdrColor = color * 4.5f;
            runner._startScale = 1.1f * scale;
            runner._endScale = 3.2f * scale;
            runner._startTime = Time.time;
            runner._fadeDuration = 0.085f;
            runner._stopMovingAt = Time.time + 0.085f;
            runner._destroyAt = Time.time + 0.09f;
        }

        // =========================================================================
        // 8. SIGNATURE ABILITY VFX (Cobra, Blink Streak, Swap Tether, Rewind, Overdrive, Cloak, Holo, Hack)
        // =========================================================================
        public static void SpawnCobraVortex(Vector3 origin, Vector3 forward, Vector3 up, Color color)
        {
            EmitVisorFx(HudVisorFxKind.CobraGForce, origin, color, 26f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.CobraVortex, origin, 0.85f, 32f, 640f);
            Vector3 fwd = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Vector3 u = up.sqrMagnitude > 0.001f ? up.normalized : Vector3.up;
            Vector3 right = Vector3.Cross(u, fwd).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Quaternion ringRot = Quaternion.LookRotation(fwd, u);

            // Dramatic high-G vapor shear cone snapping perpendicular across the fuselage + twin wingtip vortex rings!
            Color vaporCol = Color.Lerp(color, new Color(0.92f, 0.97f, 1.0f), 0.55f);
            SpawnAnimatedShockwaveRing(origin, ringRot, 2.5f, 26f, 0.44f, vaporCol * 3.6f);
            SpawnAnimatedShockwaveRing(origin - fwd * 2.5f, ringRot, 2.0f, 19f, 0.36f, color * 3.8f);
            SpawnAnimatedShockwaveRing(origin + right * 4.0f, Quaternion.LookRotation(right, u), 0.8f, 12f, 0.38f, color * 3.2f);
            SpawnAnimatedShockwaveRing(origin - right * 4.0f, Quaternion.LookRotation(-right, u), 0.8f, 12f, 0.38f, color * 3.2f);
            SpawnSparkBurst(origin, color, 26, 36f, 0.42f, 0.55f, gravity: 0.05f);
        }

        public static void SpawnPhaseBlink(Vector3 startPos, Vector3 endPos, Color startColor, Color endColor)
        {
            EmitVisorFx(HudVisorFxKind.WarpSnap, endPos, endColor, 34f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.PhaseBlinkWarp, endPos, 0.90f, 38f, 820f);
            // Departure implosion rift + arrival expansion rift
            SpawnWarpRift(startPos, startColor, 14f);
            SpawnWarpRift(endPos, endColor, 18f);

            // Blinding space-tear streak + 3 spaced phase-echo ghost rings connecting start -> end!
            Vector3 delta = endPos - startPos;
            float dist = delta.magnitude;
            if (dist > 3f)
            {
                Vector3 dir = delta / dist;
                Quaternion echoRot = Quaternion.LookRotation(dir, Vector3.up);
                SpawnConnectingEnergyBeam(startPos, endPos, startColor, endColor, startWidth: 2.2f, duration: 0.42f, waveAmp: 1.6f, waveFreq: 3.5f);
                for (int i = 1; i <= 3; i++)
                {
                    float frac = i / 4f;
                    Color c = Color.Lerp(startColor, endColor, frac);
                    SpawnAnimatedShockwaveRing(Vector3.Lerp(startPos, endPos, frac), echoRot, 2f, 14f + i * 2f, 0.28f + i * 0.05f, c * 3.5f);
                }
            }
        }

        public static void SpawnSpatialSwitch(Vector3 posA, Vector3 posB, Color colorA, Color colorB)
        {
            EmitVisorFx(HudVisorFxKind.WarpSnap, posA, colorA, 34f);
            EmitVisorFx(HudVisorFxKind.WarpSnap, posB, colorB, 34f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.SpatialSwitchSwap, posA, 0.88f, 40f, 860f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.SpatialSwitchSwap, posB, 0.88f, 40f, 860f);
            // Dual counter-colored portal rifts at BOTH swapped aircraft
            SpawnWarpRift(posA, colorA, 18f);
            SpawnWarpRift(posB, colorB, 18f);

            // Crackling dual-strand braided quantum entanglement tether snapping between Jet A <-> Jet B!
            if (Vector3.Distance(posA, posB) > 3f)
            {
                SpawnConnectingEnergyBeam(posA, posB, colorA, colorB, startWidth: 2.4f, duration: 0.62f, waveAmp: 3.2f, waveFreq: 5.5f, phaseOffset: 0f);
                SpawnConnectingEnergyBeam(posA, posB, colorB, colorA, startWidth: 1.8f, duration: 0.62f, waveAmp: 3.2f, waveFreq: 5.5f, phaseOffset: Mathf.PI);
            }
        }

        public static void SpawnTemporalRewind(Vector3 fromPos, Vector3 anchorPos, Color colorA, Color colorB)
        {
            EmitVisorFx(HudVisorFxKind.ChronoRewind, anchorPos, colorA, 40f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.TemporalRewind, anchorPos, 0.92f, 40f, 860f);
            // Glowing golden-cyan chrono-rewind ribbon + 4 receding time rings streaking back to saved anchor!
            SpawnWarpRift(fromPos, colorA, 14f);
            SpawnWarpRift(anchorPos, colorB, 20f);

            Vector3 delta = anchorPos - fromPos;
            float dist = delta.magnitude;
            if (dist > 3f)
            {
                Vector3 dir = delta / dist;
                Quaternion ringRot = Quaternion.LookRotation(dir, Vector3.up);
                SpawnConnectingEnergyBeam(fromPos, anchorPos, colorA, colorB, startWidth: 2.0f, duration: 0.58f, waveAmp: 2.2f, waveFreq: 6.0f);
                for (int i = 1; i <= 4; i++)
                {
                    float frac = i / 5f;
                    Color c = Color.Lerp(colorA, colorB, frac);
                    SpawnAnimatedShockwaveRing(Vector3.Lerp(fromPos, anchorPos, frac), ringRot, 14f, 2f, 0.34f + frac * 0.16f, c * 3.8f);
                }
            }
        }

        public static void SpawnOverdriveSurge(Vector3 origin, Vector3 forward, Color color)
        {
            EmitVisorFx(HudVisorFxKind.OverdrivePulse, origin, color, 30f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.OverdriveSonicBoom, origin, 0.96f, 48f, 1200f);
            Vector3 fwd = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Quaternion ringRot = Quaternion.LookRotation(fwd, Vector3.up);

            // Triple Mach sonic-boom rings + electric plasma dome surge!
            SpawnAnimatedShockwaveDome(origin, 2f, 34f, 0.55f, color * 3.8f, 2.2f, lightIntensity: 20f, lightRange: 65f);
            SpawnAnimatedShockwaveRing(origin + fwd * 3f, ringRot, 2f, 22f, 0.40f, Color.Lerp(color, Color.white, 0.4f) * 4.2f);
            SpawnAnimatedShockwaveRing(origin, ringRot, 3f, 36f, 0.52f, color * 4.0f);
            SpawnAnimatedShockwaveRing(origin - fwd * 4f, ringRot, 4f, 44f, 0.62f, new Color(0.24f, 0.94f, 1f) * 3.6f);
            SpawnSparkBurst(origin, color, 38, 48f, 0.58f, 0.7f, gravity: 0.05f);
        }

        public static void SpawnCloakWave(Vector3 origin, Color color)
        {
            EmitVisorFx(HudVisorFxKind.CloakWave, origin, color, 26f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.StealthCloakEngage, origin, 0.76f, 30f, 520f);
            // Sleek silver-white optical refraction dome + vertical scan-ring matching StealthCloak shader
            Color silver = Color.Lerp(color, new Color(0.92f, 0.96f, 1.0f), 0.72f);
            SpawnAnimatedShockwaveDome(origin, 2f, 24f, 0.42f, silver * 2.6f, 3.2f);
            SpawnAnimatedShockwaveRing(origin, Quaternion.Euler(90f, 0f, 0f), 2f, 22f, 0.38f, silver * 2.8f);
            SpawnSparkBurst(origin, silver, 20, 22f, 0.45f, 0.38f, gravity: 0.0f);
        }

        public static void SpawnHoloDeploy(Vector3 origin, Vector3 forward, Color color, int fanCount = 2)
        {
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.HoloDeploy, origin, 0.78f, 30f, 580f);
            Vector3 fwd = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;

            SpawnAnimatedShockwaveDome(origin, 2f, 20f, 0.36f, color * 3.4f, 2.6f);
            int count = Mathf.Clamp(fanCount, 1, 3);
            for (int i = 0; i < count; i++)
            {
                float side = count == 1 ? 0f : (i == 0 ? -1f : 1f);
                Vector3 dst = origin + right * (side * 12f) + fwd * 8f;
                SpawnConnectingEnergyBeam(origin, dst, color, Color.Lerp(color, Color.white, 0.45f), 1.1f, 0.36f, 0.6f, 4.0f);
                SpawnAnimatedShockwaveRing(dst, Quaternion.LookRotation(fwd, Vector3.up), 1.5f, 14f, 0.38f, color * 3.8f);
            }
            SpawnSparkBurst(origin, color, 24, 30f, 0.42f, 0.48f, gravity: 0.0f);
        }

        public static void SpawnCyberHack(Vector3 origin, float radius, Color color)
        {
            float r = Mathf.Clamp(radius, 12f, 75f);
            EmitVisorFx(HudVisorFxKind.CyberHack, origin, color, r * 1.4f);
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.CyberHackBreach, origin, 0.86f, 38f, 820f);
            // Digital glitch breach dome + crossed vertical/horizontal cyber rings + data spark cloud
            SpawnAnimatedShockwaveDome(origin, 2f, r * 1.8f, 0.48f, color * 3.6f, 2.8f, lightIntensity: 16f, lightRange: r * 2.2f);
            SpawnAnimatedShockwaveRing(origin, Quaternion.Euler(90f, 0f, 0f), 2f, r * 2.1f, 0.50f, color * 4.0f);
            SpawnAnimatedShockwaveRing(origin, Quaternion.Euler(0f, Random.Range(0f, 180f), 0f), 2f, r * 1.6f, 0.42f, new Color(0.24f, 0.96f, 1f) * 3.6f);
            SpawnSparkBurst(origin, color, 34, r * 1.6f, 0.58f, 0.62f, gravity: -0.15f);
        }

        private static void SpawnConnectingEnergyBeam(
            Vector3 start,
            Vector3 end,
            Color startColor,
            Color endColor,
            float startWidth,
            float duration,
            float waveAmp,
            float waveFreq,
            float phaseOffset = 0f)
        {
            GameObject go = new GameObject("AbilityEnergyTetherFX");
            go.transform.position = start;

            const int segs = 28;
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = segs;
            lr.startWidth = startWidth;
            lr.endWidth = startWidth * 0.85f;
            lr.startColor = startColor;
            lr.endColor = endColor;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 3;

            Vector3 dir = (end - start).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(dir, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, dir).normalized;

            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                float envelope = Mathf.Sin(t * Mathf.PI); // pinned cleanly to start & end!
                float ang = t * waveFreq * Mathf.PI * 2f + phaseOffset;
                Vector3 pt = Vector3.Lerp(start, end, t)
                           + side * (Mathf.Sin(ang) * waveAmp * envelope)
                           + up * (Mathf.Cos(ang) * waveAmp * 0.65f * envelope);
                lr.SetPosition(i, pt);
            }

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Material mat = CreateTrailMaterial();
            if (mat != null)
            {
                if (mat.HasProperty("_MainColor")) mat.SetColor("_MainColor", Color.Lerp(startColor, endColor, 0.5f));
                if (mat.HasProperty("_CoreColor")) mat.SetColor("_CoreColor", Color.white);
                if (mat.HasProperty("_EmissionIntensity")) mat.SetFloat("_EmissionIntensity", 4.6f);
                if (mat.HasProperty("_HeadFade")) mat.SetFloat("_HeadFade", 0.01f);
                lr.material = mat;
                runner._ownedMaterials.Add(mat);
                runner._fadeMaterial = mat;
            }
            runner._beamLine = lr;
            runner._beamStartWidth = startWidth;
            runner._baseHdrColor = Color.Lerp(startColor, endColor, 0.5f);
            runner._startTime = Time.time;
            runner._fadeDuration = duration;
            runner._stopMovingAt = Time.time + duration;
            runner._destroyAt = Time.time + duration + 0.02f;
        }

        // =========================================================================
        // INTERNAL VFX LAYER BUILDERS
        // =========================================================================
        private static void SpawnAnimatedShockwaveDome(
            Vector3 center,
            float startDiameter,
            float endDiameter,
            float duration,
            Color hdrColor,
            float fresnelPower,
            float lightIntensity = 0f,
            float lightRange = 40f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ShockwaveDomeFX";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = center;
            go.transform.localScale = Vector3.one * startDiameter;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Color coreCol = Color.Lerp(hdrColor, Color.white * 3.8f, 0.45f);
            Material mat = CreateShockwaveMaterial(ringMode: false, hdrColor, coreCol, fresnelPower);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                if (mat != null)
                {
                    rend.material = mat;
                    runner._ownedMaterials.Add(mat);
                    runner._fadeMaterial = mat;
                }
            }

            if (lightIntensity > 0.1f)
            {
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(Mathf.Clamp01(hdrColor.r), Mathf.Clamp01(hdrColor.g), Mathf.Clamp01(hdrColor.b));
                l.intensity = lightIntensity;
                l.range = lightRange;
                l.shadows = LightShadows.None;
                runner._flashLight = l;
                runner._flashPeakIntensity = lightIntensity;
            }

            runner._baseHdrColor = hdrColor;
            runner._startScale = startDiameter;
            runner._endScale = endDiameter;
            runner._startTime = Time.time;
            runner._fadeDuration = Mathf.Max(0.08f, duration);
            runner._stopMovingAt = Time.time + runner._fadeDuration;
            runner._destroyAt = Time.time + runner._fadeDuration + 0.02f;
        }

        private static void SpawnAnimatedShockwaveRing(
            Vector3 center,
            Quaternion rotation,
            float startDiameter,
            float endDiameter,
            float duration,
            Color hdrColor)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "ShockwaveRingFX";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = center;
            go.transform.rotation = rotation;
            go.transform.localScale = Vector3.one * startDiameter;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Color coreCol = Color.Lerp(hdrColor, Color.white * 4.2f, 0.55f);
            Material mat = CreateShockwaveMaterial(ringMode: true, hdrColor, coreCol, 2.2f);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                if (mat != null)
                {
                    rend.material = mat;
                    runner._ownedMaterials.Add(mat);
                    runner._fadeMaterial = mat;
                }
            }

            runner._baseHdrColor = hdrColor;
            runner._startScale = startDiameter;
            runner._endScale = endDiameter;
            runner._startTime = Time.time;
            runner._fadeDuration = Mathf.Max(0.08f, duration);
            runner._stopMovingAt = Time.time + runner._fadeDuration;
            runner._destroyAt = Time.time + runner._fadeDuration + 0.02f;
        }

        private static void SpawnSparkBurst(Vector3 center, Color color, int count, float speed, float lifetime, float size, float gravity = 0.25f)
        {
            GameObject go = new GameObject("VfxSparkBurst");
            go.transform.position = center;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.55f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size * 1.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(color, Color.white, 0.35f), color);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(count + 8, 32);

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.8f;

            ParticleSystem.ColorOverLifetimeModule colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color * 0.5f, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystem.SizeOverLifetimeModule sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.08f)));

            ParticleSystem.LimitVelocityOverLifetimeModule drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.14f;
            drag.limit = speed * 0.25f;

            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.055f;
            pr.lengthScale = 1.4f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Material mat = CreateParticleMaterial(isSmoke: false, color * 2.8f);
            if (mat != null)
            {
                pr.material = mat;
                runner._ownedMaterials.Add(mat);
            }

            ps.Play();
            runner._stopMovingAt = Time.time + lifetime + 0.1f;
            runner._destroyAt = Time.time + lifetime + 0.2f;
        }

        private static void SpawnSmokeBurst(Vector3 center, int count, float speed, float size, float lifetime)
        {
            GameObject go = new GameObject("VfxSmokeBurst");
            go.transform.position = center;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.65f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.14f, 0.13f, 0.16f, 0.72f), new Color(0.06f, 0.06f, 0.09f, 0.65f));
            main.gravityModifier = -0.18f; // Gently rises upward!
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = size * 0.35f;

            ParticleSystem.ColorOverLifetimeModule colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.28f, 0.18f, 0.14f), 0f), new GradientColorKey(new Color(0.08f, 0.08f, 0.11f), 0.35f), new GradientColorKey(new Color(0.04f, 0.04f, 0.06f), 1f) },
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.45f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystem.SizeOverLifetimeModule sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.5f, 1.35f), new Keyframe(1f, 2.0f)));

            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            Material mat = CreateParticleMaterial(isSmoke: true, Color.white);
            if (mat != null)
            {
                pr.material = mat;
                runner._ownedMaterials.Add(mat);
            }

            ps.Play();
            runner._stopMovingAt = Time.time + lifetime + 0.1f;
            runner._destroyAt = Time.time + lifetime + 0.25f;
        }

        // =========================================================================
        // SHARED TEMPLATE MATERIAL LOADERS (Resources/VFX + safe runtime fallbacks)
        // =========================================================================
        private static void EnsureTemplateMaterialsLoaded()
        {
            if (s_templatesLoaded)
                return;

            s_templatesLoaded = true;
            s_cachedHeadTemplate  = Resources.Load<Material>(HeadMaterialResourcePath);
            s_cachedTrailTemplate = Resources.Load<Material>(TrailMaterialResourcePath);
            s_cachedDomeTemplate  = Resources.Load<Material>(DomeMaterialResourcePath);
            s_cachedRingTemplate  = Resources.Load<Material>(RingMaterialResourcePath);
            s_cachedSparkTemplate = Resources.Load<Material>(SparkMaterialResourcePath);
            s_cachedSmokeTemplate = Resources.Load<Material>(SmokeMaterialResourcePath);
        }

        public static Material CreateParticleMaterial(bool isSmoke, Color tint)
        {
            EnsureTemplateMaterialsLoaded();
            Material tpl = isSmoke ? s_cachedSmokeTemplate : s_cachedSparkTemplate;
            Material mat = null;
            if (tpl != null)
            {
                mat = new Material(tpl);
            }
            else
            {
                Shader sh = Shader.Find("AirCroft/VfxParticle")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (sh != null) mat = new Material(sh);
            }

            if (mat != null)
            {
                if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", tint);
                if (mat.HasProperty("_BlendMode")) mat.SetFloat("_BlendMode", isSmoke ? 1f : 0f);
                if (mat.HasProperty("_Softness"))  mat.SetFloat("_Softness", isSmoke ? 1.8f : 2.3f);
                if (mat.HasProperty("_CoreBoost")) mat.SetFloat("_CoreBoost", isSmoke ? 0f : 1.4f);
            }
            return mat;
        }

        private static Material CreateShockwaveMaterial(bool ringMode, Color baseHdr, Color coreHdr, float fresnelPower)
        {
            EnsureTemplateMaterialsLoaded();
            Material tpl = ringMode ? s_cachedRingTemplate : s_cachedDomeTemplate;
            Material mat = null;
            if (tpl != null)
            {
                mat = new Material(tpl);
            }
            else
            {
                Shader sh = Shader.Find("AirCroft/ShockwaveRing")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (sh != null) mat = new Material(sh);
            }

            if (mat != null)
            {
                baseHdr.a = 1f;
                if (mat.HasProperty("_BaseColor"))    mat.SetColor("_BaseColor", baseHdr);
                if (mat.HasProperty("_CoreColor"))    mat.SetColor("_CoreColor", coreHdr);
                if (mat.HasProperty("_RingMode"))     mat.SetFloat("_RingMode", ringMode ? 1f : 0f);
                if (mat.HasProperty("_FresnelPower")) mat.SetFloat("_FresnelPower", fresnelPower);
                mat.color = baseHdr;
            }
            return mat;
        }

        private static Material CreateTrailMaterial()
        {
            EnsureTemplateMaterialsLoaded();
            if (s_cachedTrailTemplate != null)
            {
                Material mat = new Material(s_cachedTrailTemplate);
                mat.color = Color.white;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", Color.white);
                return mat;
            }

            Shader trailShader = Shader.Find("AirCroft/EmissiveTrail")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (trailShader == null)
                return null;

            Material fallback = new Material(trailShader);
            fallback.color = Color.white;
            if (fallback.HasProperty("_BaseColor"))
                fallback.SetColor("_BaseColor", Color.white);
            return fallback;
        }

        private static LocalVisualEffectRunner CreateBoltObject(
            string objectName,
            Vector3 origin,
            Vector3 direction,
            float speed,
            float flightLifetime,
            float tailFadeTime,
            Vector3 scale,
            Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = objectName;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(direction.sqrMagnitude > 0.001f ? direction : Vector3.forward);
            go.transform.localScale = scale;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            runner._headRenderer = runner.ApplyUnlitColor(go, color);
            runner._velocity = go.transform.forward * speed;
            runner._collideWithEnvironment = true;
            runner._boltImpactColor = color;
            runner._startTime = Time.time;
            runner._stopMovingAt = Time.time + flightLifetime;
            runner._destroyAt = runner._stopMovingAt + Mathf.Max(0f, tailFadeTime);
            return runner;
        }

        private Renderer ApplyUnlitColor(GameObject go, Color color)
        {
            Renderer rend = go.GetComponent<Renderer>();
            if (rend == null) return null;

            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;

            EnsureTemplateMaterialsLoaded();
            Material mat = null;
            if (s_cachedHeadTemplate != null)
            {
                mat = new Material(s_cachedHeadTemplate);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default")
                    ?? Shader.Find("Unlit/Color");
                if (shader != null)
                    mat = new Material(shader);
                else if (rend.sharedMaterial != null)
                    mat = new Material(rend.sharedMaterial);
            }

            if (mat != null)
            {
                mat.color = color;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                rend.material = mat;
                _ownedMaterials.Add(mat);
            }
            return rend;
        }

        private void Update()
        {
            float now = Time.time;
            if (now >= _destroyAt)
            {
                Destroy(gameObject);
                return;
            }

            // Smooth eased expansion & alpha fade for shockwaves, rings, beams, and flash lights
            if (_fadeDuration > 0.001f)
            {
                float t = Mathf.Clamp01((now - _startTime) / _fadeDuration);
                float easeOut = 1f - Mathf.Pow(1f - t, 2.6f);

                if (_endScale > 0.001f)
                    transform.localScale = Vector3.one * Mathf.Lerp(_startScale, _endScale, easeOut);

                if (_beamLine != null)
                {
                    if (_isLightningArc && now >= _nextArcJitterAt)
                    {
                        _nextArcJitterAt = now + 0.045f; // Live 22Hz crackling electric re-jitter!
                        RebuildLightningArc(t);
                    }
                    float w = _beamStartWidth * Mathf.Pow(1f - t, 1.35f);
                    _beamLine.startWidth = w;
                    _beamLine.endWidth = _isLightningArc ? w * 0.25f : w * 0.65f;
                    Color c = _baseHdrColor;
                    c.a = Mathf.Pow(1f - t, 1.45f);
                    _beamLine.startColor = new Color(1f, 1f, 1f, c.a);
                    _beamLine.endColor = c;
                }
                else if (_fadeMaterial != null)
                {
                    float alpha = Mathf.Pow(1f - t, 1.65f);
                    Color c = _baseHdrColor;
                    c.a = alpha;
                    if (_fadeMaterial.HasProperty("_BaseColor"))
                        _fadeMaterial.SetColor("_BaseColor", c);
                }

                if (_flashLight != null)
                    _flashLight.intensity = _flashPeakIntensity * Mathf.Pow(1f - t, 2.2f);
                return;
            }

            if (now >= _stopMovingAt)
            {
                if (!_headHidden)
                {
                    _headHidden = true;
                    _velocity = Vector3.zero;
                    if (_headRenderer != null) _headRenderer.enabled = false;
                    if (_trailRenderer != null) _trailRenderer.emitting = false;
                }
                return;
            }

            if (_velocity.sqrMagnitude > 0.001f)
            {
                Vector3 step = _velocity * Time.deltaTime;
                if (_collideWithEnvironment)
                {
                    float dist = step.magnitude;
                    if (dist > 0.001f && Physics.Raycast(transform.position, step / dist, out RaycastHit envHit, dist, AirCroftLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        transform.position = envHit.point;
                        _headHidden = true;
                        _velocity = Vector3.zero;
                        _stopMovingAt = now;
                        if (_headRenderer != null) _headRenderer.enabled = false;
                        if (_trailRenderer != null) _trailRenderer.emitting = false;
                        SpawnSparkBurst(envHit.point + envHit.normal * 0.35f, _boltImpactColor, 6, 16f, 0.22f, 0.32f, gravity: 0.35f);
                        AirCroftAudioManager.PlayWorld(AirCroftSfxId.WallSparkImpact, envHit.point, 0.40f, 18f, 320f);
                        return;
                    }
                }
                transform.position += step;
            }

            if (_scaleRate > 0.001f)
                transform.localScale += Vector3.one * (_scaleRate * Time.deltaTime);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                    Destroy(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();
        }
    }
}
