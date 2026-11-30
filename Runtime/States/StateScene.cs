using System;
using System.IO;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Core.States
{
    /// <summary>Where a state's scene comes from.</summary>
    public enum StateSceneSource
    {
        /// <summary>Loaded through the state's <see cref="Core.Content.ContentScope"/> from <see cref="StateScene.Addressable"/>.</summary>
        Addressable = 0,
        /// <summary>Loaded with <c>SceneManager</c> by path; the scene must be in Build Settings.</summary>
        BuildSettings = 1,
        /// <summary>Loaded by a network scene manager (the Netcode for GameObjects adapter) through an
        /// <see cref="IStateSceneLoader"/> bound in the global container. The scene must be in Build Settings.</summary>
        Network = 2,
    }

    /// <summary>A scene that belongs to a game state. It is loaded when the state is entered and unloaded when it exits.</summary>
    [Serializable]
    public class StateScene
    {
        [SerializeField] private StateSceneSource _source = StateSceneSource.Addressable;
        [Tooltip("The scene, when Source is Addressable")]
        [SerializeField] private AssetReference _addressable;
        [Tooltip("Scene path (Assets/.../Name.unity), when Source is BuildSettings or Network")]
        [SerializeField] private string _scenePath;

        public StateScene()
        {
        }

        /// <summary>A BuildSettings or Network scene.</summary>
        public StateScene(StateSceneSource source, string scenePath)
        {
            _source = source;
            _scenePath = scenePath;
        }

        /// <summary>An Addressable scene.</summary>
        public StateScene(AssetReference addressable)
        {
            _source = StateSceneSource.Addressable;
            _addressable = addressable;
        }

        public StateSceneSource Source => _source;
        public AssetReference Addressable => _addressable;
        /// <summary>Asset path of a BuildSettings or Network scene.</summary>
        public string ScenePath => _scenePath;
        /// <summary>File name of <see cref="ScenePath"/> without extension.</summary>
        public string SceneName => string.IsNullOrEmpty(_scenePath) ? string.Empty : Path.GetFileNameWithoutExtension(_scenePath);

        /// <summary>True when the field that matches <see cref="Source"/> is filled in.</summary>
        public bool IsSet => _source == StateSceneSource.Addressable
            ? _addressable != null && _addressable.RuntimeKeyIsValid()
            : string.IsNullOrEmpty(_scenePath) == false;

        public override string ToString() => _source == StateSceneSource.Addressable
            ? $"Addressable {_addressable?.RuntimeKey}"
            : $"{_source} {_scenePath}";
    }
}
