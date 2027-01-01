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
    /// Purely client-side visual flight VFX controller:
    /// - Twin volumetric thruster plumes with standing Mach Shock Diamonds (Phase 16C)
    /// - Exhaust Heat Haze refraction wake cones (Phase 16C)
    /// - G-load / angular-velocity driven Wingtip Condensation Vortices (Phase 16C)
    /// - Afterburner ignition shock-rings, Kamikaze embers, low-hull smoke/sparks & 3D Temporal Anchor beacon
    /// 100% decoupled from FishNet networking and deterministic flight physics.
    /// </summary>
    public class AircraftThrusterVfx : MonoBehaviour
    {
        private const string PlumeMaterialResourcePath  = "VFX/AirCroft_ThrusterPlume";
        private const string VortexMaterialResourcePath = "VFX/AirCroft_WingVortex";
        private const string HazeMaterialResourcePath   = "VFX/AirCroft_HeatHaze";

        private static readonly int PropOuterColor       = Shader.PropertyToID("_OuterColor");
        private static readonly int PropCoreColor        = Shader.PropertyToID("_CoreColor");
        private static readonly int PropDiamondColor     = Shader.PropertyToID("_DiamondColor");
        private static readonly int PropDiamondStrength  = Shader.PropertyToID("_DiamondStrength");
        private static readonly int PropIntensity        = Shader.PropertyToID("_Intensity");
        private static readonly int PropOpacity          = Shader.PropertyToID("_Opacity");
        private static readonly int PropDistortion       = Shader.PropertyToID("_DistortionStrength");

        // Placed right inside the exhaust nozzle mouth so volumetric plasma engulfs the engine exits seamlessly
        [Header("Twin Exhaust Nozzle Sockets (Local to VisualTarget)")]
        [SerializeField] private Vector3 _leftNozzleLocal  = new Vector3(-0.23f, -0.39f, -3.72f);
        [SerializeField] private Vector3 _rightNozzleLocal = new Vector3( 0.23f, -0.39f, -3.72f);

        [Header("Wingtip Condensation Vortex Sockets (Phase 16C)")]
        [SerializeField] private Vector3 _leftWingtipLocal  = new Vector3(-3.98f, -0.13f, -2.43f);
        [SerializeField] private Vector3 _rightWingtipLocal = new Vector3( 3.98f, -0.13f, -2.43f);
        [SerializeField] private float _vortexAngularThreshold = 26f;
        [SerializeField] private float _vortexMaxAngularRate   = 105f;
        [SerializeField] private float _vortexMaxDistance      = 180f;
        [SerializeField] private float _heatHazeMaxDistance    = 120f;

        [Header("Showcase Auto-Demo (Offline Inspection Only)")]
        [SerializeField] private bool _autoStartShowcaseDemo;
        [SerializeField] private ThrusterVisualMode _autoDemoMode = ThrusterVisualMode.Afterburner;
        [SerializeField] private bool _autoDemoHighGVortex = true;

        public void ConfigureNozzles(Vector3 leftLocal, Vector3 rightLocal)
        {
            _leftNozzleLocal = leftLocal;
            _rightNozzleLocal = rightLocal;
        }

        public void ConfigureWingtips(Vector3 leftLocal, Vector3 rightLocal)
        {
            _leftWingtipLocal = leftLocal;
            _rightWingtipLocal = rightLocal;
        }

        public void ConfigureShowcaseAutoDemo(ThrusterVisualMode mode, bool highGVortex)
        {
            _autoStartShowcaseDemo = true;
            _autoDemoMode = mode;
            _autoDemoHighGVortex = highGVortex;
        }

        private static Mesh s_sharedPlumeMesh;
        private static Material s_cachedPlumeTemplate;
        private static Material s_cachedVortexTemplate;
        private static Material s_cachedHazeTemplate;
        private static bool s_templatesLoaded;

        private NetworkAircraft _aircraft;
        private NetworkAircraftHealth _health;
        private NetworkAbilityLoadout _loadout;

        private Transform _plumeRoot;
        private Transform _leftOuter, _leftInner;
        private Transform _rightOuter, _rightInner;
        private Transform _leftHaze, _rightHaze;
        private Material _outerMat;
        private Material _innerMat;
        private Material _hazeMat;

        private TrailRenderer _leftVortexTrail;
        private TrailRenderer _rightVortexTrail;
        private LineRenderer _leftWindVortex;
        private LineRenderer _rightWindVortex;
        private Material _vortexMat;
        private readonly Vector3[] _windPts = new Vector3[14];

        private ParticleSystem _damageSmokePs;
        private ParticleSystem _damageSparksPs;
        private ParticleSystem _kamikazeEmbersPs;
        private Material _smokeMat;
        private Material _sparkMat;

        private GameObject _temporalBeaconGo;
        private Material _beaconMat;

        private ThrusterVisualMode _lastMode = ThrusterVisualMode.Cruise;
        private float _smoothedThrottle = 0.55f;
        private float _smoothedGLoad = 0f;
        private Quaternion _lastSampledRot = Quaternion.identity;
        private bool _hasLastRot;

        // Demo override controls (used by VfxShowcase, PbrShowcase & AssetShowcase without networking)
        private bool _demoOverrideActive;
        private ThrusterVisualMode _demoMode = ThrusterVisualMode.Cruise;
        private float _demoThrottle = 0.6f;
        private bool _demoDamaged;
        private bool _demoTemporalBeacon;
        private Vector3 _demoAnchorPos;
        private bool _demoHighGVortex;
        private bool _demoWindTunnelVortex;

        private void Start()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _health   = GetComponent<NetworkAircraftHealth>();
            _loadout  = GetComponent<NetworkAbilityLoadout>();

            Transform parentTarget = _aircraft != null ? _aircraft.VisualTarget : transform;
            BuildThrusterRig(parentTarget);
            BuildWingtipVortices(parentTarget);
            BuildDamageAndEmberParticles(parentTarget);

            if (_autoStartShowcaseDemo && _aircraft == null)
            {
                SetDemoState(_autoDemoMode, 1.0f, damaged: false, showTemporalBeacon: false, Vector3.zero,
                    highGVortex: _autoDemoHighGVortex, windTunnelVortex: true);
            }
        }

        public void SetDemoState(
            ThrusterVisualMode mode,
            float throttle01,
            bool damaged,
            bool showTemporalBeacon,
            Vector3 anchorWorldPos,
            bool highGVortex = false,
            bool windTunnelVortex = false)
        {
            _demoOverrideActive = true;
            bool becameBoost = mode == ThrusterVisualMode.Afterburner && _demoMode != ThrusterVisualMode.Afterburner;
            _demoMode = mode;
            _demoThrottle = Mathf.Clamp01(throttle01);
            _demoDamaged = damaged;
            _demoTemporalBeacon = showTemporalBeacon;
            _demoAnchorPos = anchorWorldPos;
            _demoHighGVortex = highGVortex;
            _demoWindTunnelVortex = windTunnelVortex;

            if (becameBoost && _plumeRoot != null && _aircraft != null)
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
            float targetGLoad;

            if (_demoOverrideActive)
            {
                mode = _demoMode;
                throttle01 = _demoThrottle;
                isDamaged = _demoDamaged;
                showBeacon = _demoTemporalBeacon;
                beaconPos = _demoAnchorPos;
                targetGLoad = _demoHighGVortex ? 1.0f : 0.0f;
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

                // Purely client-side G-load estimation from visual turn rate + airspeed (zero physics coupling)
                Transform visT = _aircraft.VisualTarget != null ? _aircraft.VisualTarget : transform;
                Quaternion curRot = visT.rotation;
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                float angRate = _hasLastRot ? (Quaternion.Angle(_lastSampledRot, curRot) / dt) : 0f;
                _lastSampledRot = curRot;
                _hasLastRot = true;

                float speedFactor = Mathf.Clamp01(curSpeed / Mathf.Max(25f, maxSpeed * 0.65f));
                float rawG = Mathf.InverseLerp(_vortexAngularThreshold, _vortexMaxAngularRate, angRate) * speedFactor;
                if (mode == ThrusterVisualMode.Kamikaze)
                    rawG = Mathf.Max(rawG, 0.72f);
                else if (mode == ThrusterVisualMode.Afterburner)
                    rawG = Mathf.Max(rawG, 0.25f * speedFactor);

                targetGLoad = (alive && !hiddenEnemy && mode != ThrusterVisualMode.StealthOwner) ? rawG : 0f;
            }

            // Trigger Mach shock-ring pop when kicking into Afterburner!
            if (mode == ThrusterVisualMode.Afterburner && _lastMode != ThrusterVisualMode.Afterburner && !_demoOverrideActive)
                LocalVisualEffectRunner.SpawnPulse(_plumeRoot.TransformPoint(new Vector3(0f, -0.39f, -5.0f)), 24f, 0.26f, new Color(0.25f, 0.92f, 1f));
            _lastMode = mode;

            _smoothedThrottle = Mathf.Lerp(_smoothedThrottle, throttle01, Time.deltaTime * 10f);
            _smoothedGLoad    = Mathf.Lerp(_smoothedGLoad, targetGLoad, Time.deltaTime * (targetGLoad > _smoothedGLoad ? 12f : 5.5f));

            UpdatePlumesAndHeatHaze(mode, _smoothedThrottle);
            UpdateWingtipVortices(mode, _smoothedGLoad);
            UpdateParticles(mode, isDamaged);
            UpdateTemporalBeacon(showBeacon, beaconPos);
        }

        private void UpdatePlumesAndHeatHaze(ThrusterVisualMode mode, float t01)
        {
            bool visible = mode != ThrusterVisualMode.Hidden;
            if (_plumeRoot.gameObject.activeSelf != visible)
                _plumeRoot.gameObject.SetActive(visible);
            if (!visible)
                return;

            float lengthMult    = Mathf.Lerp(2.5f, 5.4f, t01);
            float radiusMult    = Mathf.Lerp(0.36f, 0.54f, t01);
            Color outerCol      = new Color(2.6f, 0.72f, 0.12f, 0.92f);
            Color coreCol       = new Color(3.2f, 2.85f, 2.15f, 1.0f);
            Color diamondCol    = new Color(4.2f, 3.3f, 2.2f, 1.0f);
            float diamondStr    = Mathf.Lerp(0.25f, 0.70f, t01);
            float intensity     = Mathf.Lerp(1.8f, 3.0f, t01);
            float hazeDistort   = Mathf.Lerp(0.0045f, 0.0095f, t01);

            switch (mode)
            {
                case ThrusterVisualMode.Afterburner:
                    lengthMult  = 8.8f;
                    radiusMult  = 0.66f;
                    outerCol    = new Color(0.20f, 1.85f, 3.6f, 0.96f);
                    coreCol     = new Color(2.6f, 3.4f, 4.2f, 1.0f);
                    diamondCol  = new Color(4.8f, 4.9f, 5.2f, 1.0f);
                    diamondStr  = 1.45f;
                    intensity   = 3.6f;
                    hazeDistort = 0.0155f;
                    break;
                case ThrusterVisualMode.Kamikaze:
                    lengthMult  = 9.5f;
                    radiusMult  = 0.76f;
                    outerCol    = new Color(3.9f, 0.82f, 0.08f, 0.98f);
                    coreCol     = new Color(4.6f, 3.4f, 0.95f, 1.0f);
                    diamondCol  = new Color(5.4f, 4.6f, 2.4f, 1.0f);
                    diamondStr  = 1.65f;
                    intensity   = 4.2f;
                    hazeDistort = 0.0185f;
                    break;
                case ThrusterVisualMode.StealthOwner:
                    lengthMult  = Mathf.Lerp(2.2f, 4.0f, t01);
                    radiusMult  = 0.38f;
                    outerCol    = new Color(0.82f, 0.86f, 0.92f, 0.36f);
                    coreCol     = new Color(1.4f, 1.45f, 1.55f, 0.48f);
                    diamondCol  = new Color(1.8f, 1.9f, 2.1f, 1.0f);
                    diamondStr  = 0.20f;
                    intensity   = 1.4f;
                    hazeDistort = 0.0f;
                    break;
            }

            Vector3 outerScale = new Vector3(radiusMult, radiusMult, lengthMult);
            Vector3 innerScale = new Vector3(radiusMult * 0.56f, radiusMult * 0.56f, lengthMult * 0.72f);

            _leftOuter.localScale  = outerScale;
            _rightOuter.localScale = outerScale;
            _leftInner.localScale  = innerScale;
            _rightInner.localScale = innerScale;

            if (_outerMat != null)
            {
                _outerMat.SetColor(PropOuterColor, outerCol);
                _outerMat.SetColor(PropCoreColor, coreCol);
                _outerMat.SetColor(PropDiamondColor, diamondCol);
                _outerMat.SetFloat(PropDiamondStrength, diamondStr * 0.72f);
                _outerMat.SetFloat(PropIntensity, intensity);
            }
            if (_innerMat != null)
            {
                _innerMat.SetColor(PropOuterColor, coreCol);
                _innerMat.SetColor(PropCoreColor, Color.white * 3.8f);
                _innerMat.SetColor(PropDiamondColor, diamondCol);
                _innerMat.SetFloat(PropDiamondStrength, diamondStr);
                _innerMat.SetFloat(PropIntensity, intensity * 1.25f);
            }

            // Exhaust Heat Haze wake cones (automatically culled beyond quality-scaled _heatHazeMaxDistance)
            Camera mainCam = Camera.main;
            float maxHazeDist = _heatHazeMaxDistance * AirCroftGraphicsQuality.VfxDistanceScale;
            bool hazeInRange = hazeDistort > 0.0005f
                && (mainCam == null || (mainCam.transform.position - _plumeRoot.position).sqrMagnitude <= maxHazeDist * maxHazeDist);

            if (_leftHaze != null)
            {
                if (_leftHaze.gameObject.activeSelf != hazeInRange) _leftHaze.gameObject.SetActive(hazeInRange);
                if (_rightHaze.gameObject.activeSelf != hazeInRange) _rightHaze.gameObject.SetActive(hazeInRange);
                if (hazeInRange)
                {
                    Vector3 hazeScale = new Vector3(radiusMult * 1.55f, radiusMult * 1.55f, lengthMult * 1.48f);
                    _leftHaze.localScale  = hazeScale;
                    _rightHaze.localScale = hazeScale;
                    if (_hazeMat != null)
                        _hazeMat.SetFloat(PropDistortion, hazeDistort);
                }
            }
        }

        private void UpdateWingtipVortices(ThrusterVisualMode mode, float gLoad01)
        {
            if (_vortexMat == null)
                return;

            Camera mainCam = Camera.main;
            float maxVortexDist = _vortexMaxDistance * AirCroftGraphicsQuality.VfxDistanceScale;
            bool inRange = mainCam == null
                || (mainCam.transform.position - _plumeRoot.position).sqrMagnitude <= maxVortexDist * maxVortexDist;
            bool allowVortex = mode != ThrusterVisualMode.Hidden && mode != ThrusterVisualMode.StealthOwner && inRange;

            float opacity = allowVortex ? Mathf.Clamp01(gLoad01) * 0.78f : 0f;
            _vortexMat.SetFloat(PropOpacity, opacity);

            // Showcase stationary wind-tunnel condensation ribbons vs live flight TrailRenderers
            bool useWindTunnel = _demoOverrideActive && _demoWindTunnelVortex && allowVortex && gLoad01 > 0.02f;
            bool useLiveTrail  = !_demoWindTunnelVortex && allowVortex && gLoad01 > 0.04f;

            if (_leftVortexTrail != null)
            {
                _leftVortexTrail.emitting = useLiveTrail;
                _rightVortexTrail.emitting = useLiveTrail;
                if (useLiveTrail)
                {
                    float w = Mathf.Lerp(0.14f, 0.52f, gLoad01);
                    _leftVortexTrail.startWidth = w;
                    _rightVortexTrail.startWidth = w;
                }
            }

            if (_leftWindVortex != null)
            {
                if (_leftWindVortex.enabled != useWindTunnel) _leftWindVortex.enabled = useWindTunnel;
                if (_rightWindVortex.enabled != useWindTunnel) _rightWindVortex.enabled = useWindTunnel;
                if (useWindTunnel)
                {
                    UpdateWindTunnelRibbon(_leftWindVortex,  _leftWingtipLocal,  -1f);
                    UpdateWindTunnelRibbon(_rightWindVortex, _rightWingtipLocal,  1f);
                }
            }
        }

        private void UpdateWindTunnelRibbon(LineRenderer lr, Vector3 wingtipLocal, float sideSign)
        {
            float t = Time.time;
            float len = 9.5f;
            int count = _windPts.Length;
            for (int i = 0; i < count; i++)
            {
                float f = i / (float)(count - 1);
                // Subtle realistic vortex roll-up corkscrew curling slightly inward/upward behind each wingtip
                float swirl = f * f * 0.55f;
                float cx = Mathf.Cos(f * 5.2f - t * 6.0f) * 0.14f * f;
                float cy = Mathf.Sin(f * 5.2f - t * 6.0f) * 0.14f * f + swirl * 0.35f;
                _windPts[i] = wingtipLocal + new Vector3(-sideSign * swirl * 0.32f + cx, cy, -f * len);
            }
            lr.positionCount = count;
            lr.SetPositions(_windPts);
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
                if (_beaconMat.HasProperty("_RimColor"))   _beaconMat.SetColor("_RimColor", goldCyan);
                if (_beaconMat.HasProperty("_BaseColor"))  _beaconMat.SetColor("_BaseColor", new Color(1.0f, 0.86f, 0.16f, 0.85f));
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

            EnsureTemplatesLoaded();
            _outerMat = CreateMaterialFrom(s_cachedPlumeTemplate, "AirCroft/ThrusterPlume");
            _innerMat = CreateMaterialFrom(s_cachedPlumeTemplate, "AirCroft/ThrusterPlume");
            _hazeMat  = CreateMaterialFrom(s_cachedHazeTemplate,  "AirCroft/HeatHaze");

            GameObject rootGo = new GameObject("ThrusterPlumes_VFX");
            rootGo.transform.SetParent(parent, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            _plumeRoot = rootGo.transform;

            _leftOuter  = CreateConeChild("LeftPlume_Outer",  _plumeRoot, _leftNozzleLocal,  _outerMat);
            _leftInner  = CreateConeChild("LeftPlume_Inner",  _plumeRoot, _leftNozzleLocal,  _innerMat);
            _rightOuter = CreateConeChild("RightPlume_Outer", _plumeRoot, _rightNozzleLocal, _outerMat);
            _rightInner = CreateConeChild("RightPlume_Inner", _plumeRoot, _rightNozzleLocal, _innerMat);

            if (_hazeMat != null)
            {
                _leftHaze  = CreateConeChild("LeftExhaust_HeatHaze",  _plumeRoot, _leftNozzleLocal  + new Vector3(0f, 0f, -0.35f), _hazeMat);
                _rightHaze = CreateConeChild("RightExhaust_HeatHaze", _plumeRoot, _rightNozzleLocal + new Vector3(0f, 0f, -0.35f), _hazeMat);
            }
        }

        private void BuildWingtipVortices(Transform parent)
        {
            EnsureTemplatesLoaded();
            _vortexMat = CreateMaterialFrom(s_cachedVortexTemplate, "AirCroft/WingVortex");
            if (_vortexMat == null)
                return;

            _vortexMat.SetFloat(PropOpacity, 0f);

            _leftVortexTrail  = CreateVortexTrail("LeftWingtip_Condensation",  parent, _leftWingtipLocal,  _vortexMat);
            _rightVortexTrail = CreateVortexTrail("RightWingtip_Condensation", parent, _rightWingtipLocal, _vortexMat);

            _leftWindVortex  = CreateWindTunnelVortex("LeftWingtip_WindVortex",  parent, _vortexMat);
            _rightWindVortex = CreateWindTunnelVortex("RightWingtip_WindVortex", parent, _vortexMat);
        }

        private static TrailRenderer CreateVortexTrail(string name, Transform parent, Vector3 localPos, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat;
            tr.time = 0.58f;
            tr.minVertexDistance = 0.35f;
            tr.startWidth = 0.32f;
            tr.endWidth = 1.05f; // Expands gently as the vortex core dissipates!
            tr.startColor = new Color(0.95f, 0.98f, 1.0f, 0.95f);
            tr.endColor = new Color(0.90f, 0.95f, 1.0f, 0.0f);
            tr.textureMode = LineTextureMode.Stretch;
            tr.alignment = LineAlignment.View;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            return tr;
        }

        private static LineRenderer CreateWindTunnelVortex(string name, Transform parent, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.sharedMaterial = mat;
            lr.startWidth = 0.24f;
            lr.endWidth = 0.95f;
            lr.startColor = new Color(0.95f, 0.98f, 1.0f, 0.92f);
            lr.endColor = new Color(0.90f, 0.95f, 1.0f, 0.0f);
            lr.textureMode = LineTextureMode.Stretch;
            lr.alignment = LineAlignment.View;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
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

        private static void EnsureTemplatesLoaded()
        {
            if (s_templatesLoaded)
                return;
            s_templatesLoaded = true;
            s_cachedPlumeTemplate  = Resources.Load<Material>(PlumeMaterialResourcePath);
            s_cachedVortexTemplate = Resources.Load<Material>(VortexMaterialResourcePath);
            s_cachedHazeTemplate   = Resources.Load<Material>(HazeMaterialResourcePath);
        }

        private static Material CreateMaterialFrom(Material template, string fallbackShaderName)
        {
            if (template != null)
                return new Material(template);
            Shader sh = Shader.Find(fallbackShaderName);
            return sh != null ? new Material(sh) : null;
        }

        /// <summary>
        /// Open-ended tapered aerodynamic plasma cone pointing along -Z (z = 0 nozzle -> z = -1 tip, uv.y = 0..1).
        /// </summary>
        private static Mesh BuildPlumeConeMesh()
        {
            const int radialSegs = 16;
            const int axialRings = 10; // Higher axial density for crisp Mach shock-diamond expansion pinching
            int vertCount = (axialRings + 1) * (radialSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector3[] norms = new Vector3[vertCount];
            Vector2[] uvs   = new Vector2[vertCount];
            int[] tris = new int[axialRings * radialSegs * 6];

            int vIdx = 0;
            for (int r = 0; r <= axialRings; r++)
            {
                float v = r / (float)axialRings;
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
            if (_hazeMat != null) Destroy(_hazeMat);
            if (_vortexMat != null) Destroy(_vortexMat);
            if (_smokeMat != null) Destroy(_smokeMat);
            if (_sparkMat != null) Destroy(_sparkMat);
            if (_beaconMat != null) Destroy(_beaconMat);
            if (_temporalBeaconGo != null) Destroy(_temporalBeaconGo);
        }
    }
}
