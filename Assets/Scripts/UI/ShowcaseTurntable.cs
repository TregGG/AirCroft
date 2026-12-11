using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.UI
{
    /// <summary>
    /// Gentle hover motion for inspecting aircraft, shaders, and ordnance in AssetShowcase.unity.
    /// Rotation is OFF by default so wind-tunnel trails stream cleanly straight behind each model.
    /// Press Space to optionally toggle slow turntable rotation.
    /// </summary>
    public class ShowcaseTurntable : MonoBehaviour
    {
        [SerializeField] private float _spinSpeedDeg = 0f;
        [SerializeField] private float _hoverAmplitude = 0.10f;
        [SerializeField] private float _hoverSpeed = 1.6f;

        private Vector3 _basePos;
        private float _phase;
        private static bool s_spinEnabled;

        private void Start()
        {
            _basePos = transform.localPosition;
            _phase = (transform.position.x * 0.35f + transform.position.z * 0.25f);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && transform.GetSiblingIndex() == 0)
                s_spinEnabled = !s_spinEnabled;

            if (s_spinEnabled)
            {
                float speed = Mathf.Abs(_spinSpeedDeg) > 0.01f ? _spinSpeedDeg : 18f;
                transform.Rotate(Vector3.up, speed * Time.deltaTime, Space.World);
            }

            if (_hoverAmplitude > 0.001f)
            {
                float yOff = Mathf.Sin(Time.time * _hoverSpeed + _phase) * _hoverAmplitude;
                transform.localPosition = _basePos + new Vector3(0f, yOff, 0f);
            }
        }
    }

    /// <summary>
    /// Renders a live wind-tunnel emissive trail ribbon behind stationary showcase jets & missiles
    /// in BOTH Edit Mode (Scene View) and Play Mode using the exact AirCroft/EmissiveTrail shader.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(LineRenderer))]
    public class ShowcaseWindTunnelTrail : MonoBehaviour
    {
        [SerializeField] private float _trailLength = 6.5f;
        [SerializeField] private int _segments = 24;
        [SerializeField] private float _flutterAmp = 0.08f;
        [SerializeField] private float _flutterSpeed = 5.5f;

        private LineRenderer _line;
        private Vector3[] _points;

        public void Configure(float length)
        {
            _trailLength = Mathf.Max(1.5f, length);
            RebuildRibbon();
        }

        private void OnEnable()
        {
            _line = GetComponent<LineRenderer>();
            RebuildRibbon();
        }

        private void LateUpdate()
        {
            RebuildRibbon();
        }

        private void RebuildRibbon()
        {
            if (_line == null)
                _line = GetComponent<LineRenderer>();
            if (_line == null)
                return;

            int count = Mathf.Clamp(_segments, 8, 64);
            if (_points == null || _points.Length != count)
                _points = new Vector3[count];

            _line.useWorldSpace = true;
            _line.positionCount = count;

            Vector3 start = transform.position;
            Vector3 backDir = -transform.forward;
            Vector3 upDir = transform.up;
            Vector3 rightDir = transform.right;
            float t = Application.isPlaying ? Time.time : 0f;
            float phase = start.x * 0.7f + start.z * 0.4f;

            for (int i = 0; i < count; i++)
            {
                float frac = i / (float)(count - 1); // 0 = emitter head, 1 = tail end
                float waveY = Mathf.Sin(frac * 5.0f - t * _flutterSpeed + phase) * _flutterAmp * frac;
                float waveX = Mathf.Cos(frac * 3.5f - t * (_flutterSpeed * 0.8f) + phase) * (_flutterAmp * 0.45f) * frac;
                _points[i] = start + backDir * (frac * _trailLength) + upDir * waveY + rightDir * waveX;
            }

            _line.SetPositions(_points);
        }
    }

    /// <summary>
    /// Simple orbit + pan + zoom camera for AssetShowcase.unity (Input System compatible).
    /// Drag to orbit, scroll to zoom, WASD to pan target.
    /// </summary>
    public class ShowcaseCameraController : MonoBehaviour
    {
        [SerializeField] private Vector3 _target = new Vector3(0f, 1.8f, -1.2f);
        [SerializeField] private float _distance = 27f;
        [SerializeField] private float _yaw = 18f;
        [SerializeField] private float _pitch = 23f;
        [SerializeField] private float _orbitSpeed = 0.25f;
        [SerializeField] private float _zoomSpeed = 2.2f;
        [SerializeField] private float _panSpeed = 12f;

        private void LateUpdate()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed || mouse.leftButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * _orbitSpeed;
                    _pitch = Mathf.Clamp(_pitch - delta.y * _orbitSpeed, 4f, 75f);
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    _distance = Mathf.Clamp(_distance - Mathf.Sign(scroll) * _zoomSpeed, 4f, 45f);
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
                Vector3 move = Vector3.zero;
                if (kb.wKey.isPressed) move += fwd;
                if (kb.sKey.isPressed) move -= fwd;
                if (kb.dKey.isPressed) move += right;
                if (kb.aKey.isPressed) move -= right;
                if (move.sqrMagnitude > 0.01f)
                    _target += move.normalized * (_panSpeed * Time.deltaTime);
            }

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            transform.position = _target - (rot * Vector3.forward) * _distance;
            transform.rotation = rot;
        }
    }
}
