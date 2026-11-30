using System;
using Core.States.Networking;
using UnityEngine;
using Zenject;

namespace Core.States.Netcode
{
    /// <summary>
    /// Game states over Netcode for GameObjects (Game States design §8.1): the host's <c>Network</c> state scenes load
    /// through <c>NetworkManager.SceneManager</c>, clients enter the matching state when the host loads its scene, and
    /// the end of the session sends the machine to the offline state. All behaviour is in
    /// <see cref="NetworkStateAdapter"/>; this class plugs in the Netcode session.
    /// </summary>
    /// <remarks>
    /// Bind it with <see cref="NetcodeStatesModule"/> on the <see cref="GameStatesConfig"/>, or with
    /// <see cref="Bind"/> from your own installer, in the same container as the state machine.
    /// </remarks>
    public sealed class NetcodeStateAdapter : NetworkStateAdapter
    {
        [Inject]
        public NetcodeStateAdapter(GameStatesConfig config, NetworkStateSettings settings, DiContainer container)
            : base(new NgoSceneSession(), config, settings, container)
        {
        }

        /// <summary>Binds the adapter (as itself, <see cref="NetworkStateAdapter"/>, <see cref="IStateSceneLoader"/>,
        /// <c>IInitializable</c>, <c>IDisposable</c>) and the settings. Call it in the container that has the
        /// <see cref="GameStatesInstaller"/> bindings.</summary>
        public static void Bind(DiContainer container, NetworkStateSettings settings)
        {
            if (container == null)
                throw new ArgumentNullException(nameof(container));

            settings ??= new NetworkStateSettings();
            if (settings.OfflineState == null)
                Debug.LogWarning("[GameStates/Network] No offline state is set: when the session ends, the adapter " +
                                 "won't change the state.");

            container.BindInstance(settings).IfNotBound();
            container.BindInterfacesAndSelfTo<NetcodeStateAdapter>().AsSingle();
            container.Bind<NetworkStateAdapter>().To<NetcodeStateAdapter>().FromResolve();
        }
    }

    /// <summary>
    /// Config module (<see cref="GameStatesConfig"/> → Modules → Add) that binds the <see cref="NetcodeStateAdapter"/>
    /// with its settings: offline state, client load timeout, activation hold timeout.
    /// </summary>
    [Serializable]
    public sealed class NetcodeStatesModule : GameStatesConfigModule
    {
        [SerializeField] private NetworkStateSettings _settings = new();

        public NetcodeStatesModule()
        {
        }

        public NetcodeStatesModule(NetworkStateSettings settings) => _settings = settings ?? new NetworkStateSettings();

        public NetworkStateSettings Settings => _settings;

        public override void InstallBindings(DiContainer globalContainer, GameStatesConfig config) =>
            NetcodeStateAdapter.Bind(globalContainer, _settings);

        public override string Describe() =>
            "Netcode adapter, offline: " + (_settings.OfflineState != null ? _settings.OfflineState.Id : "(none)");
    }
}
