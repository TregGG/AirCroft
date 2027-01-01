using AirCroft.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Smooth third-person chase camera attached locally to the owned aircraft's smoothed visual transform.
    /// Supports War Thunder-style scroll-wheel zoom, 360-degree free-look turret aim, and Phase 16D
    /// client-side camera feel (trauma Perlin shake, banking lag/roll inertia, boost FOV surge & recoil springs).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class AircraftChaseCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 _idlePosition = new Vector3(0f, 110f, -180f);
        [SerializeField] private Vector3 _idleLookAt = new Vector3(0f, 65f, 0f);

        [Header("Scroll Wheel Zoom (War Thunder Style)")]
        [SerializeField] private float _zoomFov = 22f;
        [SerializeField] private float _zoomStepPerNotch = 0.25f;
        [SerializeField] private float _zoomSmoothSpeed = 12f;

        [Header("360 Free-Aim Orbit")]
        [SerializeField] private float _freeAimSensitivity = 0.22f;
        [SerializeField] private float _freeAimDistance = 14f;

        [Header("Phase 16D: Dynamic Camera Feel (Client-Side Only)")]
        [SerializeField] private Vector3 _maxShakeAnglesDeg = new Vector3(2.4f, 2.0f, 3.6f);
        [SerializeField] private Vector3 _maxShakeOffset    = new Vector3(0.45f, 0.38f, 0.30f);
        [SerializeField] private float _shakeFrequency      = 24f;
        [SerializeField] private float _traumaDecayRate     = 1.65f;
        [SerializeField] private float _bankLagMaxLateral   = 1.55f;
        [SerializeField] private float _bankLagMaxVertical  = 0.85f;
        [SerializeField] private float _bankRollInertiaDeg  = 4.2f;
        [SerializeField] private float _boostFovBonus       = 10.5f;
        [SerializeField] private float _boostPullbackMeters = 1.65f;

        private NetworkAircraft _target;
        private Camera _camera;
        private bool _isFreeAiming;
        private float _freeYaw;
        private float _freePitch;
        private float _targetZoom;
        private float _smoothedZoom;

        // Clean base camera pose (kept separate from shake/recoil offsets so follow math never drifts!)
        private Vector3 _baseFollowPos;
        private Quaternion _baseFollowRot = Quaternion.identity;
        private bool _hasBasePose;

        // Smooth banking lag & speed surge state
        private Vector3 _prevTargetForward;
        private bool _hasPrevForward;
        private float _smoothedYawLag;
        private float _smoothedPitchLag;
        private float _smoothedBoost01;
        private float _baseFovSmoothed = 64f;

        public bool IsFreeAiming => _isFreeAiming;
        public float ZoomLevel => _smoothedZoom;
        public Vector3 FreeAimDirection => transform.forward;

        public Camera CameraComponent
        {
            get
            {
                if (_camera == null)
                    _camera = GetComponent<Camera>();
                return _camera;
            }
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            AirCroftGraphicsQuality.ApplyToActiveScene();
        }

        private void OnDisable()
        {
            RestoreCursor();
            ResetFeelState();
        }

        private void OnDestroy()
        {
            RestoreCursor();
            ResetFeelState();
        }

        private void ResetFeelState()
        {
            _hasBasePose = false;
            _hasPrevForward = false;
            _smoothedYawLag = 0f;
            _smoothedPitchLag = 0f;
            _smoothedBoost01 = 0f;
            AirCroftCameraFeel.ResetAll();
            AirCroftGraphicsQuality.ResetPostFxImpulses();
        }

        public void SetTarget(NetworkAircraft aircraft)
        {
            _target = aircraft;
            if (_target == null)
            {
                SetFreeAim(false);
                _targetZoom = 0f;
                _smoothedZoom = 0f;
                ResetFeelState();
                return;
            }

            if (_target.Stats != null)
            {
                Transform t = _target.VisualTarget;
                _baseFollowPos = t.TransformPoint(_target.Stats.CameraOffset);
                _baseFollowRot = Quaternion.LookRotation((t.position + t.forward * 40f - _baseFollowPos).normalized, t.up);
                _hasBasePose = true;
                _prevTargetForward = t.forward;
                _hasPrevForward = true;
                _baseFovSmoothed = _target.Stats.BaseFov;
                transform.position = _baseFollowPos;
                transform.rotation = _baseFollowRot;
            }
        }

        public void SetFreeAim(bool enabled)
        {
            if (_isFreeAiming == enabled)
                return;

            _isFreeAiming = enabled;
            if (enabled)
            {
                Vector3 euler = (_hasBasePose ? _baseFollowRot : transform.rotation).eulerAngles;
                _freeYaw = euler.y;
                _freePitch = euler.x > 180f ? euler.x - 360f : euler.x;
                _freePitch = Mathf.Clamp(_freePitch, -80f, 80f);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                RestoreCursor();
            }
        }

        private static void RestoreCursor()
        {
            if (Cursor.lockState != CursorLockMode.None)
                Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible)
                Cursor.visible = true;
        }

        private void UpdateScrollZoom()
        {
            AirCroftInput.Poll();
            if (Application.isFocused && !ConnectionUI.IsPointerOverConnectionPanel && !ConnectionUI.IsTypingChat && !ConnectionUI.IsPauseMenuOpen)
            {
                Mouse mouse = Mouse.current;
                if (mouse != null)
                {
                    float scrollY = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.01f)
                    {
                        float notches = Mathf.Abs(scrollY) >= 20f ? scrollY / 120f : Mathf.Sign(scrollY);
                        _targetZoom = Mathf.Clamp01(_targetZoom + notches * _zoomStepPerNotch);
                    }
                }

                float gpZoom = AirCroftInput.GetGamepadZoomAxis(_isFreeAiming);
                if (Mathf.Abs(gpZoom) > 0.01f)
                    _targetZoom = Mathf.Clamp01(_targetZoom + gpZoom * 1.45f * Time.deltaTime);
            }

            float zoomT = 1f - Mathf.Exp(-Mathf.Max(1f, _zoomSmoothSpeed) * Time.deltaTime);
            _smoothedZoom = Mathf.Lerp(_smoothedZoom, _targetZoom, zoomT);
        }

        private void LateUpdate()
        {
            if (_target == null && NetworkAircraft.LocalPlayer != null && NetworkAircraft.LocalPlayer.IsSpawned)
                SetTarget(NetworkAircraft.LocalPlayer);

            // Step real-time trauma decay, springs & chromatic impulse every frame
            AirCroftGraphicsQuality.StepPostFxImpulse(Time.unscaledDeltaTime, ConnectionUI.IsPauseMenuOpen);
            AirCroftCameraFeel.StepAndSample(
                Time.unscaledDeltaTime,
                ConnectionUI.IsPauseMenuOpen,
                _traumaDecayRate,
                _shakeFrequency,
                _maxShakeAnglesDeg,
                _maxShakeOffset,
                out Vector3 shakeLocalPos,
                out Vector3 shakeLocalEuler,
                out float fovPunchDelta);

            if (_target == null || _target.Stats == null)
            {
                SetFreeAim(false);
                _targetZoom = 0f;
                _smoothedZoom = 0f;
                _hasBasePose = false;
                _hasPrevForward = false;
                transform.position = Vector3.Lerp(transform.position, _idlePosition, Time.deltaTime * 4f);
                Quaternion idleRot = Quaternion.LookRotation((_idleLookAt - transform.position).normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, idleRot, Time.deltaTime * 4f);
                return;
            }

            AircraftStatsSO stats = _target.Stats;
            Transform targetTransform = _target.VisualTarget;
            UpdateScrollZoom();

            // Damp shake gently when zoomed into sniper scope so precision Railgun/Cannon shots remain readable
            float zoomShakeDamp = Mathf.Lerp(1.0f, 0.35f, _smoothedZoom);
            shakeLocalPos   *= zoomShakeDamp;
            shakeLocalEuler *= zoomShakeDamp;

            if (_isFreeAiming)
            {
                if (!Application.isFocused || ConnectionUI.IsPauseMenuOpen || ConnectionUI.IsTypingChat)
                {
                    SetFreeAim(false);
                }
                else
                {
                    Mouse mouse = Mouse.current;
                    if (mouse != null)
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        _freeYaw += delta.x * _freeAimSensitivity;
                        _freePitch = Mathf.Clamp(_freePitch - delta.y * _freeAimSensitivity, -80f, 80f);
                    }

                    Vector2 gpOrbit = AirCroftInput.GetRightStick(0.12f);
                    if (gpOrbit.sqrMagnitude > 0.0001f)
                    {
                        const float gamepadOrbitDegPerSec = 155f;
                        float pitchSign = AirCroftInput.InvertPitchY ? 1f : -1f;
                        _freeYaw += gpOrbit.x * gamepadOrbitDegPerSec * Time.deltaTime;
                        _freePitch = Mathf.Clamp(_freePitch + gpOrbit.y * pitchSign * gamepadOrbitDegPerSec * Time.deltaTime, -80f, 80f);
                    }

                    Quaternion orbitRot = Quaternion.Euler(_freePitch, _freeYaw, 0f);
                    Vector3 pivot = targetTransform.position + Vector3.up * 2.0f;
                    _baseFollowPos = pivot + orbitRot * new Vector3(0f, 0f, -_freeAimDistance);
                    _baseFollowRot = orbitRot;
                    _hasBasePose = true;

                    transform.position = _baseFollowPos + _baseFollowRot * shakeLocalPos;
                    transform.rotation = _baseFollowRot * Quaternion.Euler(shakeLocalEuler);

                    float aimBaseFov = Mathf.Max(42f, stats.BaseFov - 6f);
                    float zoomedAimFov = Mathf.Lerp(aimBaseFov, _zoomFov, _smoothedZoom);
                    _baseFovSmoothed = Mathf.Lerp(_baseFovSmoothed, zoomedAimFov, Time.deltaTime * 10f);
                    CameraComponent.fieldOfView = Mathf.Clamp(_baseFovSmoothed + fovPunchDelta * zoomShakeDamp, 18f, 108f);
                    return;
                }
            }

            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            float curSpeed = _target.CurrentState.Speed;

            // 1. Boost / Afterburner / Overdrive / Kamikaze speed surge factor (0 at max cruise -> 1 at full boost)
            float targetBoost01 = Mathf.InverseLerp(stats.MaxSpeed * 1.04f, stats.MaxSpeed * 1.55f, curSpeed);
            if (_target.IsKamikazeActive)
                targetBoost01 = 1.0f;
            _smoothedBoost01 = Mathf.Lerp(_smoothedBoost01, targetBoost01, 1f - Mathf.Exp(-7.5f * dt));

            // 2. Smooth turn-rate banking lag & roll inertia (scales cleanly with ShakeScale & fades during Zoom)
            float feelWeight = Mathf.Lerp(0.35f, 1.0f, AirCroftCameraFeel.ShakeScale) * (1f - _smoothedZoom * 0.85f);
            float targetYawLag = 0f;
            float targetPitchLag = 0f;
            if (_hasPrevForward)
            {
                Vector3 deltaFwd = (targetTransform.forward - _prevTargetForward) / dt;
                float yawRate   = Vector3.Dot(deltaFwd, targetTransform.right);
                float pitchRate = Vector3.Dot(deltaFwd, targetTransform.up);
                targetYawLag   = Mathf.Clamp(yawRate * 0.95f, -1f, 1f);
                targetPitchLag = Mathf.Clamp(pitchRate * 0.95f, -1f, 1f);
            }
            _prevTargetForward = targetTransform.forward;
            _hasPrevForward = true;

            float lagBlend = 1f - Mathf.Exp(-6.5f * dt);
            _smoothedYawLag   = Mathf.Lerp(_smoothedYawLag, targetYawLag * feelWeight, lagBlend);
            _smoothedPitchLag = Mathf.Lerp(_smoothedPitchLag, targetPitchLag * feelWeight, lagBlend);

            // 3. Base chase follow pose (computed cleanly without shake feedback loops!)
            Vector3 dynamicLocalOffset = stats.CameraOffset
                + new Vector3(
                    -_smoothedYawLag * _bankLagMaxLateral,
                    0.55f * _smoothedZoom - _smoothedPitchLag * _bankLagMaxVertical,
                    1.5f * _smoothedZoom - _smoothedBoost01 * _boostPullbackMeters);

            Vector3 desiredPos = targetTransform.TransformPoint(dynamicLocalOffset);
            if (!_hasBasePose)
            {
                _baseFollowPos = desiredPos;
                _baseFollowRot = targetTransform.rotation;
                _hasBasePose = true;
            }
            else
            {
                float posT = 1f - Mathf.Exp(-stats.CameraPositionFollowSpeed * dt);
                _baseFollowPos = Vector3.Lerp(_baseFollowPos, desiredPos, posT);
            }

            Vector3 lookPoint = targetTransform.position + targetTransform.forward * 220f;
            Vector3 lookUp = Vector3.Slerp(Vector3.up, targetTransform.up, 0.55f).normalized;
            Quaternion desiredRot = Quaternion.LookRotation((lookPoint - _baseFollowPos).normalized, lookUp);
            float rotT = 1f - Mathf.Exp(-stats.CameraRotationFollowSpeed * dt);
            _baseFollowRot = Quaternion.Slerp(_baseFollowRot, desiredRot, rotT);

            // 4. Layer banking roll inertia + Perlin trauma shake + recoil kick strictly on the output transform
            Quaternion bankRoll = Quaternion.Euler(0f, 0f, -_smoothedYawLag * _bankRollInertiaDeg);
            Quaternion finalRot = _baseFollowRot * bankRoll * Quaternion.Euler(shakeLocalEuler);
            transform.position = _baseFollowPos + _baseFollowRot * shakeLocalPos;
            transform.rotation = finalRot;

            // 5. Dynamic speed + boost + impact punch FOV
            float speedRatio = Mathf.InverseLerp(stats.MinSpeed, stats.MaxSpeed, curSpeed);
            float normalFov = Mathf.Lerp(stats.BaseFov, stats.MaxSpeedFov, speedRatio) + _smoothedBoost01 * _boostFovBonus;
            float targetFov = Mathf.Lerp(normalFov, _zoomFov, _smoothedZoom);
            _baseFovSmoothed = Mathf.Lerp(_baseFovSmoothed, targetFov, 1f - Mathf.Exp(-10f * dt));
            CameraComponent.fieldOfView = Mathf.Clamp(_baseFovSmoothed + fovPunchDelta * zoomShakeDamp, 18f, 108f);
        }
    }
}
