using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Zenject;

namespace Core.States
{
    /// <summary>
    /// An extension stored on a <see cref="GameStateDefinition"/> (as <c>[SerializeReference]</c>) that takes part in
    /// entering and exiting that state. Other packages add their own: ui-core adds the state's views this way.
    /// </summary>
    /// <remarks>
    /// <para>A module instance lives inside a shared asset, so it must keep no per-run state in fields. Keep runtime
    /// objects in the state container instead (bind them in <see cref="InstallBindings"/>, resolve them in the other
    /// hooks through <see cref="GameStateContext.Container"/>).</para>
    /// <para>Order when entering: installers → <see cref="InstallBindings"/> → IInitializable → scenes →
    /// <see cref="EnterAsync"/> → <see cref="IAsyncInitializable"/>. When exiting: <see cref="ExitAsync"/> → scenes
    /// unloaded → container disposed (controllers) → <see cref="Release"/> → content scope disposed. Modules run in
    /// list order when entering and in reverse order when exiting.</para>
    /// <para>Mark subclasses <c>[Serializable]</c>.</para>
    /// </remarks>
    [Serializable]
    public abstract class GameStateModule
    {
        /// <summary>Binds what the module needs into the state container. Runs after the state's installers.</summary>
        public virtual void InstallBindings(GameStateContext state)
        {
        }

        /// <summary>Runs after the state's scenes are loaded and before controllers' <see cref="IAsyncInitializable"/>
        /// (for example to preload views). Throwing fails the transition.</summary>
        public virtual UniTask EnterAsync(GameStateContext state, IProgress<float> progress, CancellationToken ct) =>
            UniTask.CompletedTask;

        /// <summary>First step of leaving the state, while everything still exists (for example to hide views).
        /// Exceptions are logged; exiting continues.</summary>
        public virtual UniTask ExitAsync(GameStateContext state) => UniTask.CompletedTask;

        /// <summary>Runs after the state's controllers are disposed and before its content scope releases its assets
        /// (for example to destroy view instances). Exceptions are logged; exiting continues.</summary>
        public virtual void Release(GameStateContext state)
        {
        }

        /// <summary>Short text for the inspector and the states graph.</summary>
        public virtual string Describe() => GetType().Name;
    }

    /// <summary>
    /// An extension stored on <see cref="GameStatesConfig"/> (as <c>[SerializeReference]</c>) that installs global
    /// bindings next to the state machine. ui-core adds the global views this way. Same rules as
    /// <see cref="GameStateModule"/>: no per-run state in fields.
    /// </summary>
    [Serializable]
    public abstract class GameStatesConfigModule
    {
        /// <summary>Binds into the global container (usually ProjectContext), during <see cref="GameStatesInstaller"/>.</summary>
        public virtual void InstallBindings(DiContainer globalContainer, GameStatesConfig config)
        {
        }

        /// <summary>Short text for the inspector and the states graph.</summary>
        public virtual string Describe() => GetType().Name;
    }
}
