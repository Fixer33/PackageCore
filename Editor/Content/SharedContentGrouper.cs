using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Core.Editor.Content
{
    /// <summary>
    /// Fixes "copied into several bundles" warnings of <see cref="BundleContentCheck"/>: every asset that two or more
    /// bundles would each copy becomes Addressable in the group <see cref="GroupName"/>, labeled by the set of bundles
    /// that use it. That group packs by label, so assets used by exactly the same bundles share one bundle, and loading
    /// something never drags in content only others need. Run it again after content changes (menu
    /// <i>Tools/Fixer33/Content/Regroup shared content</i>); it only touches this group and its <c>share-</c> labels
    /// (labels that entries of other groups still use stay in the label table).
    /// </summary>
    /// <remarks>
    /// An asset the player build also contains is shared too: that copy stays, but bundles no longer add one each.
    /// Assets that cannot or should not be Addressable are left alone: Resources, Editor folders, scripts, scenes,
    /// lighting data and files that also hold editor-only objects (the version data hidden in many materials and shader
    /// graphs; a bundle takes the whole file and the player then logs "referenced script is missing").
    /// </remarks>
    public static class SharedContentGrouper
    {
        public const string GroupName = "Shared Content";
        public const string LabelPrefix = "share-";
        private const int MaxPasses = 10;

        [MenuItem("Tools/Fixer33/Content/Regroup shared content")]
        private static void RegroupFromMenu()
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                Debug.Log("[SharedContentGrouper] The project has no Addressables settings.");
                return;
            }

            Debug.Log(Describe(settings, Regroup(settings)));
        }

        /// <summary>Rebuilds the shared group. Returns how many assets it holds.</summary>
        public static int Regroup(AddressableAssetSettings settings)
        {
            var group = settings.FindGroup(GroupName);
            if (group != null)
            {
                foreach (var entry in group.entries.ToList())
                    settings.RemoveAssetEntry(entry.guid, false);
            }

            // Only this group's labels: entries of other groups may use share- labels too (e.g. shared groups a project
            // made before this tool), and a label missing from the table makes Addressables ignore it, so such a group
            // would silently pack into one bundle
            var usedElsewhere = settings.groups.Where(g => g != null && g.Name != GroupName)
                .SelectMany(g => g.entries).SelectMany(e => e.labels).ToHashSet();
            foreach (var label in settings.GetLabels().Where(label => label.StartsWith(LabelPrefix)).ToList())
            {
                if (usedElsewhere.Contains(label) == false)
                    settings.RemoveLabel(label, false);
            }

            // Sharing an asset can reveal that something it references is now copied twice, so repeat until stable
            for (var pass = 0; pass < MaxPasses; pass++)
            {
                var candidates = BundleContentCheck.AnalyzeProject(settings).Duplicates
                    .Select(pair => (path: pair.Key, users: pair.Value.Where(place => place != BundleContentCheck.PlayerData).ToList()))
                    .Where(item => item.users.Count > 1 && CanBeShared(item.path))
                    .Where(item => settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(item.path)) == null)
                    .ToList();
                if (candidates.Count == 0)
                    break;

                group = GetOrCreateGroup(settings);
                foreach (var (path, users) in candidates)
                {
                    var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group, false, false);
                    if (entry == null)
                        continue;

                    // Nothing loads these by address; square brackets in one would fail the content build
                    entry.address = path.Replace('[', '(').Replace(']', ')');
                    var label = UsersLabel(users);
                    settings.AddLabel(label, false);
                    entry.SetLabel(label, true, false, false);
                }
            }

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();
            return settings.FindGroup(GroupName)?.entries.Count ?? 0;
        }

        // The same users always give the same label, so bundle names stay stable between runs
        public static string UsersLabel(IEnumerable<string> users)
        {
            using var hasher = MD5.Create();
            var joined = string.Join("|", users.OrderBy(name => name, StringComparer.Ordinal));
            var hash = hasher.ComputeHash(Encoding.UTF8.GetBytes(joined));
            return LabelPrefix + BitConverter.ToString(hash, 0, 5).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static bool CanBeShared(string path)
        {
            if (path.Contains("/Resources/") || path.Contains("/Editor/"))
                return false;

            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && type != typeof(MonoScript) && type != typeof(SceneAsset) &&
                   type != typeof(DefaultAsset) && type != typeof(LightingDataAsset) &&
                   HasEditorOnlyObjects(path) == false;
        }

        /// <summary>
        /// True when the file also holds editor-only objects, like the version data hidden in many materials and shader
        /// graphs. Left as a plain dependency, such an asset brings only what is used.
        /// </summary>
        public static bool HasEditorOnlyObjects(string path)
        {
            if (path.EndsWith(".unity"))
                return false;

            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (item == null)
                    return true; // an object whose script cannot be loaded at all

                var script = item switch
                {
                    ScriptableObject data => MonoScript.FromScriptableObject(data),
                    MonoBehaviour behaviour => MonoScript.FromMonoBehaviour(behaviour),
                    _ => null
                };
                if (script == null)
                    continue;

                var scriptClass = script.GetClass();
                if (scriptClass == null || scriptClass.Assembly.GetName().Name.Contains("Editor"))
                    return true;
            }

            return false;
        }

        private static AddressableAssetGroup GetOrCreateGroup(AddressableAssetSettings settings)
        {
            var group = settings.FindGroup(GroupName);
            if (group == null)
            {
                group = settings.CreateGroup(GroupName, false, false, false, null,
                    typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
                var created = group.GetSchema<BundledAssetGroupSchema>();
                created.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
                created.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
                created.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
                created.IncludeInBuild = true;
            }

            var schema = group.GetSchema<BundledAssetGroupSchema>();
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogetherByLabel;
            EditorUtility.SetDirty(schema);
            return group;
        }

        public static string Describe(AddressableAssetSettings settings, int shared)
        {
            var left = BundleContentCheck.AnalyzeProject(settings).Duplicates;
            var betweenBundles = left.Count(pair => pair.Value.Count(place => place != BundleContentCheck.PlayerData) > 1);
            var labels = settings.GetLabels().Count(label => label.StartsWith(LabelPrefix));
            return $"[SharedContentGrouper] {shared} shared asset(s) in '{GroupName}', {labels} shared bundle(s). " +
                   $"Still copied somewhere: {left.Count}, {betweenBundles} of them into more than one bundle.";
        }
    }
}
