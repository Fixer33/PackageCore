using System;
using Zenject;

namespace Core.Editor.Tests.States
{
    /// <summary>Installs whatever the test asks for into the state container.</summary>
    public sealed class TestInstaller : ScriptableObjectInstaller
    {
        public Action<DiContainer> OnInstall;

        public override void InstallBindings() => OnInstall?.Invoke(Container);
    }
}
