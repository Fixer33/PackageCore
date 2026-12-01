using System;
using Core.Editor.Content;
using Core.Utilities;
using UnityEditor;
using UnityEngine;

namespace Core.Editor.Utilities
{
    /// <summary>
    /// Editor platform switch. One choice, stored per machine and per project (EditorPrefs):
    /// <list type="bullet">
    /// <item>Build target (default): the platform a build of the active build target runs as (<see cref="BuildPlatformMapping"/>).</item>
    /// <item>Simulate YouTube (Tools ▸ Platform Simulation ▸ Simulate YouTube).</item>
    /// </list>
    /// Whenever the result is YouTube (simulated, or a WebGL target with <c>YOUTUBE_BUILD</c>), mobile vs desktop comes
    /// from the Game view's target resolution: landscape (width ≥ height) → YouTubeDesktop, portrait → YouTubeMobile — the
    /// editor's stand-in for the device check a build makes. Decided once, before the first scene's Awake (after the
    /// play-mode domain reload, or on ExitingEditMode without domain reload), and fixed for the session even if the Game
    /// view is resized. Shown in the main window title and logged once per play session.
    /// </summary>
    [InitializeOnLoad]
    public static class PlatformSimulation
    {
        public const string MENU_SIMULATE_YOUTUBE = "Tools/Platform Simulation/Simulate YouTube";

        /// <summary>Raised when the choice changes (after <see cref="PlatformUtility.CurrentPlatform"/> is updated).</summary>
        public static event Action<PlatformSpecification> Changed;

        static PlatformSimulation()
        {
            // Import workers load editor code too; touching the main window title there opens a blank window per worker.
            if (AssetDatabase.IsAssetImportWorkerProcess())
                return;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.updateMainWindowTitle += OnUpdateMainWindowTitle;

            bool enteringPlayMode = EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying;
            bool playing = EditorApplication.isPlaying;
            // Domain reload while entering play mode: runs before the first scene's Awake
            Apply(log: playing || enteringPlayMode);
            EditorApplication.delayCall += EditorApplication.UpdateMainWindowTitle;
        }

        private static string PrefKey => "com.fixer33.core.SimulateYouTube." + PlayerSettings.productGUID;

        /// <summary>True when the editor simulates YouTube instead of the build target's platform.</summary>
        public static bool SimulateYouTube
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                EditorPrefs.SetBool(PrefKey, value);
                Apply(log: false);
                Changed?.Invoke(PlatformUtility.CurrentPlatform);
                if (EditorApplication.isPlaying)
                    Debug.LogWarning("[PlatformSimulation] Changed during play mode: objects and views already built keep the old platform. Restart play mode.");
            }
        }

        /// <summary>
        /// The platform a build of the active build target runs as (<see cref="BuildPlatformMapping.ForActiveBuildTarget"/>).
        /// A WebGL target with <c>YOUTUBE_BUILD</c> gives <see cref="PlatformSpecification.YouTube"/> (form factor decided by
        /// the Game view, see <see cref="Resolve(out string)"/>).
        /// </summary>
        public static PlatformSpecification BuildTargetPlatform => BuildPlatformMapping.ForActiveBuildTarget();

        /// <summary>The Game view's target resolution (what the player renders at), or false if there is none.</summary>
        public static bool TryGetGameViewSize(out int width, out int height)
        {
            PlayModeWindow.GetRenderingResolution(out uint w, out uint h);
            width = (int)w;
            height = (int)h;
            return width > 0 && height > 0;
        }

        /// <summary>The platform the editor runs as now, with the reason.</summary>
        public static PlatformSpecification Resolve(out string reason)
        {
            bool simulate = SimulateYouTube;
            var platform = simulate ? PlatformSpecification.YouTube : BuildTargetPlatform;
            string source = simulate ? "Simulate YouTube" : $"build target {EditorUserBuildSettings.activeBuildTarget}";
            bool hasSize = TryGetGameViewSize(out int w, out int h);
            return Resolve(platform, source, hasSize, w, h, out reason);
        }

        /// <summary>
        /// The rule behind <see cref="Resolve(out string)"/>: a platform that includes YouTube becomes YouTubeDesktop for a
        /// landscape or square (or unknown) Game view and YouTubeMobile for a portrait one; any other platform is kept.
        /// </summary>
        public static PlatformSpecification Resolve(PlatformSpecification platform, string source, bool hasGameViewSize,
            int width, int height, out string reason)
        {
            if ((platform & PlatformSpecification.YouTube) == 0)
            {
                reason = source;
                return platform;
            }

            if (hasGameViewSize == false || width <= 0 || height <= 0)
            {
                reason = $"{source}; Game view size unknown → desktop";
                return PlatformSpecification.YouTubeDesktop;
            }

            bool landscape = width >= height;
            reason = $"{source}; Game view {width}x{height} is {(landscape ? "landscape → desktop" : "portrait → mobile")}";
            return landscape ? PlatformSpecification.YouTubeDesktop : PlatformSpecification.YouTubeMobile;
        }

        public static string DescribeCurrent() =>
            $"{PlatformUtility.CurrentPlatform}{(SimulateYouTube ? " (simulated)" : "")}";

        private static void Apply(bool log)
        {
            var platform = Resolve(out string reason);
            PlatformUtility.EditorSetPlatform(platform);
            EditorApplication.UpdateMainWindowTitle();
            if (log)
                Debug.Log($"[PlatformSimulation] Play mode runs as {platform}: {reason}. Fixed for this session (Tools ▸ Platform Simulation).");
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode)
                return;
            bool domainReload = !(EditorSettings.enterPlayModeOptionsEnabled &&
                                  (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) != 0);
            // With domain reload the static constructor runs again (and logs) after the reload, before Awake.
            Apply(log: !domainReload);
        }

        private static void OnUpdateMainWindowTitle(ApplicationTitleDescriptor descriptor) =>
            descriptor.title += $" — Platform: {DescribeCurrent()}";

        [MenuItem(MENU_SIMULATE_YOUTUBE, priority = 0)]
        private static void ToggleSimulateYouTube() => SimulateYouTube = !SimulateYouTube;

        [MenuItem(MENU_SIMULATE_YOUTUBE, true)]
        private static bool ToggleSimulateYouTubeValidate()
        {
            Menu.SetChecked(MENU_SIMULATE_YOUTUBE, SimulateYouTube);
            return true;
        }
    }
}
