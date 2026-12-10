using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Lightweight local-only visual projectile/burst helper for tracers, rockets, and shockwaves.
    /// </summary>
    public class LocalVisualEffectRunner : MonoBehaviour
    {
        private Vector3 _velocity;
        private float _scaleRate;
        private float _stopMovingAt;
        private float _destroyAt;
        private bool _headHidden;
        private Renderer _headRenderer;
        private TrailRenderer _trailRenderer;
        private readonly List<Material> _ownedMaterials = new(2);

        public static void SpawnBolt(Vector3 origin, Vector3 direction, float speed, float lifetime, Vector3 scale, Color color)
        {
            CreateBoltObject("LocalTracerFX", origin, direction, speed, lifetime, 0f, scale, color);
        }

        /// <summary>
        /// Spawns a client-side visible tracer bolt with a glowing tapered trail ribbon.
        /// </summary>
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

            AnimationCurve widthCurve = new AnimationCurve(
                new Keyframe(0f, Mathf.Max(0.05f, trailWidth)),
                new Keyframe(0.35f, Mathf.Max(0.04f, trailWidth * 0.55f)),
                new Keyframe(1f, 0.04f));
            trail.widthCurve = widthCurve;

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

            Shader trailShader = Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (trailShader != null)
            {
                Material trailMat = new Material(trailShader);
                trailMat.color = Color.white;
                trail.material = trailMat;
                runner._ownedMaterials.Add(trailMat);
            }

            runner._trailRenderer = trail;
        }

        public static void SpawnPulse(Vector3 origin, float expandSpeed, float lifetime, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "LocalPulseFX";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 2f;

            LocalVisualEffectRunner runner = go.AddComponent<LocalVisualEffectRunner>();
            runner.ApplyUnlitColor(go, color);
            runner._scaleRate = expandSpeed;
            runner._stopMovingAt = Time.time + lifetime;
            runner._destroyAt = Time.time + lifetime;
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

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            rend.material = mat;
            _ownedMaterials.Add(mat);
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

            if (now >= _stopMovingAt)
            {
                if (!_headHidden)
                {
                    _headHidden = true;
                    _velocity = Vector3.zero;
                    if (_headRenderer != null)
                        _headRenderer.enabled = false;
                    if (_trailRenderer != null)
                        _trailRenderer.emitting = false;
                }
                return;
            }

            if (_velocity.sqrMagnitude > 0.001f)
                transform.position += _velocity * Time.deltaTime;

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
