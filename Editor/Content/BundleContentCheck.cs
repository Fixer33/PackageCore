using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Core.Editor.Content
{
    /// <summary>
    /// Checks what the player and the Addressables bundles will contain, from asset dependencies (no content build
    /// needed). Runs before every player build and from the menu <i>Tools/Fixer33/Content/Check bundle content</i>.
    /// </summary>
    /// <remarks>
    /// Assets whose type is marked <see cref="SingleInstanceAssetAttribute"/> (or implements
    /// <see cref="ISingleInstanceAsset"/>) must be copied to one place only. When the player and a bundle, or two
    /// bundles, would each get a copy, that is an error and fails the build: a second copy keeps its own runtime state
    /// and save keys. Other duplicated assets (fonts, shaders, materials) are only warned about.
    /// </remarks>
    public sealed class BundleContentCheck : IPreprocessBuildWithReport
    {
        /// <summary>The name under which a copy built into the player is reported.</summary>
        public const string PlayerData = "player data";

        private const int MaxListedDuplicates = 60;

        public sealed class Result
        {
            /// <summary>Single-instance asset path → places that would each get a copy of it (errors).</summary>
            public readonly SortedDictionary<string, SortedSet<string>> SingleInstanceCopies = new();

            /// <summary>Asset path → places that would each get a copy, every asset (single-instance ones too).</summary>
            public readonly SortedDictionary<string, SortedSet<string>> Duplicates = new();

            /// <summary>Bundles that were analyzed.</summary>
            public int BundleCount;

            /// <summary>Duplicated assets that are not single-instance ones (warnings).</summary>
            public IEnumerable<KeyValuePair<string, SortedSet<string>>> WarningDuplicates =>
                Duplicates.Where(pair => SingleInstanceCopies.ContainsKey(pair.Key) == false);

            public bool HasErrors => SingleInstanceCopies.Count > 0;
        }

        // After the Addressables setup and the variant filter, before Addressables builds its content (order 1)
        public int callbackOrder => -10;

        public void OnPreprocessBuild(BuildReport report)
        {
            var result = AnalyzeProject();
            Log(result);

            if (result.HasErrors)
                throw new BuildFailedException(
                    $"{result.SingleInstanceCopies.Count} single-instance asset(s) would exist more than once at runtime. " +
                    "See the [BundleContentCheck] error in the Console.");
        }

        [MenuItem("Tools/Fixer33/Content/Check bundle content")]
        private static void CheckFromMenu()
        {
            if (AddressableAssetSettingsDefaultObject.GetSettings(false) == null)
            {
                Debug.Log("[BundleContentCheck] The project has no Addressables settings, so there are no bundles to check.");
                return;
            }

            Log(AnalyzeProject());
        }

        /// <summary>Analyzes the project's Addressables groups and player content.</summary>
        public static Result AnalyzeProject() => AnalyzeProject(AddressableAssetSettingsDefaultObject.GetSettings(false));

        public static Result AnalyzeProject(AddressableAssetSettings settings) =>
            Analyze(CollectBundles(settings), PlayerRoots(), IsSingleInstance);

        /// <param name="bundles">Bundle name → asset paths explicitly placed in it.</param>
        /// <param name="playerRoots">Assets that are built into the player itself.</param>
        /// <param name="isSingleInstance">Whether an asset path is a single-instance asset.</param>
        public static Result Analyze(IReadOnlyDictionary<string, List<string>> bundles, IEnumerable<string> playerRoots,
            Func<string, bool> isSingleInstance)
        {
            var result = new Result { BundleCount = bundles.Count };
            var addressable = new HashSet<string>(bundles.Values.SelectMany(paths => paths));
            var copies = new Dictionary<string, SortedSet<string>>();

            // The player gets a copy of everything it references, addressable or not
            foreach (var path in AssetDatabase.GetDependencies(playerRoots.ToArray(), true).Where(IsContent))
                AddTo(copies, path, PlayerData);

            foreach (var bundle in bundles)
            {
                foreach (var path in CollectBundleContents(bundle.Value, addressable))
                    AddTo(copies, path, bundle.Key);
            }

            foreach (var pair in copies)
            {
                // Copies inside the player alone are not duplicates: the player is one place
                if (pair.Value.Count <= 1)
                    continue;

                result.Duplicates.Add(pair.Key, pair.Value);
                if (isSingleInstance != null && isSingleInstance(pair.Key))
                    result.SingleInstanceCopies.Add(pair.Key, pair.Value);
            }

            return result;
        }

        // A bundle holds its own entries plus everything they reference that is not addressable itself
        private static IEnumerable<string> CollectBundleContents(List<string> entries, HashSet<string> addressable)
        {
            var visited = new HashSet<string>(entries);
            var pending = new Stack<string>(visited);
            while (pending.Count > 0)
            {
                var path = pending.Pop();
                if (IsContent(path))
                    yield return path;

                foreach (var dependency in AssetDatabase.GetDependencies(path, false))
                {
                    if (addressable.Contains(dependency) == false && visited.Add(dependency))
                        pending.Push(dependency);
                }
            }
        }

        /// <summary>Bundle name → assets explicitly in it, for groups that are included in the build.</summary>
        public static Dictionary<string, List<string>> CollectBundles(AddressableAssetSettings settings)
        {
            var bundles = new Dictionary<string, List<string>>();
            if (settings == null)
                return bundles;

            foreach (var group in settings.groups)
            {
                if (group == null)
                    continue;

                var schema = group.GetSchema<BundledAssetGroupSchema>();
                if (schema == null || schema.IncludeInBuild == false)
                    continue;

                var entries = new List<AddressableAssetEntry>();
                group.GatherAllAssets(entries, true, true, false);

                foreach (var entry in entries)
                {
                    // Skips folders and the built-in pseudo entries
                    if (string.IsNullOrEmpty(entry.AssetPath) || AssetDatabase.IsValidFolder(entry.AssetPath) ||
                        (entry.AssetPath.StartsWith("Assets/") == false && entry.AssetPath.StartsWith("Packages/") == false))
                        continue;

                    var name = BundleName(group, schema, entry);
                    if (bundles.TryGetValue(name, out var paths) == false)
                        bundles.Add(name, paths = new List<string>());
                    paths.Add(entry.AssetPath);
                }
            }

            return bundles;
        }

        private static string BundleName(AddressableAssetGroup group, BundledAssetGroupSchema schema, AddressableAssetEntry entry)
        {
            return schema.BundleMode switch
            {
                BundledAssetGroupSchema.BundlePackingMode.PackSeparately => $"{group.Name} / {entry.address}",
                BundledAssetGroupSchema.BundlePackingMode.PackTogetherByLabel =>
                    $"{group.Name} / {string.Join("+", entry.labels.OrderBy(label => label))}",
                _ => group.Name
            };
        }

        /// <summary>Everything the player build starts from: enabled scenes, Resources and preloaded assets.</summary>
        public static IEnumerable<string> PlayerRoots()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path);
            var resources = AssetDatabase.GetAllAssetPaths().Where(path =>
                path.Contains("/Resources/") && path.Contains("/Editor/") == false && AssetDatabase.IsValidFolder(path) == false);
            var preloaded = PlayerSettings.GetPreloadedAssets().Where(asset => asset != null).Select(AssetDatabase.GetAssetPath);

            return scenes.Concat(resources).Concat(preloaded).Where(path => string.IsNullOrEmpty(path) == false).Distinct();
        }

        private static bool IsContent(string path) =>
            path.EndsWith(".cs") == false && path.EndsWith(".dll") == false && path.EndsWith(".asmdef") == false;

        /// <summary>True when the asset's main type is a <see cref="ScriptableObject"/> marked as single-instance.</summary>
        public static bool IsSingleInstance(string path)
        {
            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && typeof(ScriptableObject).IsAssignableFrom(type) && SingleInstanceAsset.IsMarked(type);
        }

        private static void AddTo(IDictionary<string, SortedSet<string>> map, string key, string value)
        {
            if (map.TryGetValue(key, out var set) == false)
                map.Add(key, set = new SortedSet<string>(StringComparer.Ordinal));
            set.Add(value);
        }

        public static string DescribeDuplicates(Result result)
        {
            var warnings = result.WarningDuplicates.ToList();
            var message = new StringBuilder(
                $"[BundleContentCheck] {warnings.Count} asset(s) would be copied into more than one place:");
            foreach (var pair in warnings.Take(MaxListedDuplicates))
                message.Append($"\n{pair.Key}  <-  {string.Join(", ", pair.Value)}");
            if (warnings.Count > MaxListedDuplicates)
                message.Append($"\n... and {warnings.Count - MaxListedDuplicates} more");
            return message.ToString();
        }

        public static string DescribeErrors(Result result)
        {
            var message = new StringBuilder(
                "[BundleContentCheck] Single-instance assets (marked [SingleInstanceAsset]) must exist once at runtime, " +
                "but each of these would be copied into several places. Reference them only from the player build, or " +
                "make them reachable from one bundle only (and inject them instead of referencing them from prefabs):");
            foreach (var pair in result.SingleInstanceCopies)
                message.Append($"\n{pair.Key}  <-  {string.Join(", ", pair.Value)}");
            return message.ToString();
        }

        private static void Log(Result result)
        {
            var warnings = result.WarningDuplicates.Count();
            if (warnings > 0)
                Debug.LogWarning(DescribeDuplicates(result));

            if (result.HasErrors)
                Debug.LogError(DescribeErrors(result));
            else
                Debug.Log($"[BundleContentCheck] {result.BundleCount} bundle(s) checked, no single-instance asset is " +
                          $"duplicated. Other duplicated assets: {warnings}.");
        }
    }
}
