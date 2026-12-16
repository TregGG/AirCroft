using System;
using Steamworks;
using UnityEngine;

namespace AirCroft.Networking
{
    /// <summary>
    /// Persistent Steamworks.NET lifecycle bootstrapper.
    /// Initializes SteamAPI safely on startup, pumps callbacks each frame, shuts down cleanly on exit,
    /// gracefully falls back when Steam is unavailable (MPPM / offline LAN), and suspends flight input
    /// whenever the Steam Overlay opens mid-flight.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class SteamBootstrap : MonoBehaviour
    {
        public static SteamBootstrap Instance { get; private set; }
        public static bool IsSteamInitialized { get; private set; }
        public static CSteamID LocalSteamId { get; private set; } = CSteamID.Nil;
        public static ulong LocalSteamId64 => LocalSteamId.m_SteamID;
        public static string LocalPersonaName { get; private set; } = string.Empty;
        public static bool IsOverlayActive { get; private set; }
        public static string StatusMessage { get; private set; } = "STEAM OFFLINE (LAN MODE)";

        public static event Action<bool> SteamInitializedChanged;
        public static event Action<bool> OverlayStateChanged;

        private bool _ownsSteamInit;
        private Callback<GameOverlayActivated_t> _overlayActivatedCallback;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            TryInitializeSteam();
        }

        private void Update()
        {
            if (IsSteamInitialized && _ownsSteamInit)
                SteamAPI.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            ShutdownSteam();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ShutdownSteam();
                Instance = null;
            }
        }

        public bool TryInitializeSteam()
        {
            if (IsSteamInitialized)
                return true;

            try
            {
                if (!Packsize.Test())
                {
                    StatusMessage = "STEAM PACKSIZE ERROR (LAN MODE)";
                    Debug.LogError("[SteamBootstrap] Steamworks.NET Packsize.Test() failed.");
                    return false;
                }

                if (!DllCheck.Test())
                {
                    StatusMessage = "STEAM DLL MISMATCH (LAN MODE)";
                    Debug.LogError("[SteamBootstrap] Steamworks.NET DllCheck.Test() failed.");
                    return false;
                }

                bool ok = SteamAPI.Init();
                if (!ok)
                {
                    IsSteamInitialized = false;
                    LocalSteamId = CSteamID.Nil;
                    LocalPersonaName = string.Empty;
                    StatusMessage = "STEAM OFFLINE (LAN MODE)";
                    Debug.LogWarning("[SteamBootstrap] SteamAPI.Init() returned false. Is Steam running and steam_appid.txt present? Falling back to LAN/Tugboat.");
                    SteamInitializedChanged?.Invoke(false);
                    return false;
                }

                _ownsSteamInit = true;
                IsSteamInitialized = true;
                LocalSteamId = SteamUser.GetSteamID();
                LocalPersonaName = SteamFriends.GetPersonaName() ?? string.Empty;
                StatusMessage = $"STEAM ONLINE // {LocalPersonaName.ToUpperInvariant()}";

                _overlayActivatedCallback = Callback<GameOverlayActivated_t>.Create(OnGameOverlayActivated);

                Debug.Log($"[SteamBootstrap] Steam initialized: Persona='{LocalPersonaName}', SteamID={LocalSteamId64}, AppID={SteamUtils.GetAppID().m_AppId}");
                SteamInitializedChanged?.Invoke(true);
                return true;
            }
            catch (Exception ex)
            {
                IsSteamInitialized = false;
                LocalSteamId = CSteamID.Nil;
                LocalPersonaName = string.Empty;
                StatusMessage = "STEAM UNAVAILABLE (LAN MODE)";
                Debug.LogWarning($"[SteamBootstrap] Steam unavailable ({ex.GetType().Name}: {ex.Message}). Falling back to LAN/Tugboat.");
                SteamInitializedChanged?.Invoke(false);
                return false;
            }
        }

        private void OnGameOverlayActivated(GameOverlayActivated_t evt)
        {
            bool active = evt.m_bActive != 0;
            IsOverlayActive = active;
            ConnectionUI.SetSteamOverlayActive(active);
            OverlayStateChanged?.Invoke(active);
        }

        private void ShutdownSteam()
        {
            if (IsOverlayActive)
            {
                IsOverlayActive = false;
                ConnectionUI.SetSteamOverlayActive(false);
            }

            _overlayActivatedCallback?.Dispose();
            _overlayActivatedCallback = null;

            if (_ownsSteamInit && IsSteamInitialized)
            {
                _ownsSteamInit = false;
                IsSteamInitialized = false;
                LocalSteamId = CSteamID.Nil;
                StatusMessage = "STEAM OFFLINE (LAN MODE)";
                try
                {
                    SteamAPI.Shutdown();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SteamBootstrap] SteamAPI.Shutdown() threw {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
