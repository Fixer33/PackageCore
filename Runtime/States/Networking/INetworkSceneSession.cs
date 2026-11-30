using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace Core.States.Networking
{
    /// <summary>
    /// What <see cref="NetworkStateAdapter"/> needs from a network library: scene events, starting scene loads and
    /// unloads, and the end of the session. The Netcode for GameObjects version lives in <c>Fixer33.Core.Netcode</c>;
    /// tests use a fake.
    /// </summary>
    internal interface INetworkSceneSession
    {
        /// <summary>A session runs (server, host or client started and not stopped).</summary>
        bool IsActive { get; }

        /// <summary>This peer loads scenes for everyone (server or host).</summary>
        bool IsServer { get; }

        ulong LocalClientId { get; }

        /// <summary>Server only: every connected client, the host's own client included.</summary>
        IReadOnlyList<ulong> ConnectedClientIds { get; }

        event Action<NetworkSceneEvent> SceneEvent;

        /// <summary>Raised once when a session that started stops, whatever the reason.</summary>
        event Action<NetworkSessionEnded> Ended;

        /// <summary>Server: starts loading a scene on every peer.</summary>
        NetworkSceneEventStart LoadScene(string sceneNameOrPath, LoadSceneMode mode);

        /// <summary>Server: starts unloading an additively loaded scene on every peer.</summary>
        NetworkSceneEventStart UnloadScene(Scene scene);

        bool IsSceneLoaded(Scene scene);
    }

    internal enum NetworkSceneEventType
    {
        /// <summary>A peer starts loading a scene. On a client it comes with <see cref="NetworkSceneEvent.Activation"/>.</summary>
        Load,
        /// <summary>A peer finished loading (<see cref="NetworkSceneEvent.ClientId"/>).</summary>
        LoadComplete,
        /// <summary>Server: every client finished or timed out.</summary>
        LoadEventCompleted,
        Unload,
        UnloadComplete,
        UnloadEventCompleted,
    }

    internal readonly struct NetworkSceneEvent
    {
        public NetworkSceneEvent(NetworkSceneEventType type, string sceneName, LoadSceneMode mode, ulong clientId,
            Scene scene = default, ISceneActivation activation = null, IReadOnlyList<ulong> clientsCompleted = null,
            IReadOnlyList<ulong> clientsTimedOut = null)
        {
            Type = type;
            SceneName = sceneName;
            Mode = mode;
            ClientId = clientId;
            Scene = scene;
            Activation = activation;
            ClientsCompleted = clientsCompleted ?? Array.Empty<ulong>();
            ClientsTimedOut = clientsTimedOut ?? Array.Empty<ulong>();
        }

        public NetworkSceneEventType Type { get; }
        public string SceneName { get; }
        public LoadSceneMode Mode { get; }
        public ulong ClientId { get; }
        /// <summary>Set for LoadComplete.</summary>
        public Scene Scene { get; }
        /// <summary>Lets a client hold the scene's activation (Awake) until the state container exists. Load only.</summary>
        public ISceneActivation Activation { get; }
        public IReadOnlyList<ulong> ClientsCompleted { get; }
        public IReadOnlyList<ulong> ClientsTimedOut { get; }

        public override string ToString() => $"{Type} {SceneName} ({Mode}, client {ClientId})";
    }

    /// <summary>Holds a loading scene before it activates (<c>AsyncOperation.allowSceneActivation</c>).</summary>
    internal interface ISceneActivation
    {
        void Hold();
        void Release();
    }

    internal enum NetworkSceneEventStatus
    {
        Started,
        /// <summary>Another scene event is still running; try again later.</summary>
        Busy,
        Failed,
    }

    internal readonly struct NetworkSceneEventStart
    {
        public NetworkSceneEventStart(NetworkSceneEventStatus status, string detail = null)
        {
            Status = status;
            Detail = detail;
        }

        public NetworkSceneEventStatus Status { get; }
        public string Detail { get; }

        public static NetworkSceneEventStart Started => new(NetworkSceneEventStatus.Started);
    }
}
