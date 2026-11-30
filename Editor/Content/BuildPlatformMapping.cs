using System;
using System.Collections.Generic;
using System.Linq;
using Core.Utilities;
using UnityEditor;
using UnityEditor.Build;

namespace Core.Editor.Content
{
    /// <summary>
    /// Maps a build target to the <see cref="PlatformSpecification"/> that <see cref="PlatformUtility.CurrentPlatform"/>
    /// has in a player built for it (the same compile defines, read for the build target instead of the running player).
    /// </summary>
    public static class BuildPlatformMapping
    {
        public const string SamsungDefine = "SAMSUNG_BUILD";
        public const string YouTubeDefine = "YOUTUBE_BUILD";

        /// <summary>
        /// Mirrors <see cref="PlatformUtility"/>: Android is Google Play, or Samsung with <c>SAMSUNG_BUILD</c>; WebGL is
        /// <see cref="PlatformSpecification.WebDesktop"/> (mobile browsers are not told apart); Epic builds are Windows.
        /// Targets without a platform (Linux, consoles, ...) give <see cref="PlatformSpecification.None"/>.
        /// </summary>
        public static PlatformSpecification ForTarget(BuildTarget target, bool samsungBuild) =>
            ForTarget(target, samsungBuild, false);

        /// <summary>
        /// As <see cref="ForTarget(BuildTarget, bool)"/>; a WebGL build with <c>YOUTUBE_BUILD</c> is
        /// <see cref="PlatformSpecification.YouTube"/> (both form factors: the player decides mobile or desktop at
        /// startup, so a YouTube build keeps the variants of both).
        /// </summary>
        public static PlatformSpecification ForTarget(BuildTarget target, bool samsungBuild, bool youTubeBuild)
        {
            switch (target)
            {
                case BuildTarget.StandaloneOSX: return PlatformSpecification.Mac;
                case BuildTarget.iOS: return PlatformSpecification.IOS;
                case BuildTarget.Android: return samsungBuild ? PlatformSpecification.Samsung : PlatformSpecification.GP;
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return PlatformSpecification.Windows;
                case BuildTarget.WSAPlayer: return PlatformSpecification.UWP;
                case BuildTarget.WebGL: return youTubeBuild ? PlatformSpecification.YouTube : PlatformSpecification.WebDesktop;
                default: return PlatformSpecification.None;
            }
        }

        /// <summary>The platform for <paramref name="target"/> with the given compile defines.</summary>
        public static PlatformSpecification ForTarget(BuildTarget target, IEnumerable<string> defines)
        {
            var list = defines as ICollection<string> ?? defines?.ToArray();
            return ForTarget(target, HasSamsungDefine(list), HasYouTubeDefine(list));
        }

        /// <summary>
        /// The platform for <paramref name="target"/>, reading <c>SAMSUNG_BUILD</c> and <c>YOUTUBE_BUILD</c> from the
        /// project's defines.
        /// </summary>
        public static PlatformSpecification ForTarget(BuildTarget target) => ForTarget(target, GetDefines(target));

        /// <summary>The platform of the editor's active build target.</summary>
        public static PlatformSpecification ForActiveBuildTarget() => ForTarget(EditorUserBuildSettings.activeBuildTarget);

        public static bool HasSamsungDefine(IEnumerable<string> defines) =>
            defines != null && defines.Contains(SamsungDefine);

        public static bool HasYouTubeDefine(IEnumerable<string> defines) =>
            defines != null && defines.Contains(YouTubeDefine);

        /// <summary>
        /// The compile defines a build for <paramref name="target"/> uses. For the active build target that includes
        /// the active build profile's; for others, the Player Settings defines.
        /// </summary>
        public static string[] GetDefines(BuildTarget target)
        {
            if (target == EditorUserBuildSettings.activeBuildTarget)
                return EditorUserBuildSettings.activeScriptCompilationDefines ?? Array.Empty<string>();

            var group = BuildPipeline.GetBuildTargetGroup(target);
            var symbols = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group));
            return (symbols ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
