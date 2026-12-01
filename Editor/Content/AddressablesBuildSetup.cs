using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Core.Editor.Content
{
    /// <summary>
    /// Makes every player build also build the Addressables content. Addressables only does so when its settings say
    /// "Build Addressables on Player Build" and, by default, that setting follows a per-machine editor preference, so
    /// one machine could ship a player without (or with stale) content. This step sets it to "Build with Player" in the
    /// project's Addressables settings before Addressables' own build step (order 1) runs.
    /// </summary>
    public sealed class AddressablesBuildSetup : BuildPlayerProcessor
    {
        /// <summary>A <see cref="BuildPlayerProcessor"/> step, because Addressables decides and builds in its own
        /// <c>PrepareForBuild</c> (order 1), before any <c>IPreprocessBuildWithReport</c> callback. Runs before the
        /// variant filter (-20) as well.</summary>
        public override int callbackOrder => -30;

        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext) =>
            Ensure(AddressableAssetSettingsDefaultObject.GetSettings(false));

        /// <summary>Returns true when the setting had to be changed (and the settings asset saved).</summary>
        public static bool Ensure(AddressableAssetSettings settings)
        {
            if (settings == null ||
                settings.BuildAddressablesWithPlayerBuild == AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer)
                return false;

            Debug.Log("[AddressablesBuildSetup] Setting 'Build Addressables on Player Build' to 'Build with Player' " +
                      $"(it was {settings.BuildAddressablesWithPlayerBuild}).");
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return true;
        }
    }
}
