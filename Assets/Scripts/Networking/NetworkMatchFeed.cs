using System;
using AirCroft.Aircraft;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

namespace AirCroft.Networking
{
    /// <summary>
    /// Server-authoritative match feed and player chat synced to all clients via SyncList.
    /// Placed on an in-scene NetworkObject so all clients and late-joiners share the live log.
    /// </summary>
    public class NetworkMatchFeed : NetworkBehaviour
    {
        public enum FeedCategory : byte
        {
            System = 0,
            Kill = 1,
            Chat = 2
        }

        [Serializable]
        public struct FeedEntry
        {
            public FeedCategory Category;
            public string Text;
        }

        private const int MaxEntries = 14;

        private readonly SyncList<FeedEntry> _entries = new SyncList<FeedEntry>();

        public SyncList<FeedEntry> Entries => _entries;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _entries.Clear();
            ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            BroadcastSystemMessageServer("Airspace active (Free-For-All)", FeedCategory.System);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (ServerManager != null)
                ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
        }

        private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                string pilotName = ResolvePilotName(conn);
                BroadcastSystemMessageServer($"{pilotName} disconnected", FeedCategory.System);
            }
        }

        [Server]
        public void BroadcastSystemMessageServer(string text, FeedCategory category)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            AppendEntryServer(new FeedEntry
            {
                Category = category,
                Text = text.Trim()
            });
        }

        [ServerRpc(RequireOwnership = false)]
        public void SendChatMessageServerRpc(string rawMessage, NetworkConnection sender = null)
        {
            if (string.IsNullOrWhiteSpace(rawMessage))
                return;

            string clean = rawMessage.Replace("\r", " ").Replace("\n", " ").Trim();
            if (clean.Length > 100)
                clean = clean.Substring(0, 100);
            if (string.IsNullOrEmpty(clean))
                return;

            string pilotName = ResolvePilotName(sender);
            AppendEntryServer(new FeedEntry
            {
                Category = FeedCategory.Chat,
                Text = $"{pilotName}: {clean}"
            });
        }

        private void AppendEntryServer(FeedEntry entry)
        {
            _entries.Add(entry);
            while (_entries.Count > MaxEntries)
                _entries.RemoveAt(0);
        }

        private static string ResolvePilotName(NetworkConnection conn)
        {
            if (conn == null)
                return "Pilot";

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                if (ac != null && ac.Owner == conn)
                    return ac.PlayerName;
            }

            return $"Pilot-{conn.ClientId}";
        }
    }
}
