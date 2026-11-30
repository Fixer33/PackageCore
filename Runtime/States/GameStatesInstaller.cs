using System;
using Core.Content;
using Core.Layout;
using UnityEngine;
using Zenject;

namespace Core.States
{
    /// <summary>
    /// Installs the game state system into the global container. Add it to the ProjectContext, after the
    /// <c>ServiceInstaller</c>. Binds:
    /// <list type="bullet">
    /// <item><see cref="GameStatesConfig"/> (the referenced asset)</item>
    /// <item><see cref="IGameStateMachine"/> / <see cref="GameStateMachine"/> (non-lazy; enters the initial state once
    /// services are initialized)</item>
    /// <item>The global <see cref="ContentScope"/>, unnamed and with id <see cref="ContentScope.GlobalId"/>
    /// (disposed with the container)</item>
    /// <item><see cref="IScreenLayoutService"/> / <see cref="ScreenLayoutService"/></item>
    /// <item>whatever the config's modules bind</item>
    /// </list>
    /// </summary>
    [CreateAssetMenu(fileName = "Game States Installer", menuName = "Installers/Game States", order = 1)]
    public class GameStatesInstaller : ScriptableObjectInstaller
    {
        [SerializeField] private GameStatesConfig _config;

        public override void InstallBindings() => Install(Container, _config);

        /// <summary>Installs the same bindings as the asset, for projects that use their own installer.</summary>
        public static void Install(DiContainer container, GameStatesConfig config)
        {
            if (config == null)
                throw new InvalidOperationException("Game States Installer has no config.");

            container.BindInstance(config);

            var globalContent = new ContentScope(ContentScope.GlobalId);
            container.Bind<ContentScope>().FromInstance(globalContent);
            container.Bind<ContentScope>().WithId(ContentScope.GlobalId).FromInstance(globalContent);
            container.Bind<IDisposable>().FromInstance(globalContent);

            container.BindInterfacesAndSelfTo<ScreenLayoutService>().AsSingle().NonLazy();
            container.BindInterfacesAndSelfTo<GameStateMachine>().AsSingle().NonLazy();

            foreach (var module in config.Modules)
                module?.InstallBindings(container, config);
        }
    }
}
