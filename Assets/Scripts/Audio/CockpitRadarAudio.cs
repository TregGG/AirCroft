using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Combat;
using AirCroft.Networking;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Audio
{
    /// <summary>
    /// Decoupled local cockpit radar, RWR missile threat warning, low-hull alert,
    /// hitmarker, and flatline kill-confirm audio driver. Runs automatically alongside AirCroftAudioManager.
    /// </summary>
    public class CockpitRadarAudio : MonoBehaviour
    {
        private NetworkObject _lastLockedTarget;
        private bool _wasInRange;
        private float _nextRwrBeepTime;
        private float _nextLowHullBeepTime;

        private void OnEnable()
        {
            ConnectionUI.HitmarkerTriggered += HandleHitmarker;
            ConnectionUI.KillConfirmed += HandleKillConfirmed;
        }

        private void OnDisable()
        {
            ConnectionUI.HitmarkerTriggered -= HandleHitmarker;
            ConnectionUI.KillConfirmed -= HandleKillConfirmed;
        }

        private void HandleHitmarker(bool isKill)
        {
            // KillConfirmed plays the fuller flatline chord, so play the crisp hit tick on non-kill hits.
            if (!isKill)
                AirCroftAudioManager.PlayUi(AirCroftSfxId.HitMarker, 0.72f, Random.Range(0.96f, 1.06f));
        }

        private void HandleKillConfirmed(string victimName, string sourceAbilityId)
        {
            AirCroftAudioManager.PlayUi(AirCroftSfxId.KillConfirm, 0.92f, 1.0f);
        }

        private void Update()
        {
            NetworkAircraft local = NetworkAircraft.LocalPlayer;
            if (local == null || !local.IsSpawned || ConnectionUI.IsPauseMenuOpen)
            {
                _lastLockedTarget = null;
                _wasInRange = false;
                return;
            }

            NetworkAircraftHealth hp = local.GetComponent<NetworkAircraftHealth>();
            if (hp != null && !hp.IsAlive)
            {
                _lastLockedTarget = null;
                _wasInRange = false;
                return;
            }

            float now = Time.unscaledTime;

            // 1. Target lock acquire & missile-range entry chirp
            NetworkTargetLock targetLock = local.GetComponent<NetworkTargetLock>();
            if (targetLock != null && targetLock.HasLock && targetLock.LockedTargetObject != null)
            {
                NetworkObject curLocked = targetLock.LockedTargetObject;
                if (curLocked != _lastLockedTarget)
                {
                    _lastLockedTarget = curLocked;
                    _wasInRange = false;
                    AirCroftAudioManager.PlayUi(AirCroftSfxId.TargetLockAcquire, 0.62f, 1.0f);
                }

                // Check if target just entered Secondary weapon effective range
                NetworkAbilityLoadout loadout = local.GetComponent<NetworkAbilityLoadout>();
                AbilityDefinitionSO secDef = loadout != null ? loadout.GetSlotDefinition((int)AbilitySlotType.SecondaryFire) : null;
                if (secDef != null && secDef.UsesTargetRange && targetLock.LockedVisualTransform != null)
                {
                    float range = Mathf.Max(50f, secDef.BaseParams.Range);
                    float dist = Vector3.Distance(local.transform.position, targetLock.LockedVisualTransform.position);
                    bool inRange = dist <= range;
                    if (inRange && !_wasInRange)
                        AirCroftAudioManager.PlayUi(AirCroftSfxId.TargetInRangeChirp, 0.50f, 1.0f);
                    _wasInRange = inRange;
                }
            }
            else
            {
                _lastLockedTarget = null;
                _wasInRange = false;
            }

            // 2. Incoming Homing Missile RWR warning (cadence accelerates as missile closes in!)
            if (NetworkRocketProjectile.IsThreateningAircraft(local, out float nearestMissileDist))
            {
                if (now >= _nextRwrBeepTime)
                {
                    float threat01 = 1f - Mathf.Clamp01((nearestMissileDist - 60f) / 620f);
                    float interval = Mathf.Lerp(0.54f, 0.13f, threat01);
                    float pitch = Mathf.Lerp(0.95f, 1.24f, threat01);
                    AirCroftAudioManager.PlayUi(AirCroftSfxId.MissileWarningBeep, Mathf.Lerp(0.55f, 0.85f, threat01), pitch);
                    _nextRwrBeepTime = now + interval;
                }
            }

            // 3. Subtle low-hull (< 35%) cockpit caution pulse
            if (hp != null && hp.MaxHealth > 0f && (hp.CurrentHealth / hp.MaxHealth) < 0.35f)
            {
                if (now >= _nextLowHullBeepTime)
                {
                    AirCroftAudioManager.PlayUi(AirCroftSfxId.LowHullWarningBeep, 0.44f, 1.0f);
                    _nextLowHullBeepTime = now + 1.65f;
                }
            }
        }
    }
}
