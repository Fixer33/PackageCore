using System;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Editor.Tests.Content
{
    /// <summary>
    /// Addressables settings, groups and assets in a temporary folder of the project, deleted on dispose. The settings
    /// are not the project's default settings, so nothing of the project's own setup is touched.
    /// </summary>
    public sealed class TempAddressables : IDisposable
    {
        public const string Root = "Assets/__BundleContentTests";

        public AddressableAssetSettings Settings { get; }

        public TempAddressables()
        {
            AssetDatabase.DeleteAsset(Root);
            AssetDatabase.CreateFolder("Assets", "__BundleContentTests");
            AssetDatabase.CreateFolder(Root, "Config");
            Settings = AddressableAssetSettings.Create(Root + "/Config", "TestAddressableAssetSettings", false, true);
        }

        public AddressableAssetGroup CreateGroup(string name,
            BundledAssetGroupSchema.BundlePackingMode mode = BundledAssetGroupSchema.BundlePackingMode.PackTogether)
        {
            var group = Settings.CreateGroup(name, false, false, false, null, typeof(BundledAssetGroupSchema));
            group.GetSchema<BundledAssetGroupSchema>().BundleMode = mode;
            return group;
        }

        /// <summary>Saves <paramref name="asset"/> as <c>Root/name.asset</c> and returns its path.</summary>
        public string Save(Object asset, string name)
        {
            var path = $"{Root}/{name}.asset";
            AssetDatabase.CreateAsset(asset, path);
            return path;
        }

        public T Create<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            Save(asset, name);
            return asset;
        }

        public BundleTestHolder CreateHolder(string name, params Object[] targets)
        {
            var holder = ScriptableObject.CreateInstance<BundleTestHolder>();
            holder.Targets = targets;
            Save(holder, name);
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssetIfDirty(holder);
            return holder;
        }

        public AddressableAssetEntry AddEntry(AddressableAssetGroup group, Object asset)
        {
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            var entry = Settings.CreateOrMoveEntry(guid, group, false, false);
            entry.address = AssetDatabase.GetAssetPath(asset);
            return entry;
        }

        public static string PathOf(Object asset) => AssetDatabase.GetAssetPath(asset);

        public void Dispose()
        {
            AssetDatabase.DeleteAsset(Root);
            AssetDatabase.Refresh();
        }
    }
}
