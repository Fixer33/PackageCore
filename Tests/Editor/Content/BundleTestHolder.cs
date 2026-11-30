using UnityEngine;

namespace Core.Editor.Tests.Content
{
    /// <summary>Test asset that references other assets, so they become its dependencies.</summary>
    public class BundleTestHolder : ScriptableObject
    {
        public Object[] Targets;
    }
}
