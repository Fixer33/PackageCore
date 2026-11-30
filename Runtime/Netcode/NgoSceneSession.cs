using System;
using System.Collections.Generic;
using Core.States.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Core.States.Netcode
{
    /// <summary>
    /// <see cref="INetworkSceneSession"/> over Netcode for GameObjects. Follows <see cref="NetworkManager.Singleton"/>
    /// (or the NetworkManager created later), hooks <see cref="NetworkSceneManager.OnSceneEvent"/> while a session runs,
    /// and works out why a session ended.
    /// </summary>
    internal sealed class NgoSceneSession : INetworkSceneSession, IDisposable
    {
        private NetworkManager _manager;
        private NetworkSceneManager _sceneManager;
        private bool _running;
        private bool _wasServer;
        private bool _wasConnected;
        private bool _disconnectedByServer;
        private bool _transportFailed;
        private string _disconnectMessage;
        private bool _disposed;

        public NgoSceneSession(NetworkManager manager = null)
        {
            NetworkManager.OnInstantiated += OnInstantiated;
            NetworkManager.OnDestroying += OnDestroying;
            Attach(manager != null ? manager : NetworkManager.Singleton);
        }

        public bool IsActive => _running && _manager != null && _manager.IsListening;
        public bool IsServer => _manager != null && _manager.IsServer;
        public ulong LocalClientId => _manager != null ? _manager.LocalClientId : 0;

        public IReadOnlyList<ulong> ConnectedClientIds =>
            _manager != null && _manager.IsServer ? _manager.ConnectedClientsIds : Array.Empty<ulong>();

        public event Action<NetworkSceneEvent> SceneEvent;
        public event Action<NetworkSessionEnded> Ended;

        public NetworkSceneEventStart LoadScene(string sceneNameOrPath, LoadSceneMode mode)
        {
            if (_sceneManager == null)
                return new NetworkSceneEventStart(NetworkSceneEventStatus.Failed,
                    "scene management is off (NetworkConfig.EnableSceneManagement) or no session runs");

            if (SceneUtility.GetBuildIndexByScenePath(sceneNameOrPath) < 0)
                return new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, "the scene is not in Build Settings");

            try
            {
                return Convert(_sceneManager.LoadScene(sceneNameOrPath, mode));
            }
            catch (Exception e)
            {
                return new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, e.Message);
            }
        }

        public NetworkSceneEventStart UnloadScene(Scene scene)
        {
            if (_sceneManager == null)
                return new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, "no session runs");

            try
            {
                return Convert(_sceneManager.UnloadScene(scene));
            }
            catch (Exception e)
            {
                return new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, e.Message);
            }
        }

        public bool IsSceneLoaded(Scene scene) => scene.IsValid() && scene.isLoaded;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            NetworkManager.OnInstantiated -= OnInstantiated;
            NetworkManager.OnDestroying -= OnDestroying;
            Detach();
            SceneEvent = null;
            Ended = null;
        }

        private static NetworkSceneEventStart Convert(SceneEventProgressStatus status) => status switch
        {
            SceneEventProgressStatus.Started => NetworkSceneEventStart.Started,
            SceneEventProgressStatus.SceneEventInProgress => new NetworkSceneEventStart(NetworkSceneEventStatus.Busy, status.ToString()),
            _ => new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, status.ToString()),
        };

        #region NetworkManager

        private void OnInstantiated(NetworkManager manager)
        {
            if (_manager == null)
                Attach(manager);
        }

        private void OnDestroying(NetworkManager manager)
        {
            if (manager != _manager)
                return;

            Stop();
            Detach();
            if (NetworkManager.Singleton != null && NetworkManager.Singleton != manager)
                Attach(NetworkManager.Singleton);
        }

        private void Attach(NetworkManager manager)
        {
            if (manager == null || manager == _manager || _disposed)
                return;

            Detach();
            _manager = manager;
            _manager.OnServerStarted += OnStarted;
            _manager.OnClientStarted += OnStarted;
            _manager.OnServerStopped += OnStopped;
            _manager.OnClientStopped += OnStopped;
            _manager.OnClientConnectedCallback += OnClientConnected;
            _manager.OnClientDisconnectCallback += OnClientDisconnected;
            _manager.OnTransportFailure += OnTransportFailure;

            if (_manager.IsListening)
                OnStarted();
        }

        private void Detach()
        {
            UnhookScenes();
            if (_manager == null)
                return;

            _manager.OnServerStarted -= OnStarted;
            _manager.OnClientStarted -= OnStarted;
            _manager.OnServerStopped -= OnStopped;
            _manager.OnClientStopped -= OnStopped;
            _manager.OnClientConnectedCallback -= OnClientConnected;
            _manager.OnClientDisconnectCallback -= OnClientDisconnected;
            _manager.OnTransportFailure -= OnTransportFailure;
            _manager = null;
        }

        // A host raises both OnServerStarted and OnClientStarted
        private void OnStarted()
        {
            if (_running || _manager == null)
                return;

            _running = true;
            _wasServer = _manager.IsServer;
            _wasConnected = false;
            _disconnectedByServer = false;
            _transportFailed = false;
            _disconnectMessage = null;
            HookScenes();
        }

        // A host raises both OnClientStopped and OnServerStopped
        private void OnStopped(bool _) => Stop();

        private void Stop()
        {
            if (_running == false)
                return;

            _running = false;
            UnhookScenes();

            NetworkSessionEndReason reason;
            if (_transportFailed)
                reason = NetworkSessionEndReason.TransportFailure;
            else if (_wasServer)
                reason = NetworkSessionEndReason.LocalShutdown;
            else if (_disconnectedByServer)
                reason = _wasConnected ? NetworkSessionEndReason.Disconnected : NetworkSessionEndReason.ConnectionFailed;
            else
                reason = NetworkSessionEndReason.LocalShutdown;

            var ended = new NetworkSessionEnded(reason, _disconnectMessage, _wasServer);
            try
            {
                Ended?.Invoke(ended);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void OnClientConnected(ulong clientId)
        {
            if (_manager != null && _manager.IsServer == false && clientId == _manager.LocalClientId)
                _wasConnected = true;
        }

        private void OnClientDisconnected(ulong clientId)
        {
            // A client only hears about its own connection. During our own Shutdown it's not the server's doing.
            if (_manager == null || _manager.IsServer || _manager.ShutdownInProgress)
                return;

            _disconnectedByServer = true;
            _disconnectMessage = _manager.DisconnectReason;
        }

        private void OnTransportFailure() => _transportFailed = true;

        #endregion

        #region Scene events

        private void HookScenes()
        {
            UnhookScenes();
            _sceneManager = _manager != null ? _manager.SceneManager : null;
            if (_sceneManager != null)
                _sceneManager.OnSceneEvent += OnSceneEvent;
        }

        private void UnhookScenes()
        {
            if (_sceneManager != null)
                _sceneManager.OnSceneEvent -= OnSceneEvent;
            _sceneManager = null;
        }

        private void OnSceneEvent(SceneEvent e)
        {
            NetworkSceneEventType type;
            switch (e.SceneEventType)
            {
                case SceneEventType.Load: type = NetworkSceneEventType.Load; break;
                case SceneEventType.LoadComplete: type = NetworkSceneEventType.LoadComplete; break;
                case SceneEventType.LoadEventCompleted: type = NetworkSceneEventType.LoadEventCompleted; break;
                case SceneEventType.Unload: type = NetworkSceneEventType.Unload; break;
                case SceneEventType.UnloadComplete: type = NetworkSceneEventType.UnloadComplete; break;
                case SceneEventType.UnloadEventCompleted: type = NetworkSceneEventType.UnloadEventCompleted; break;
                default: return;
            }

            var activation = type == NetworkSceneEventType.Load && e.AsyncOperation != null
                ? new AsyncOperationActivation(e.AsyncOperation)
                : null;

            SceneEvent?.Invoke(new NetworkSceneEvent(type, e.SceneName, e.LoadSceneMode, e.ClientId, e.Scene, activation,
                e.ClientsThatCompleted, e.ClientsThatTimedOut));
        }

        /// <summary>Holds a scene before it activates. While held, Unity runs no later scene or asset operation, so the
        /// adapter holds only until the state machine reaches its scene step (or the hold timeout).</summary>
        private sealed class AsyncOperationActivation : ISceneActivation
        {
            private readonly AsyncOperation _operation;

            public AsyncOperationActivation(AsyncOperation operation) => _operation = operation;

            public void Hold()
            {
                if (_operation.isDone == false)
                    _operation.allowSceneActivation = false;
            }

            public void Release() => _operation.allowSceneActivation = true;
        }

        #endregion
    }
}
