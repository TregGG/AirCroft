using AirCroft.Abilities;
using AirCroft.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirCroft.Aircraft
{
    public enum ThrusterVisualMode
    {
        Cruise = 0,
        Afterburner = 1,
        Kamikaze = 2,
        StealthOwner = 3,
        Hidden = 4
    }

    /// <summary>
    /// Purely visual dynamic twin-engine thruster plumes, afterburner ignition shock-rings,
    /// Kamikaze ember stream, low-hull damage smoke/sparks, and 3D Temporal Anchor world beacon.
    /// Runs automatically on NetworkAircraft and supports direct Demo Mode overrides for VfxShowcase.
    /// </summary>
    public class AircraftThrusterVfx : MonoBehaviour
    {
        private const string PlumeMaterialResourcePath = "VFX/AirCroft_ThrusterPlume";

        // Placed right inside the exhaust nozzle mouth so volumetric plasma engulfs the engine exits seamlessly
        [Header("Twin Exhaust Nozzle Sockets (Local to VisualTarget)")]
        [SerializeField] private Vector3 _leftNozzleLocal  = new Vector3(-0.23f, -0.39f, -3.72f);
        [SerializeField] private Vector3 _rightNozzleLocal = new Vector3( 0.23f, -0.39f, -3.72f);

        public void ConfigureNozzles(Vector3 leftLocal, Vector3 rightLocal)
        {
            _leftNozzleLocal = leftLocal;
            _rightNozzleLocal = rightLocal;
        }

        private static Mesh s_sharedPlumeMesh;
        private static Material s_cachedPlumeTemplate;
        private static bool s_templateLoaded;

        private NetworkAircraft _aircraft;
        private NetworkAircraftHealth _health;
        private NetworkAbilityLoadout _loadout;

        private Transform _plumeRoot;
        private Transform _leftOuter, _leftInner;
        private Transform _rightOuter, _rightInner;
        private Material _outerMat;
        private Material _innerMat;

        private ParticleSystem _damageSmokePs;
        private ParticleSystem _damageSparksPs;
        private ParticleSystem _kamikazeEmbersPs;
        private Material _smokeMat;
        private Material _sparkMat;

        private GameObject _temporalBeaconGo;
        private Material _beaconMat;

        private ThrusterVisualMode _lastMode = ThrusterVisualMode.Cruise;
        private float _smoothedThrottle = 0.55f;

        // Demo override controls (used by VfxShowcase.unity without networking)
        private bool _demoOverrideActive;
        private ThrusterVisualMode _demoMode = ThrusterVisualMode.Cruise;
        private float _demoThrottle = 0.6f;
        private bool _demoDamaged;
        private bool _demoTemporalBeacon;
        private Vector3 _demoAnchorPos;

        private void Start()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _health   = GetComponent<NetworkAircraftHealth>();
            _loadout  = GetComponent<NetworkAbilityLoadout>();

            Transform parentTarget = _aircraft != null ? _aircraft.VisualTarget : transform;
            BuildThrusterRig(parentTarget);
            BuildDamageAndEmberParticles(parentTarget);
        }

        public void SetDemoState(ThrusterVisualMode mode, float throttle01, bool damaged, bool showTemporalBeacon, Vector3 anchorWorldPos)
        {
            _demoOverrideActive = true;
            bool becameBoost = mode == ThrusterVisualMode.Afterburner && _demoMode != ThrusterVisualMode.Afterburner;
            _demoMode = mode;
            _demoThrottle = Mathf.Clamp01(throttle01);
            _demoDamaged = damaged;
            _demoTemporalBeacon = showTemporalBeacon;
            _demoAnchorPos = anchorWorldPos;

            if (becameBoost && _plumeRoot != null)
                LocalVisualEffectRunner.SpawnPulse(_plumeRoot.TransformPoint(new Vector3(0f, -0.39f, -5.0f)), 26f, 0.28f, new Color(0.25f, 0.92f, 1f));
        }

        private void LateUpdate()
        {
            if (_plumeRoot == null)
                return;

            ThrusterVisualMode mode;
            float throttle01;
            bool isDamaged;
            bool showBeacon;
            Vector3 beaconPos;

            if (_demoOverrideActive)
            {
                mode = _demoMode;
                throttle01 = _demoThrottle;
                isDamaged = _demoDamaged;
                showBeacon = _demoTemporalBeacon;
                beaconPos = _demoAnchorPos;
            }
            else
            {
                if (_aircraft == null || !_aircraft.IsSpawned)
                    return;

                bool alive = _health == null || _health.IsAlive;
                bool hiddenEnemy = !alive || (_aircraft.IsStealthed && !_aircraft.IsOwner);
                float maxSpeed = _aircraft.Stats != null ? Mathf.Max(20f, _aircraft.Stats.MaxSpeed) : 115f;
                float minSpeed = _aircraft.Stats != null ? _aircraft.Stats.MinSpeed : 28f;
                float curSpeed = _aircraft.CurrentState.Speed;
                throttle01 = Mathf.Clamp01((curSpeed - minSpeed) / Mathf.Max(1f, maxSpeed - minSpeed));
                bool isBoosting = curSpeed > maxSpeed * 1.12f;

                if (hiddenEnemy)
                    mode = ThrusterVisualMode.Hidden;
                else if (_aircraft.IsKamikazeActive)
                    mode = ThrusterVisualMode.Kamikaze;
                else if (_aircraft.IsStealthed)
                    mode = ThrusterVisualMode.StealthOwner;
                else if (isBoosting)
                    mode = ThrusterVisualMode.Afterburner;
                else
                    mode = ThrusterVisualMode.Cruise;

                isDamaged = alive && !hiddenEnemy && _health != null && _health.MaxHealth > 0f && (_health.CurrentHealth / _health.MaxHealth) < 0.35f;
                showBeacon = alive && _aircraft.IsOwner && _loadout != null && _loadout.HasActiveTemporalAnchor;
                beaconPos = showBeacon ? _loadout.TemporalAnchorPosition : Vector3.zero;
            }

            // Trigger Mach shock-ring pop when kicking into Afterburner!
            if (mode == ThrusterVisualMode.Afterburner && _lastMode != ThrusterVisualMode.Afterburner && !_demoOverrideActive)
                LocalVisualEffectRunner.SpawnPulse(_plumeRoot.TransformPoint(new Vector3(0f, -0.39f, -5.0f)), 24f, 0.26f, new Color(0.25f, 0.92f, 1f));
            _lastMode = mode;

            _smoothedThrottle = Mathf.Lerp(_smoothedThrottle, throttle01, Time.deltaTime * 10f);
            UpdatePlumes(mode, _smoothedThrottle);
            UpdateParticles(mode, isDamaged);
            UpdateTemporalBeacon(showBeacon, beaconPos);
        }

        private void UpdatePlumes(ThrusterVisualMode mode, float t01)
        {
            bool visible = mode != ThrusterVisualMode.Hidden;
            if (_plumeRoot.gameObject.activeSelf != visible)
                _plumeRoot.gameObject.SetActive(visible);
            if (!visible)
                return;

            float lengthMult = Mathf.Lerp(2.4f, 5.2f, t01);
            float radiusMult = Mathf.Lerp(0.36f, 0.54f, t01);
            Color outerCol = new Color(2.6f, 0.72f, 0.12f, 0.92f);
            Color coreCol  = new Color(3.2f, 2.85f, 2.15f, 1.0f);
            float intensity = Mathf.Lerp(1.8f, 3.0f, t01);

            switch (mode)
            {
                case ThrusterVisualMode.Afterburner:
                    lengthMult = 8.6f;
                    radiusMult = 0.66f;
                    outerCol = new Color(0.22f, 1.85f, 3.4f, 0.96f);
                    coreCol  = new Color(2.4f, 3.1f, 3.8f, 1.0f);
                    intensity = 3.6f;
                    break;
                case ThrusterVisualMode.Kamikaze:
                    lengthMult = 9.2f;
                    radiusMult = 0.74f;
                    outerCol = new Color(3.8f, 0.85f, 0.08f, 0.98f);
                    coreCol  = new Color(4.5f, 3.2f, 0.85f, 1.0f);
                    intensity = 4.2f;
                    break;
                case ThrusterVisualMode.StealthOwner:
                    lengthMult = Mathf.Lerp(2.2f, 4.0f, t01);
                    radiusMult = 0.38f;
                    outerCol = new Color(0.82f, 0.86f, 0.92f, 0.36f);
                    coreCol  = new Color(1.4f, 1.45f, 1.55f, 0.48f);
                    intensity = 1.4f;
                    break;
            }

            Vector3 outerScale = new Vector3(radiusMult, radiusMult, lengthMult);
            Vector3 innerScale = new Vector3(radiusMult * 0.56f, radiusMult * 0.56f, lengthMult * 0.68f);

            _leftOuter.localScale  = outerScale;
            _rightOuter.localScale = outerScale;
            _leftInner.localScale  = innerScale;
            _rightInner.localScale = innerScale;

            if (_outerMat != null)
            {
                if (_outerMat.HasProperty("_OuterColor")) _outerMat.SetColor("_OuterColor", outerCol);
                if (_outerMat.HasProperty("_CoreColor"))  _outerMat.SetColor("_CoreColor", coreCol);
                if (_outerMat.HasProperty("_Intensity"))  _outerMat.SetFloat("_Intensity", intensity);
            }
            if (_innerMat != null)
            {
                if (_innerMat.HasProperty("_OuterColor")) _innerMat.SetColor("_OuterColor", coreCol);
                if (_innerMat.HasProperty("_CoreColor"))  _innerMat.SetColor("_CoreColor", Color.white * 3.8f);
                if (_innerMat.HasProperty("_Intensity"))  _innerMat.SetFloat("_Intensity", intensity * 1.25f);
            }
        }

        private void UpdateParticles(ThrusterVisualMode mode, bool isDamaged)
        {
            SetParticleEmitting(_damageSmokePs, isDamaged);
            SetParticleEmitting(_damageSparksPs, isDamaged);
            SetParticleEmitting(_kamikazeEmbersPs, mode == ThrusterVisualMode.Kamikaze);
        }

        private static void SetParticleEmitting(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            ParticleSystem.EmissionModule em = ps.emission;
            if (em.enabled != active) em.enabled = active;
            if (active && !ps.isPlaying) ps.Play();
        }

        private void UpdateTemporalBeacon(bool show, Vector3 worldPos)
        {
            if (!show)
            {
                if (_temporalBeaconGo != null && _temporalBeaconGo.activeSelf)
                    _temporalBeaconGo.SetActive(false);
                return;
            }

            if (_temporalBeaconGo == null)
                CreateTemporalBeaconObject();

            if (!_temporalBeaconGo.activeSelf)
                _temporalBeaconGo.SetActive(true);

            _temporalBeaconGo.transform.position = worldPos + Vector3.up * (Mathf.Sin(Time.time * 2.8f) * 1.1f);
            _temporalBeaconGo.transform.Rotate(Vector3.up, 72f * Time.deltaTime, Space.World);
        }

        private void CreateTemporalBeaconObject()
        {
            _temporalBeaconGo = new GameObject("TemporalAnchor_3DBeacon");

            // Glowing rotating diamond crystal + vertical beacon pillar
            GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = "AnchorDiamond";
            Destroy(crystal.GetComponent<Collider>());
            crystal.transform.SetParent(_temporalBeaconGo.transform, false);
            crystal.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            crystal.transform.localScale = Vector3.one * 3.6f;

            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "AnchorLightPillar";
            Destroy(pillar.GetComponent<Collider>());
            pillar.transform.SetParent(_temporalBeaconGo.transform, false);
            pillar.transform.localScale = new Vector3(0.45f, 18f, 0.45f);

            Shader sh = Shader.Find("AirCroft/Hologram") ?? Shader.Find("AirCroft/ShockwaveRing") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null)
            {
                _beaconMat = new Material(sh);
                Color goldCyan = new Color(0.28f, 3.2f, 3.6f, 0.92f);
                if (_beaconMat.HasProperty("_RimColor"))  _beaconMat.SetColor("_RimColor", goldCyan);
                if (_beaconMat.HasProperty("_BaseColor")) _beaconMat.SetColor("_BaseColor", new Color(1.0f, 0.86f, 0.16f, 0.85f));
                if (_beaconMat.HasProperty("_SweepColor")) _beaconMat.SetColor("_SweepColor", new Color(3.4f, 2.8f, 0.5f, 1f));
                crystal.GetComponent<Renderer>().material = _beaconMat;
                pillar.GetComponent<Renderer>().material = _beaconMat;
            }
            crystal.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            pillar.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildThrusterRig(Transform parent)
        {
            if (s_sharedPlumeMesh == null)
                s_sharedPlumeMesh = BuildPlumeConeMesh();

            _outerMat = CreatePlumeMaterial();
            _innerMat = CreatePlumeMaterial();

            GameObject rootGo = new GameObject("ThrusterPlumes_VFX");
            rootGo.transform.SetParent(parent, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            _plumeRoot = rootGo.transform;

            _leftOuter  = CreateConeChild("LeftPlume_Outer",  _plumeRoot, _leftNozzleLocal,  _outerMat);
            _leftInner  = CreateConeChild("LeftPlume_Inner",  _plumeRoot, _leftNozzleLocal,  _innerMat);
            _rightOuter = CreateConeChild("RightPlume_Outer", _plumeRoot, _rightNozzleLocal, _outerMat);
            _rightInner = CreateConeChild("RightPlume_Inner", _plumeRoot, _rightNozzleLocal, _innerMat);
        }

        private Transform CreateConeChild(string name, Transform parent, Vector3 localPos, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = s_sharedPlumeMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private void BuildDamageAndEmberParticles(Transform parent)
        {
            _smokeMat = LocalVisualEffectRunner.CreateParticleMaterial(isSmoke: true, Color.white);
            _sparkMat = LocalVisualEffectRunner.CreateParticleMaterial(isSmoke: false, new Color(3.6f, 1.35f, 0.25f, 1f));

            // 1. Low-Hull Damage Smoke Stream
            GameObject smokeGo = new GameObject("HullDamageSmoke_VFX");
            smokeGo.transform.SetParent(parent, false);
            smokeGo.transform.localPosition = new Vector3(0f, -0.15f, -3.2f);
            _damageSmokePs = smokeGo.AddComponent<ParticleSystem>();
            var smMain = _damageSmokePs.main;
            smMain.playOnAwake = false;
            smMain.loop = true;
            smMain.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            smMain.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f);
            smMain.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
            smMain.startColor = new Color(0.10f, 0.09f, 0.12f, 0.68f);
            smMain.simulationSpace = ParticleSystemSimulationSpace.World;
            var smEm = _damageSmokePs.emission;
            smEm.rateOverTime = 24f;
            smEm.enabled = false;
            var smSize = _damageSmokePs.sizeOverLifetime;
            smSize.enabled = true;
            smSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 2.1f)));
            var smCol = _damageSmokePs.colorOverLifetime;
            smCol.enabled = true;
            Gradient sg = new Gradient();
            sg.SetKeys(
                new[] { new GradientColorKey(new Color(0.20f, 0.16f, 0.14f), 0f), new GradientColorKey(new Color(0.05f, 0.05f, 0.07f), 1f) },
                new[] { new GradientAlphaKey(0.70f, 0f), new GradientAlphaKey(0f, 1f) });
            smCol.color = sg;
            var smRend = smokeGo.GetComponent<ParticleSystemRenderer>();
            smRend.sharedMaterial = _smokeMat;
            smRend.shadowCastingMode = ShadowCastingMode.Off;

            // 2. Low-Hull Electrical Sparks
            GameObject spkGo = new GameObject("HullDamageSparks_VFX");
            spkGo.transform.SetParent(parent, false);
            spkGo.transform.localPosition = new Vector3(0f, -0.15f, -2.5f);
            _damageSparksPs = spkGo.AddComponent<ParticleSystem>();
            var spMain = _damageSparksPs.main;
            spMain.playOnAwake = false;
            spMain.loop = true;
            spMain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            spMain.startSpeed = new ParticleSystem.MinMaxCurve(10f, 24f);
            spMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            spMain.startColor = new Color(1.0f, 0.62f, 0.15f, 1f);
            spMain.gravityModifier = 0.35f;
            spMain.simulationSpace = ParticleSystemSimulationSpace.World;
            var spEm = _damageSparksPs.emission;
            spEm.rateOverTime = 28f;
            spEm.enabled = false;
            var spShape = _damageSparksPs.shape;
            spShape.shapeType = ParticleSystemShapeType.Cone;
            spShape.angle = 35f;
            spShape.rotation = new Vector3(0f, 180f, 0f);
            var spRend = spkGo.GetComponent<ParticleSystemRenderer>();
            spRend.renderMode = ParticleSystemRenderMode.Stretch;
            spRend.velocityScale = 0.05f;
            spRend.sharedMaterial = _sparkMat;
            spRend.shadowCastingMode = ShadowCastingMode.Off;

            // 3. Kamikaze Overload Fire Embers
            GameObject kamGo = new GameObject("KamikazeEmbers_VFX");
            kamGo.transform.SetParent(parent, false);
            kamGo.transform.localPosition = new Vector3(0f, -0.25f, -4.4f);
            _kamikazeEmbersPs = kamGo.AddComponent<ParticleSystem>();
            var kmMain = _kamikazeEmbersPs.main;
            kmMain.playOnAwake = false;
            kmMain.loop = true;
            kmMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            kmMain.startSpeed = new ParticleSystem.MinMaxCurve(16f, 34f);
            kmMain.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            kmMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.85f, 0.25f), new Color(1.0f, 0.32f, 0.05f));
            kmMain.simulationSpace = ParticleSystemSimulationSpace.World;
            var kmEm = _kamikazeEmbersPs.emission;
            kmEm.rateOverTime = 55f;
            kmEm.enabled = false;
            var kmShape = _kamikazeEmbersPs.shape;
            kmShape.shapeType = ParticleSystemShapeType.Cone;
            kmShape.angle = 24f;
            kmShape.radius = 0.65f;
            kmShape.rotation = new Vector3(0f, 180f, 0f);
            var kmRend = kamGo.GetComponent<ParticleSystemRenderer>();
            kmRend.renderMode = ParticleSystemRenderMode.Stretch;
            kmRend.velocityScale = 0.06f;
            kmRend.sharedMaterial = _sparkMat;
            kmRend.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Material CreatePlumeMaterial()
        {
            if (!s_templateLoaded)
            {
                s_templateLoaded = true;
                s_cachedPlumeTemplate = Resources.Load<Material>(PlumeMaterialResourcePath);
            }
            if (s_cachedPlumeTemplate != null)
                return new Material(s_cachedPlumeTemplate);

            Shader sh = Shader.Find("AirCroft/ThrusterPlume") ?? Shader.Find("Universal Render Pipeline/Unlit");
            return sh != null ? new Material(sh) : null;
        }

        /// <summary>
        /// Open-ended tapered aerodynamic plasma cone pointing along -Z (z = 0 nozzle -> z = -1 tip, uv.y = 0..1).
        /// </summary>
        private static Mesh BuildPlumeConeMesh()
        {
            const int radialSegs = 16;
            const int axialRings = 6;
            int vertCount = (axialRings + 1) * (radialSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector3[] norms = new Vector3[vertCount];
            Vector2[] uvs   = new Vector2[vertCount];
            int[] tris = new int[axialRings * radialSegs * 6];

            int vIdx = 0;
            for (int r = 0; r <= axialRings; r++)
            {
                float v = r / (float)axialRings; // 0 = nozzle exit, 1 = flame tip
                // Bulges slightly right outside nozzle, then tapers smoothly to a razor point!
                float radius = Mathf.Sin((1f - v) * Mathf.PI * 0.5f) * (1f + 0.18f * Mathf.Sin(v * Mathf.PI));
                radius = Mathf.Max(0.02f, radius);
                float z = -v;

                for (int s = 0; s <= radialSegs; s++)
                {
                    float u = s / (float)radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang);
                    float sy = Mathf.Sin(ang);
                    verts[vIdx] = new Vector3(cx * radius, sy * radius, z);
                    norms[vIdx] = new Vector3(cx, sy, 0.25f).normalized;
                    uvs[vIdx]   = new Vector2(u, v);
                    vIdx++;
                }
            }

            int tIdx = 0;
            int stride = radialSegs + 1;
            for (int r = 0; r < axialRings; r++)
            {
                for (int s = 0; s < radialSegs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris[tIdx++] = i0; tris[tIdx++] = i2; tris[tIdx++] = i1;
                    tris[tIdx++] = i1; tris[tIdx++] = i2; tris[tIdx++] = i3;
                }
            }

            Mesh m = new Mesh { name = "ProceduralThrusterPlumeCone" };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        private void OnDestroy()
        {
            if (_outerMat != null) Destroy(_outerMat);
            if (_innerMat != null) Destroy(_innerMat);
            if (_smokeMat != null) Destroy(_smokeMat);
            if (_sparkMat != null) Destroy(_sparkMat);
            if (_beaconMat != null) Destroy(_beaconMat);
            if (_temporalBeaconGo != null) Destroy(_temporalBeaconGo);
        }
    }
}
