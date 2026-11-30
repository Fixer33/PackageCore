using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core.States.Networking
{
    /// <summary>Settings of the network adapter (§8.1 of the Game States design). Serialized inside the Netcode config
    /// module, or built in code.</summary>
    [Serializable]
    public class NetworkStateSettings
    {
        [Tooltip("Where to go when the network session ends (host left, kicked, connection lost or failed, local shutdown). " +
                 "Usually the menu, through an Any → Menu transition. The payload is a NetworkSessionEnded. Empty = no routing")]
        [SerializeField] private GameStateDefinition _offlineState;

        [Tooltip("Host: seconds to wait for every client to load a state's scene before the state continues without " +
                 "them (they are reported). 0 = wait for Netcode's own LoadEventCompleted (NetworkConfig.LoadSceneTimeOut)")]
        [Min(0)]
        [SerializeField] private float _clientLoadTimeout = 30f;

        [Tooltip("Client: a scene the host starts loading is held before it activates until the local state container " +
                 "exists. After this many seconds it is released anyway, with a warning (its SceneContext then gets the " +
                 "wrong parent), so a stuck transition never blocks Netcode")]
        [Min(1)]
        [SerializeField] private float _activationHoldTimeout = 15f;

        public GameStateDefinition OfflineState => _offlineState;
        public float ClientLoadTimeout => _clientLoadTimeout;
        public float ActivationHoldTimeout => Mathf.Max(1f, _activationHoldTimeout);

        public NetworkStateSettings WithOfflineState(GameStateDefinition state)
        {
            _offlineState = state;
            return this;
        }

        public NetworkStateSettings WithClientLoadTimeout(float seconds)
        {
            _clientLoadTimeout = Mathf.Max(0f, seconds);
            return this;
        }

        public NetworkStateSettings WithActivationHoldTimeout(float seconds)
        {
            _activationHoldTimeout = Mathf.Max(1f, seconds);
            return this;
        }
    }

    public enum NetworkSessionEndReason
    {
        /// <summary>This peer shut the session down (leaving on purpose, quitting, stopping the host).</summary>
        LocalShutdown = 0,
        /// <summary>Client: the server ended the connection: the host left or was lost, or it kicked this client
        /// (<see cref="NetworkSessionEnded.Message"/> carries the reason the server gave, if any).</summary>
        Disconnected = 1,
        /// <summary>Client: the connection was never established (refused, timed out, not approved).</summary>
        ConnectionFailed = 2,
        /// <summary>The transport failed.</summary>
        TransportFailure = 3,
    }

    /// <summary>Payload of the offline state when the adapter routes there after the session ended. Inject
    /// <c>IStatePayload&lt;NetworkSessionEnded&gt;</c> (optional) to show "host left" and similar messages.</summary>
    public sealed class NetworkSessionEnded
    {
        public NetworkSessionEnded(NetworkSessionEndReason reason, string message = null, bool wasHost = false)
        {
            Reason = reason;
            Message = message ?? string.Empty;
            WasHost = wasHost;
        }

        public NetworkSessionEndReason Reason { get; }
        /// <summary>The disconnect reason the server sent, or empty.</summary>
        public string Message { get; }
        /// <summary>This peer was the server or host.</summary>
        public bool WasHost { get; }

        public override string ToString() => string.IsNullOrEmpty(Message) ? Reason.ToString() : $"{Reason}: {Message}";
    }

    /// <summary>Host: clients that didn't load a state's scene in time. The state went on without them.</summary>
    public sealed class NetworkClientsTimedOut
    {
        public NetworkClientsTimedOut(GameStateDefinition state, string sceneName, IReadOnlyList<ulong> clientIds,
            bool byAdapterTimeout)
        {
            State = state;
            SceneName = sceneName;
            ClientIds = clientIds;
            ByAdapterTimeout = byAdapterTimeout;
        }

        public GameStateDefinition State { get; }
        public string SceneName { get; }
        public IReadOnlyList<ulong> ClientIds { get; }

        /// <summary>True when the adapter's <see cref="NetworkStateSettings.ClientLoadTimeout"/> ran out; false when
        /// Netcode's own timeout reported them.</summary>
        public bool ByAdapterTimeout { get; }

        public override string ToString() =>
            $"{ClientIds.Count} client(s) timed out loading {SceneName} for state '{State?.Id}': {string.Join(", ", ClientIds)}";
    }
}
