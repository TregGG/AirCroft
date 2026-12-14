using AirCroft.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Smooth third-person chase camera attached locally to the owned aircraft's smoothed visual transform.
    /// Supports War Thunder-style scroll-wheel zoom and 360-degree free-look turret aim.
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

        private NetworkAircraft _target;
        private Camera _camera;
        private bool _isFreeAiming;
        private float _freeYaw;
        private float _freePitch;
        private float _targetZoom;
        private float _smoothedZoom;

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
        }

        private void OnDisable() => RestoreCursor();
        private void OnDestroy() => RestoreCursor();

        public void SetTarget(NetworkAircraft aircraft)
        {
            _target = aircraft;
            if (_target == null)
            {
                SetFreeAim(false);
                _targetZoom = 0f;
                _smoothedZoom = 0f;
            }

            if (_target != null && _target.Stats != null)
            {
                Transform t = _target.VisualTarget;
                transform.position = t.TransformPoint(_target.Stats.CameraOffset);
                transform.LookAt(t.position + t.forward * 40f, t.up);
            }
        }

        public void SetFreeAim(bool enabled)
        {
            if (_isFreeAiming == enabled)
                return;

            _isFreeAiming = enabled;
            if (enabled)
            {
                Vector3 euler = transform.rotation.eulerAngles;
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

            if (_target == null || _target.Stats == null)
            {
                SetFreeAim(false);
                _targetZoom = 0f;
                _smoothedZoom = 0f;
                transform.position = Vector3.Lerp(transform.position, _idlePosition, Time.deltaTime * 4f);
                Quaternion idleRot = Quaternion.LookRotation((_idleLookAt - transform.position).normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, idleRot, Time.deltaTime * 4f);
                return;
            }

            AircraftStatsSO stats = _target.Stats;
            Transform targetTransform = _target.VisualTarget;
            UpdateScrollZoom();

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
                    transform.position = pivot + orbitRot * new Vector3(0f, 0f, -_freeAimDistance);
                    transform.rotation = orbitRot;

                    float aimBaseFov = Mathf.Max(42f, stats.BaseFov - 6f);
                    float zoomedAimFov = Mathf.Lerp(aimBaseFov, _zoomFov, _smoothedZoom);
                    CameraComponent.fieldOfView = Mathf.Lerp(CameraComponent.fieldOfView, zoomedAimFov, Time.deltaTime * 10f);
                    return;
                }
            }

            Vector3 zoomedOffset = stats.CameraOffset + new Vector3(0f, 0.55f * _smoothedZoom, 1.5f * _smoothedZoom);
            Vector3 desiredPos = targetTransform.TransformPoint(zoomedOffset);
            float posT = 1f - Mathf.Exp(-stats.CameraPositionFollowSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPos, posT);

            Vector3 lookPoint = targetTransform.position + targetTransform.forward * 220f;
            Vector3 lookUp = Vector3.Slerp(Vector3.up, targetTransform.up, 0.55f).normalized;
            Quaternion desiredRot = Quaternion.LookRotation((lookPoint - transform.position).normalized, lookUp);
            float rotT = 1f - Mathf.Exp(-stats.CameraRotationFollowSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, rotT);

            float speedRatio = Mathf.InverseLerp(stats.MinSpeed, stats.MaxSpeed, _target.CurrentState.Speed);
            float normalFov = Mathf.Lerp(stats.BaseFov, stats.MaxSpeedFov, speedRatio);
            float targetFov = Mathf.Lerp(normalFov, _zoomFov, _smoothedZoom);
            CameraComponent.fieldOfView = Mathf.Lerp(CameraComponent.fieldOfView, targetFov, Time.deltaTime * 10f);
        }
    }
}
