using UnityEngine;

namespace Core.Services
{
    /// <summary>
    /// Base of every service. Services are single-instance assets: prefabs in Addressables bundles must not reference
    /// them; inject them instead (see <see cref="SingleInstanceAssetAttribute"/>).
    /// </summary>
    [SingleInstanceAsset]
    [CreateAssetMenu(fileName = "FILENAME", menuName = "MENUNAME", order = 0)]
    public abstract class ServiceScriptableObject : ScriptableObject, IService
    {
        public bool IsServiceInitialized { get; protected set; }
        
        public abstract void InitializeService();

        public virtual void DisposeService()
        {
            IsServiceInitialized = false;
        }
    }
}