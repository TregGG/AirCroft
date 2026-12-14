using AirCroft.Aircraft;
using AirCroft.Networking;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Combat
{
    /// <summary>
    /// Server-authoritative middle-click target lock-on component.
    /// Drives the HUD's locked lead-prediction indicator and provides target reference for future homing weapons.
    /// </summary>
    [RequireComponent(typeof(NetworkAircraft))]
    public class NetworkTargetLock : TickNetworkBehaviour
    {
        private readonly SyncVar<NetworkObject> _lockedTarget = new SyncVar<NetworkObject>();

        private NetworkAircraft _aircraft;
        private NetworkAircraftHealth _health;
        private NetworkAircraft _cachedLockedAircraft;
        private NetworkHoloClone _cachedLockedClone;

        public NetworkObject LockedTargetObject => _lockedTarget.Value;

        public NetworkAircraft LockedAircraft
        {
            get
            {
                NetworkObject nob = _lockedTarget.Value;
                if (nob == null)
                {
                    _cachedLockedAircraft = null;
                    return null;
                }

                if (_cachedLockedAircraft == null || _cachedLockedAircraft.NetworkObject != nob)
                    _cachedLockedAircraft = nob.GetComponent<NetworkAircraft>();

                return _cachedLockedAircraft;
            }
        }

        public NetworkHoloClone LockedClone
        {
            get
            {
                NetworkObject nob = _lockedTarget.Value;
                if (nob == null)
                {
                    _cachedLockedClone = null;
                    return null;
                }

                if (_cachedLockedClone == null || _cachedLockedClone.NetworkObject != nob)
                    _cachedLockedClone = nob.GetComponent<NetworkHoloClone>();

                return _cachedLockedClone;
            }
        }

        public Transform LockedVisualTransform
        {
            get
            {
                NetworkAircraft ac = LockedAircraft;
                if (ac != null) return ac.VisualTarget;
                NetworkHoloClone clone = LockedClone;
                return clone != null ? clone.transform : null;
            }
        }

        public Vector3 LockedVelocity
        {
            get
            {
                NetworkAircraft ac = LockedAircraft;
                if (ac != null) return ac.VisualTarget.forward * Mathf.Max(0f, ac.CurrentState.Speed);
                NetworkHoloClone clone = LockedClone;
                return clone != null ? clone.Velocity : Vector3.zero;
            }
        }

        public string LockedDisplayName
        {
            get
            {
                NetworkAircraft ac = LockedAircraft;
                if (ac != null) return ac.PlayerName;
                NetworkHoloClone clone = LockedClone;
                return clone != null ? clone.DecoyName : string.Empty;
            }
        }

        public bool HasLock
        {
            get
            {
                NetworkAircraft target = LockedAircraft;
                if (target != null && target.NetworkObject.IsSpawned && !target.IsStealthed)
                {
                    NetworkAircraftHealth hp = target.GetComponent<NetworkAircraftHealth>();
                    return hp == null || hp.IsAlive;
                }

                NetworkHoloClone clone = LockedClone;
                return clone != null && clone.NetworkObject.IsSpawned && clone.IsAlive;
            }
        }

        private void Awake()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _health = GetComponent<NetworkAircraftHealth>();
            SetTickCallbacks(TickCallback.Tick);
            _lockedTarget.OnChange += OnLockedTargetChanged;
        }

        private void OnDestroy()
        {
            _lockedTarget.OnChange -= OnLockedTargetChanged;
        }

        private void OnLockedTargetChanged(NetworkObject prev, NetworkObject next, bool asServer)
        {
            _cachedLockedAircraft = next != null ? next.GetComponent<NetworkAircraft>() : null;
            _cachedLockedClone = next != null ? next.GetComponent<NetworkHoloClone>() : null;
        }

        private void Update()
        {
            if (!IsOwner || !IsClientStarted || !Application.isFocused)
                return;

            if (ConnectionUI.IsTypingChat || ConnectionUI.IsPointerOverConnectionPanel || ConnectionUI.IsPauseMenuOpen)
                return;

            if (_health != null && !_health.IsAlive)
                return;

            if (NetworkHackingDrone.IsAircraftHacked(_aircraft, out _))
                return;

            AirCroftInput.Poll();
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.middleButton.wasPressedThisFrame)
                TryToggleOrSwitchLock(mouse.position.ReadValue());
            else if (AirCroftInput.WasGamepadTargetLockPressed())
            {
                Vector2 anchor = (_aircraft != null && _aircraft.HasValidCursorAim && !_aircraft.IsInsideDeadzone)
                    ? _aircraft.CursorScreenPos
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                TryToggleOrSwitchLock(anchor);
            }
        }

        private void TryToggleOrSwitchLock(Vector2 mouseScreenPos)
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 searchAnchor = (_aircraft != null && _aircraft.IsInsideDeadzone)
                ? screenCenter
                : new Vector2(Mathf.Clamp(mouseScreenPos.x, 0f, Screen.width), Mathf.Clamp(mouseScreenPos.y, 0f, Screen.height));

            float maxSelectRadiusPx = Mathf.Max(140f, Mathf.Min(Screen.width, Screen.height) * 0.35f);
            float bestPixelDist = maxSelectRadiusPx;
            NetworkObject bestCandidate = null;

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft candidate = NetworkAircraft.ActiveAircraft[i];
                if (candidate == null || candidate == _aircraft || candidate.NetworkObject == null || candidate.IsStealthed)
                    continue;

                NetworkAircraftHealth hp = candidate.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive)
                    continue;

                Vector3 screenPt = cam.WorldToScreenPoint(candidate.VisualTarget.position);
                if (screenPt.z <= 0f)
                    continue;

                float pxDist = Vector2.Distance(new Vector2(screenPt.x, screenPt.y), searchAnchor);
                if (pxDist < bestPixelDist)
                {
                    bestPixelDist = pxDist;
                    bestCandidate = candidate.NetworkObject;
                }
            }

            int localOwnerId = _aircraft != null ? _aircraft.OwnerId : -1;
            for (int i = 0; i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                if (clone == null || !clone.IsAlive || clone.OwnerClientId == localOwnerId || clone.NetworkObject == null)
                    continue;

                Vector3 screenPt = cam.WorldToScreenPoint(clone.transform.position);
                if (screenPt.z <= 0f)
                    continue;

                float pxDist = Vector2.Distance(new Vector2(screenPt.x, screenPt.y), searchAnchor);
                if (pxDist < bestPixelDist)
                {
                    bestPixelDist = pxDist;
                    bestCandidate = clone.NetworkObject;
                }
            }

            // Middle-clicking the already-locked target or empty sky clears the lock.
            NetworkObject desiredTarget = (bestCandidate != null && bestCandidate != LockedTargetObject)
                ? bestCandidate
                : null;

            RequestSetLockedTargetServerRpc(desiredTarget);
        }

        [ServerRpc]
        private void RequestSetLockedTargetServerRpc(NetworkObject targetNob)
        {
            if (_health != null && !_health.IsAlive)
            {
                _lockedTarget.Value = null;
                return;
            }

            if (NetworkHackingDrone.IsAircraftHacked(_aircraft, out _))
            {
                _lockedTarget.Value = null;
                return;
            }

            if (targetNob == null)
            {
                _lockedTarget.Value = null;
                return;
            }

            if (targetNob == NetworkObject || !targetNob.IsSpawned)
                return;

            NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
            if (targetAc != null)
            {
                if (targetAc.IsStealthed)
                    return;

                NetworkAircraftHealth targetHp = targetNob.GetComponent<NetworkAircraftHealth>();
                if (targetHp != null && !targetHp.IsAlive)
                    return;

                _lockedTarget.Value = targetNob;
                return;
            }

            NetworkHoloClone clone = targetNob.GetComponent<NetworkHoloClone>();
            if (clone != null && clone.IsAlive && clone.OwnerClientId != OwnerId)
                _lockedTarget.Value = targetNob;
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || _lockedTarget.Value == null)
                return;

            if (_health != null && !_health.IsAlive)
            {
                _lockedTarget.Value = null;
                return;
            }

            if (NetworkHackingDrone.IsAircraftHacked(_aircraft, out _))
            {
                _lockedTarget.Value = null;
                return;
            }

            NetworkObject targetNob = _lockedTarget.Value;
            if (!targetNob.IsSpawned)
            {
                _lockedTarget.Value = null;
                return;
            }

            NetworkAircraftHealth targetHp = targetNob.GetComponent<NetworkAircraftHealth>();
            if (targetHp != null)
            {
                NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
                if (!targetHp.IsAlive || (targetAc != null && targetAc.IsStealthed))
                    _lockedTarget.Value = null;
                return;
            }

            NetworkHoloClone clone = targetNob.GetComponent<NetworkHoloClone>();
            if (clone == null || !clone.IsAlive)
                _lockedTarget.Value = null;
        }
    }
}
