using System.Collections;
using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.UI
{
    /// <summary>
    /// Interactive Play-Mode VFX Testing Lab for Assets/Scenes/VfxShowcase.unity.
    /// Provides clean on-screen buttons + number keys (1-9) to trigger every Phase 6C thruster state,
    /// explosion, weapon burst, and signature ability VFX on demand. Right-drag to orbit, Scroll to zoom.
    /// </summary>
    public class VfxShowcaseController : MonoBehaviour
    {
        [SerializeField] private Transform _demoJetRoot;
        [SerializeField] private Transform _targetDummyRoot;
        [SerializeField] private Camera _orbitCamera;
        [SerializeField] private Material _stealthMaterial;
        [SerializeField] private Material _kamikazeMaterial;

        private AircraftThrusterVfx _thrusterVfx;
        private Renderer[] _jetRenderers;
        private Material[][] _originalJetMats;

        private ThrusterVisualMode _currentMode = ThrusterVisualMode.Cruise;
        private float _throttle = 0.65f;
        private bool _damaged;
        private bool _temporalBeacon;
        private string _lastEvent = "READY // Click any button or press 1-9";
        private Vector2 _panelScroll;

        // Orbit Camera state (Right-Drag orbits so Left-Clicking UI buttons never moves camera!)
        private Vector3 _camTarget = new Vector3(0f, 3.5f, 12f);
        private float _camDist = 42f;
        private float _camYaw = -34f;
        private float _camPitch = 20f;

        private GUIStyle _panelStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _btnStyle;
        private GUIStyle _activeBtnStyle;
        private GUIStyle _statusStyle;
        private Texture2D _panelBgTex;
        private Texture2D _btnBgTex;
        private Texture2D _btnActiveTex;
        private Texture2D _whitePixelTex;

        // Live Phase 6C.3 HUD Visor FX preview state in VfxShowcase.unity!
        private bool _previewHudFx = true;
        private float _empArcs01;
        private float _warpSnap01;
        private Color _warpColor = new Color(0.36f, 0.96f, 1f);
        private float _chronoRewind01;
        private float _cobraGForce01;
        private float _weaponKick01;
        private Color _weaponColor = new Color(0.36f, 0.96f, 1f);
        private float _blastGlare01;
        private Color _blastColor = new Color(1f, 0.45f, 0.12f);
        private float _cyberHack01;

        private void OnEnable()
        {
            LocalVisualEffectRunner.VisorFxTriggered += HandleShowcaseVisorFx;
        }

        private void OnDisable()
        {
            LocalVisualEffectRunner.VisorFxTriggered -= HandleShowcaseVisorFx;
        }

        private void HandleShowcaseVisorFx(HudVisorFxKind kind, Vector3 worldPos, Color color, float radius)
        {
            switch (kind)
            {
                case HudVisorFxKind.EmpArcs:       _empArcs01 = 1f; break;
                case HudVisorFxKind.WarpSnap:      _warpSnap01 = 1f; _warpColor = color; break;
                case HudVisorFxKind.ChronoRewind:  _chronoRewind01 = 1f; break;
                case HudVisorFxKind.CobraGForce:   _cobraGForce01 = 1f; break;
                case HudVisorFxKind.WeaponKick:    _weaponKick01 = 1f; _weaponColor = color; break;
                case HudVisorFxKind.BlastGlare:    _blastGlare01 = 0.85f; _blastColor = color; break;
                case HudVisorFxKind.CyberHack:     _cyberHack01 = 1f; break;
            }
        }

        private void Start()
        {
            if (_orbitCamera == null)
                _orbitCamera = Camera.main;

            if (_demoJetRoot != null)
            {
                _thrusterVfx = _demoJetRoot.GetComponent<AircraftThrusterVfx>();
                if (_thrusterVfx == null)
                    _thrusterVfx = _demoJetRoot.gameObject.AddComponent<AircraftThrusterVfx>();

                // Cache original jet hull renderers (excluding LineRenderer trails and thruster cones)
                Renderer[] all = _demoJetRoot.GetComponentsInChildren<Renderer>(true);
                List<Renderer> hull = new List<Renderer>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] is LineRenderer || all[i] is TrailRenderer || all[i] is ParticleSystemRenderer)
                        continue;
                    if (all[i].transform.IsChildOf(_demoJetRoot) && all[i].name.Contains("Plume"))
                        continue;
                    hull.Add(all[i]);
                }
                _jetRenderers = hull.ToArray();
                _originalJetMats = new Material[_jetRenderers.Length][];
                for (int i = 0; i < _jetRenderers.Length; i++)
                    _originalJetMats[i] = _jetRenderers[i].sharedMaterials;
            }

            if (_stealthMaterial == null)  _stealthMaterial  = Resources.Load<Material>("VFX/AirCroft_StealthCloak");
            if (_kamikazeMaterial == null) _kamikazeMaterial = Resources.Load<Material>("VFX/AirCroft_Kamikaze");

            ApplyDemoJetState();
            UpdateCameraTransform();
        }

        private void Update()
        {
            // Gently hover demo jet & target dummy for lifelike look
            if (_demoJetRoot != null)
            {
                Vector3 p = _demoJetRoot.position;
                p.y = 4.0f + Mathf.Sin(Time.time * 1.5f) * 0.25f;
                _demoJetRoot.position = p;
            }
            if (_targetDummyRoot != null)
            {
                Vector3 tp = _targetDummyRoot.position;
                tp.y = 4.5f + Mathf.Cos(Time.time * 1.3f) * 0.35f;
                _targetDummyRoot.position = tp;
            }

            HandleCameraInput();
            HandleHotkeys();

            float dt = Time.unscaledDeltaTime;
            _empArcs01      = Mathf.MoveTowards(_empArcs01,      0f, dt * 1.35f);
            _warpSnap01     = Mathf.MoveTowards(_warpSnap01,     0f, dt * 3.1f);
            _chronoRewind01 = Mathf.MoveTowards(_chronoRewind01, 0f, dt * 2.1f);
            _cobraGForce01  = Mathf.MoveTowards(_cobraGForce01,  0f, dt * 2.4f);
            _weaponKick01   = Mathf.MoveTowards(_weaponKick01,   0f, dt * 6.5f);
            _blastGlare01   = Mathf.MoveTowards(_blastGlare01,   0f, dt * 2.6f);
            _cyberHack01    = Mathf.MoveTowards(_cyberHack01,    0f, dt * 1.9f);
        }

        private void HandleCameraInput()
        {
            if (_orbitCamera == null) return;
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _camYaw += delta.x * 0.28f;
                    _camPitch = Mathf.Clamp(_camPitch - delta.y * 0.28f, 4f, 75f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _camDist = Mathf.Clamp(_camDist - Mathf.Sign(scroll) * 3.5f, 10f, 140f);
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(_orbitCamera.transform.forward, Vector3.up).normalized;
                Vector3 right = Vector3.ProjectOnPlane(_orbitCamera.transform.right, Vector3.up).normalized;
                Vector3 move = Vector3.zero;
                if (kb.wKey.isPressed) move += fwd;
                if (kb.sKey.isPressed) move -= fwd;
                if (kb.dKey.isPressed) move += right;
                if (kb.aKey.isPressed) move -= right;
                if (move.sqrMagnitude > 0.01f)
                    _camTarget += move.normalized * (24f * Time.deltaTime);
            }

            UpdateCameraTransform();
        }

        private void UpdateCameraTransform()
        {
            if (_orbitCamera == null) return;
            Quaternion rot = Quaternion.Euler(_camPitch, _camYaw, 0f);
            _orbitCamera.transform.position = _camTarget - (rot * Vector3.forward) * _camDist;
            _orbitCamera.transform.rotation = rot;
        }

        private void HandleHotkeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) SetJetMode(ThrusterVisualMode.Cruise, 0.65f, "CRUISE THRUSTERS");
            if (kb.digit2Key.wasPressedThisFrame) SetJetMode(ThrusterVisualMode.Afterburner, 1.0f, "AFTERBURNER BOOST");
            if (kb.digit3Key.wasPressedThisFrame) SetJetMode(ThrusterVisualMode.Kamikaze, 1.0f, "KAMIKAZE OVERDRIVE");
            if (kb.digit4Key.wasPressedThisFrame) SetJetMode(ThrusterVisualMode.StealthOwner, 0.55f, "STEALTH CLOAK");
            if (kb.digit5Key.wasPressedThisFrame) { _damaged = !_damaged; ApplyDemoJetState(); _lastEvent = _damaged ? "LOW-HP DAMAGE SMOKE ON" : "DAMAGE SMOKE OFF"; }
            if (kb.digit6Key.wasPressedThisFrame) { _temporalBeacon = !_temporalBeacon; ApplyDemoJetState(); _lastEvent = _temporalBeacon ? "TEMPORAL ANCHOR 3D BEACON ON" : "TEMPORAL BEACON OFF"; }
            if (kb.digit7Key.wasPressedThisFrame) TriggerAircraftKillExplosion();
            if (kb.digit8Key.wasPressedThisFrame) TriggerRailgunBeam();
            if (kb.digit9Key.wasPressedThisFrame) TriggerEmpNova();
        }

        private Vector3 JetPos    => _demoJetRoot != null ? _demoJetRoot.position : new Vector3(0f, 4f, -8f);
        private Vector3 TargetPos => _targetDummyRoot != null ? _targetDummyRoot.position : new Vector3(0f, 4.5f, 46f);
        private Vector3 AnchorPos => JetPos + new Vector3(-16f, 2f, -10f);

        private void SetJetMode(ThrusterVisualMode mode, float throttle, string label)
        {
            _currentMode = mode;
            _throttle = throttle;
            _lastEvent = label;
            ApplyDemoJetState();
        }

        private void ApplyDemoJetState()
        {
            if (_thrusterVfx != null)
                _thrusterVfx.SetDemoState(_currentMode, _throttle, _damaged, _temporalBeacon, AnchorPos);

            // Swap hull shader material to match Kamikaze / Stealth / Normal
            if (_jetRenderers != null && _originalJetMats != null)
            {
                Material overrideMat = _currentMode == ThrusterVisualMode.Kamikaze ? _kamikazeMaterial
                    : (_currentMode == ThrusterVisualMode.StealthOwner ? _stealthMaterial : null);

                for (int i = 0; i < _jetRenderers.Length; i++)
                {
                    if (_jetRenderers[i] == null) continue;
                    if (overrideMat == null)
                    {
                        _jetRenderers[i].sharedMaterials = _originalJetMats[i];
                    }
                    else
                    {
                        Material[] arr = new Material[_originalJetMats[i].Length];
                        for (int k = 0; k < arr.Length; k++) arr[k] = overrideMat;
                        _jetRenderers[i].sharedMaterials = arr;
                    }
                }
            }
        }

        // --- VFX Trigger Actions ---
        private void TriggerAircraftKillExplosion()
        {
            LocalVisualEffectRunner.SpawnExplosion(TargetPos, 24f, new Color(1f, 0.42f, 0.1f), withSmoke: true);
            _lastEvent = "AIRCRAFT KILL EXPLOSION (Core + PointLight + Fresnel + Rings + Sparks + Smoke)";
        }

        private void TriggerKamikazeNuke()
        {
            LocalVisualEffectRunner.SpawnExplosion(TargetPos, 54f, new Color(1f, 0.34f, 0.05f), withSmoke: true);
            _lastEvent = "KAMIKAZE DETONATION (Massive Solar-Orange Blast)";
        }

        private void TriggerMissileExplosion(Color col, string label)
        {
            LocalVisualEffectRunner.SpawnExplosion(TargetPos + Random.insideUnitSphere * 3f, 15f, col, withSmoke: true);
            _lastEvent = label;
        }

        private void TriggerShockEmpImpact()
        {
            LocalVisualEffectRunner.SpawnShockImpact(TargetPos, 24f, new Color(0.22f, 0.94f, 1f));
            _lastEvent = "SHOCK ROCKET STUN IMPACT (Compact 5-Arc Electric Zap)";
        }

        private void TriggerEmpNova()
        {
            LocalVisualEffectRunner.SpawnEmpShockwave(JetPos, 78f, new Color(0.24f, 0.94f, 1f));
            _lastEvent = "EMP NOVA LIGHTNING STORM (10 Crackling 3D Bolts + 3 Wavefront Rings)";
        }

        private void TriggerMissileLaunchDemo(Color col, bool heavy, bool dualPylon, string label)
        {
            if (dualPylon)
            {
                StartCoroutine(FireSwarmLaunchDemoRoutine(col));
            }
            else
            {
                Vector3 pylon = JetPos + new Vector3(-1.90f, -0.26f, -0.55f);
                LocalVisualEffectRunner.SpawnMissileLaunch(pylon, Vector3.forward, col, heavy);
            }
            _lastEvent = label;
        }

        private IEnumerator FireSwarmLaunchDemoRoutine(Color col)
        {
            for (int i = 0; i < 4; i++)
            {
                float side = (i % 2 == 0) ? -1.90f : 1.90f;
                Vector3 pylon = JetPos + new Vector3(side, -0.26f, -0.55f);
                LocalVisualEffectRunner.SpawnMissileLaunch(pylon, Vector3.forward, col, isHeavy: false);
                yield return new WaitForSeconds(0.11f);
            }
        }

        private void TriggerRailgunBeam()
        {
            Vector3 origin = JetPos + Vector3.forward * 4.5f;
            Vector3 dir = (TargetPos - origin).normalized;
            LocalVisualEffectRunner.SpawnRailgunBeam(origin, dir, 140f, new Color(0.28f, 0.96f, 1f));
            LocalVisualEffectRunner.SpawnExplosion(TargetPos, 11f, new Color(0.28f, 0.96f, 1f), withSmoke: false);
            _lastEvent = "RAILGUN PLASMA BEAM + 4 RECOIL RINGS";
        }

        private void TriggerPhaseBlink()
        {
            LocalVisualEffectRunner.SpawnPhaseBlink(JetPos, JetPos + Vector3.forward * 34f, new Color(0.25f, 0.92f, 1f), new Color(0.65f, 0.38f, 1f));
            _lastEvent = "PHASE BLINK (Space-Tear Streak + 3 Phase-Echo Rings)";
        }

        private void TriggerSpatialSwitch()
        {
            LocalVisualEffectRunner.SpawnSpatialSwitch(JetPos, TargetPos, new Color(0.22f, 0.96f, 1f), new Color(1f, 0.22f, 0.56f));
            _lastEvent = "SPATIAL SWITCH (Dual Braided Quantum Tether + Twin Rifts)";
        }

        private void TriggerTemporalRewind()
        {
            _temporalBeacon = true;
            ApplyDemoJetState();
            LocalVisualEffectRunner.SpawnTemporalRewind(JetPos, AnchorPos, new Color(1f, 0.85f, 0.22f), new Color(0.24f, 0.96f, 1f));
            _lastEvent = "TEMPORAL ANCHOR REWIND (Chrono-Ribbon + Receding Rings)";
        }

        private void TriggerCobraTurn()
        {
            LocalVisualEffectRunner.SpawnCobraVortex(JetPos, Vector3.forward, Vector3.up, new Color(0.32f, 0.92f, 1f));
            _lastEvent = "COBRA TURN (High-G Vapor Shear Cone + Twin Wing Vortex Rings)";
        }

        private void TriggerOverdriveSurge()
        {
            SetJetMode(ThrusterVisualMode.Afterburner, 1.0f, "OVERDRIVE ULTIMATE (Triple Mach Sonic-Boom Rings)");
            LocalVisualEffectRunner.SpawnOverdriveSurge(JetPos, Vector3.forward, new Color(0.72f, 0.32f, 1f));
        }

        private void TriggerCloakWave()
        {
            SetJetMode(ThrusterVisualMode.StealthOwner, 0.55f, "STEALTH CLOAK (Silver Optical Refraction Wave)");
            LocalVisualEffectRunner.SpawnCloakWave(JetPos, new Color(0.88f, 0.94f, 1f));
        }

        private void TriggerHackingDroneBreach()
        {
            LocalVisualEffectRunner.SpawnCyberHack(TargetPos, 24f, new Color(0.92f, 0.24f, 1f));
            _lastEvent = "HACKING DRONE BREACH (Magenta Glitch Dome + Data Sparks)";
        }

        private void TriggerHoloMaterialize()
        {
            LocalVisualEffectRunner.SpawnHoloDeploy(JetPos, Vector3.forward, new Color(0.28f, 0.96f, 1f), fanCount: 2);
            _lastEvent = "HOLO-CLONE & PHANTOM SQUADRON (Fan-Out Scan Beams)";
        }

        private void TriggerAutocannonBurst()
        {
            StartCoroutine(FireAutocannonBurstRoutine());
            _lastEvent = "AUTOCANNON 6-ROUND BURST (Muzzle Flashes + Blooming Tracers)";
        }

        private IEnumerator FireAutocannonBurstRoutine()
        {
            for (int i = 0; i < 6; i++)
            {
                float side = (i % 2 == 0) ? -1.0f : 1.0f;
                Vector3 muzzle = JetPos + new Vector3(side * 0.95f, -0.1f, 3.8f);
                Vector3 dir = ((TargetPos + Random.insideUnitSphere * 1.6f) - muzzle).normalized;
                LocalVisualEffectRunner.SpawnMuzzleFlash(muzzle, dir, new Color(1f, 0.85f, 0.3f), 1.4f);
                LocalVisualEffectRunner.SpawnTracerBolt(muzzle + dir * 1.5f, dir, 220f, 0.28f,
                    new Vector3(0.25f, 0.25f, 6.2f), new Color(1f, 0.96f, 0.58f), new Color(1f, 0.45f, 0.08f), 0.45f, 0.05f);
                yield return new WaitForSeconds(0.085f);
            }
            LocalVisualEffectRunner.SpawnPulse(TargetPos, 16f, 0.22f, new Color(1f, 0.72f, 0.22f));
        }

        // =========================================================================
        // CLEAN CYBERPUNK ON-SCREEN TEST BUTTONS (Play Mode)
        // =========================================================================
        private void EnsureGuiStyles()
        {
            if (_panelStyle != null) return;

            _panelBgTex   = MakeSolidTex(new Color(0.04f, 0.05f, 0.09f, 0.86f));
            _btnBgTex     = MakeSolidTex(new Color(0.10f, 0.13f, 0.22f, 0.92f));
            _btnActiveTex = MakeSolidTex(new Color(0.08f, 0.48f, 0.58f, 0.96f));
            _whitePixelTex = MakeSolidTex(Color.white);

            _panelStyle = new GUIStyle(GUI.skin.box) { normal = { background = _panelBgTex }, padding = new RectOffset(10, 10, 10, 10) };
            _headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.28f, 0.96f, 1f) } };
            _btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 5, 5), normal = { background = _btnBgTex, textColor = Color.white }, hover = { background = _btnActiveTex, textColor = Color.white } };
            _activeBtnStyle = new GUIStyle(_btnStyle) { fontStyle = FontStyle.Bold, normal = { background = _btnActiveTex, textColor = Color.white } };
            _statusStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = new Color(1f, 0.90f, 0.24f) } };
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, c);
            tex.Apply();
            return tex;
        }

        private void OnGUI()
        {
            EnsureGuiStyles();
            if (_previewHudFx)
                DrawShowcaseVisorOverlay();

            GUILayout.BeginArea(new Rect(14, 14, 290, Screen.height - 28), _panelStyle);
            GUILayout.Label("AIRCROFT // PHASE 6C VFX LAB", _headerStyle);
            GUILayout.Label("Right-Drag: Orbit | Scroll: Zoom | WASD: Pan", GUI.skin.label);
            if (GUILayout.Button(_previewHudFx ? "HUD Visor FX Preview: ON" : "HUD Visor FX Preview: OFF", _previewHudFx ? _activeBtnStyle : _btnStyle))
                _previewHudFx = !_previewHudFx;
            GUILayout.Space(4);
            _panelScroll = GUILayout.BeginScrollView(_panelScroll);

            GUILayout.Label("JET THRUSTERS & HULL STATES", _headerStyle);
            if (GUILayout.Button("[1] Cruise Thrusters", _currentMode == ThrusterVisualMode.Cruise ? _activeBtnStyle : _btnStyle))
                SetJetMode(ThrusterVisualMode.Cruise, 0.65f, "CRUISE THRUSTERS");
            if (GUILayout.Button("[2] Afterburner Boost (Cyan)", _currentMode == ThrusterVisualMode.Afterburner ? _activeBtnStyle : _btnStyle))
                SetJetMode(ThrusterVisualMode.Afterburner, 1.0f, "AFTERBURNER BOOST");
            if (GUILayout.Button("[3] Kamikaze Overdrive Fire", _currentMode == ThrusterVisualMode.Kamikaze ? _activeBtnStyle : _btnStyle))
                SetJetMode(ThrusterVisualMode.Kamikaze, 1.0f, "KAMIKAZE OVERDRIVE");
            if (GUILayout.Button("[4] Stealth Cloak Plumes", _currentMode == ThrusterVisualMode.StealthOwner ? _activeBtnStyle : _btnStyle))
                SetJetMode(ThrusterVisualMode.StealthOwner, 0.55f, "STEALTH CLOAK");
            if (GUILayout.Button(_damaged ? "[5] Damage Smoke & Sparks: ON" : "[5] Damage Smoke & Sparks: OFF", _damaged ? _activeBtnStyle : _btnStyle))
            { _damaged = !_damaged; ApplyDemoJetState(); _lastEvent = _damaged ? "LOW-HP DAMAGE SMOKE ON" : "DAMAGE SMOKE OFF"; }
            if (GUILayout.Button(_temporalBeacon ? "[6] Temporal Anchor Beacon: ON" : "[6] Temporal Anchor Beacon: OFF", _temporalBeacon ? _activeBtnStyle : _btnStyle))
            { _temporalBeacon = !_temporalBeacon; ApplyDemoJetState(); _lastEvent = _temporalBeacon ? "TEMPORAL ANCHOR 3D BEACON ON" : "TEMPORAL BEACON OFF"; }

            GUILayout.Space(8);
            GUILayout.Label("EXPLOSIONS & WEAPONS", _headerStyle);
            if (GUILayout.Button("[7] Aircraft Kill Explosion", _btnStyle)) TriggerAircraftKillExplosion();
            if (GUILayout.Button("Kamikaze Nuclear Detonation", _btnStyle)) TriggerKamikazeNuke();
            if (GUILayout.Button("Homing Missile Blast (Amber)", _btnStyle)) TriggerMissileExplosion(new Color(1f, 0.36f, 0.14f), "HOMING MISSILE DETONATION");
            if (GUILayout.Button("Swarm Missile Blast (Magenta)", _btnStyle)) TriggerMissileExplosion(new Color(1f, 0.22f, 0.78f), "MISSILE SWARM DETONATION");
            if (GUILayout.Button("Shock Rocket Stun Impact", _btnStyle)) TriggerShockEmpImpact();
            if (GUILayout.Button("Autocannon 6-Round Burst", _btnStyle)) TriggerAutocannonBurst();

            GUILayout.Space(6);
            GUILayout.Label("MISSILE FIRING / LAUNCH VFX", _headerStyle);
            if (GUILayout.Button("Fire: Homing Missile (Heavy)", _btnStyle)) TriggerMissileLaunchDemo(new Color(1f, 0.36f, 0.14f), true, false, "MISSILE LAUNCH: HOMING (Backblast + Ignition Rail)");
            if (GUILayout.Button("Fire: Missile Swarm Barrage", _btnStyle)) TriggerMissileLaunchDemo(new Color(1f, 0.24f, 0.78f), false, true, "MISSILE LAUNCH: SWARM 4x DUAL-PYLON BARRAGE");
            if (GUILayout.Button("Fire: Shock EMP Cruise", _btnStyle)) TriggerMissileLaunchDemo(new Color(0.22f, 0.94f, 1f), true, false, "MISSILE LAUNCH: SHOCK EMP CRUISE");
            if (GUILayout.Button("Fire: Manual Cruise (Emerald)", _btnStyle)) TriggerMissileLaunchDemo(new Color(0.26f, 0.96f, 0.46f), true, false, "MISSILE LAUNCH: MANUAL CRUISE");
            if (GUILayout.Button("Fire: Rocket Salvo Volley", _btnStyle)) TriggerMissileLaunchDemo(new Color(1f, 0.62f, 0.18f), false, true, "MISSILE LAUNCH: ROCKET SALVO VOLLEY");

            GUILayout.Space(6);
            GUILayout.Label("SIGNATURE ABILITY VFX", _headerStyle);
            if (GUILayout.Button("[8] Railgun Plasma Beam", _btnStyle)) TriggerRailgunBeam();
            if (GUILayout.Button("[9] EMP Nova Shockwave", _btnStyle)) TriggerEmpNova();
            if (GUILayout.Button("Cobra Turn Vapor Vortex", _btnStyle)) TriggerCobraTurn();
            if (GUILayout.Button("Phase Blink Warp Streak", _btnStyle)) TriggerPhaseBlink();
            if (GUILayout.Button("Spatial Switch Quantum Tether", _btnStyle)) TriggerSpatialSwitch();
            if (GUILayout.Button("Temporal Rewind Chrono-Trail", _btnStyle)) TriggerTemporalRewind();
            if (GUILayout.Button("Overdrive Sonic Boom Surge", _btnStyle)) TriggerOverdriveSurge();
            if (GUILayout.Button("Stealth Optical Cloak Wave", _btnStyle)) TriggerCloakWave();
            if (GUILayout.Button("Hacking Drone Cyber Breach", _btnStyle)) TriggerHackingDroneBreach();
            if (GUILayout.Button("Holo-Clone / Phantom Fan-Out", _btnStyle)) TriggerHoloMaterialize();

            GUILayout.EndScrollView();
            GUILayout.Space(4);
            GUILayout.Label(_lastEvent, _statusStyle);

            GUILayout.EndArea();
        }

        private void DrawShowcaseVisorOverlay()
        {
            if (_whitePixelTex == null) return;
            float w = Screen.width, h = Screen.height;
            Color prev = GUI.color;

            // Continuous Kamikaze amber edge ticks / Stealth silver perimeter / Afterburner cyan streaks
            if (_currentMode == ThrusterVisualMode.Kamikaze)
            {
                float p = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 14f);
                GUI.color = new Color(1f, 0.45f, 0.08f, 0.42f * p);
                for (int i = 0; i < 6; i++)
                {
                    float y = h * (0.20f + i * 0.12f);
                    GUI.DrawTexture(new Rect(w - 22f, y, 14f, 4f), _whitePixelTex);
                    GUI.DrawTexture(new Rect(312f, y, 14f, 4f), _whitePixelTex);
                }
            }
            else if (_currentMode == ThrusterVisualMode.StealthOwner)
            {
                GUI.color = new Color(0.92f, 0.95f, 0.98f, 0.24f);
                GUI.DrawTexture(new Rect(0, 4, w, 2), _whitePixelTex);
                GUI.DrawTexture(new Rect(0, h - 6, w, 2), _whitePixelTex);
                GUI.DrawTexture(new Rect(w - 6, 4, 2, h - 8), _whitePixelTex);
            }
            else if (_currentMode == ThrusterVisualMode.Afterburner)
            {
                GUI.color = new Color(0.32f, 0.94f, 1f, 0.28f);
                for (int i = 0; i < 7; i++)
                {
                    float ph = (Time.unscaledTime * 3.8f + i * 0.31f) % 1f;
                    float y = h * (0.14f + i * 0.12f);
                    GUI.DrawTexture(new Rect(w - 64f - ph * 18f, y, 42f, 2f), _whitePixelTex);
                }
            }

            // One-shot peripheral HUD visor reactions (EMP arcs, Warp snap, Chrono sweep, Cobra G, Weapon kick, Blast glare, Hack)
            if (_empArcs01 > 0.03f)
            {
                GUI.color = new Color(0.30f, 0.96f, 1f, _empArcs01 * 0.65f);
                for (int i = 0; i < 6; i++)
                {
                    float y = h * (0.08f + ((Mathf.Sin(Time.unscaledTime * 48f + i * 7.3f) * 0.5f + 0.5f) * 0.84f));
                    GUI.DrawTexture(new Rect(w - 140f, y, 130f, 2f), _whitePixelTex);
                    GUI.DrawTexture(new Rect(310f, y + 4f, 110f, 2f), _whitePixelTex);
                }
            }
            if (_warpSnap01 > 0.03f)
            {
                GUI.color = new Color(_warpColor.r, _warpColor.g, _warpColor.b, _warpSnap01 * 0.45f);
                float band = Mathf.Lerp(12f, 60f, _warpSnap01);
                GUI.DrawTexture(new Rect(0, 0, w, band * 0.3f), _whitePixelTex);
                GUI.DrawTexture(new Rect(0, h - band * 0.3f, w, band * 0.3f), _whitePixelTex);
                GUI.DrawTexture(new Rect(w - band, 0, band, h), _whitePixelTex);
            }
            if (_chronoRewind01 > 0.03f)
            {
                float sy = h * _chronoRewind01;
                GUI.color = new Color(1f, 0.88f, 0.18f, _chronoRewind01 * 0.25f);
                GUI.DrawTexture(new Rect(0, sy - 10f, w, 20f), _whitePixelTex);
                GUI.color = new Color(0.35f, 0.96f, 1f, _chronoRewind01 * 0.72f);
                GUI.DrawTexture(new Rect(0, sy, w, 2.5f), _whitePixelTex);
            }
            if (_cobraGForce01 > 0.03f)
            {
                float inset = Mathf.Lerp(14f, 70f, _cobraGForce01);
                GUI.color = new Color(0.32f, 0.95f, 1f, _cobraGForce01 * 0.52f);
                GUI.DrawTexture(new Rect(315f + inset, h * 0.35f, 4f, h * 0.30f), _whitePixelTex);
                GUI.DrawTexture(new Rect(w - inset - 14f, h * 0.35f, 4f, h * 0.30f), _whitePixelTex);
            }
            if (_weaponKick01 > 0.03f)
            {
                float kr = Mathf.Lerp(18f, 40f, 1f - _weaponKick01);
                GUI.color = new Color(_weaponColor.r, _weaponColor.g, _weaponColor.b, _weaponKick01 * 0.65f);
                GUI.DrawTexture(new Rect(w * 0.5f - kr - 12f, h * 0.5f - 2f, 12f, 4f), _whitePixelTex);
                GUI.DrawTexture(new Rect(w * 0.5f + kr, h * 0.5f - 2f, 12f, 4f), _whitePixelTex);
            }
            if (_blastGlare01 > 0.03f)
            {
                float edge = Mathf.Lerp(8f, 28f, _blastGlare01);
                GUI.color = new Color(_blastColor.r, _blastColor.g, _blastColor.b, _blastGlare01 * 0.28f);
                GUI.DrawTexture(new Rect(0, 0, w, edge), _whitePixelTex);
                GUI.DrawTexture(new Rect(0, h - edge, w, edge), _whitePixelTex);
            }
            if (_cyberHack01 > 0.03f)
            {
                GUI.color = new Color(0.95f, 0.24f, 1f, _cyberHack01 * 0.45f);
                for (int i = 0; i < 4; i++)
                {
                    float y = h * (0.18f + ((Time.unscaledTime * 1.9f + i * 0.22f) % 0.64f));
                    GUI.DrawTexture(new Rect(w - 110f, y, 90f, 2f), _whitePixelTex);
                }
            }
            GUI.color = prev;
        }

        private void OnDestroy()
        {
            if (_panelBgTex != null) Destroy(_panelBgTex);
            if (_btnBgTex != null) Destroy(_btnBgTex);
            if (_btnActiveTex != null) Destroy(_btnActiveTex);
            if (_whitePixelTex != null) Destroy(_whitePixelTex);
        }
    }
}
