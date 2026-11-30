using System;

namespace Core
{
    /// <summary>
    /// Marks a ScriptableObject type whose assets hold runtime state or save keys (services, saved data, configs that
    /// change at runtime, game state definitions). Such an asset must exist exactly once at runtime: it must never be
    /// copied into an Addressables bundle and the player build at the same time, or into two bundles.
    /// </summary>
    /// <remarks>
    /// Prefabs and scenes that go into bundles must not serialize references to these assets. They get them by
    /// injection from the global or state container instead. The build check (see the Game States design, §7.1)
    /// reports every violation. Inherited by subclasses. <see cref="ISingleInstanceAsset"/> has the same meaning.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class SingleInstanceAssetAttribute : Attribute
    {
    }

    /// <summary>Same meaning as <see cref="SingleInstanceAssetAttribute"/>, for types that prefer an interface.</summary>
    public interface ISingleInstanceAsset
    {
    }

    public static class SingleInstanceAsset
    {
        /// <summary>True when <paramref name="type"/> is marked with <see cref="SingleInstanceAssetAttribute"/>
        /// (directly or on a base class) or implements <see cref="ISingleInstanceAsset"/>.</summary>
        public static bool IsMarked(Type type)
        {
            if (type == null)
                return false;

            return typeof(ISingleInstanceAsset).IsAssignableFrom(type) ||
                   Attribute.IsDefined(type, typeof(SingleInstanceAssetAttribute), true);
        }
    }
}
