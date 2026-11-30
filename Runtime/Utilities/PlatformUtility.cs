using System;
using UnityEngine;

namespace Core.Utilities
{
    public static class PlatformUtility
    {
        /// <summary>
        /// The platform the game runs as, fixed for the session. In the editor it is the active build target's platform,
        /// or the one chosen with the platform switch (Tools ▸ Platform Simulation, core Editor).
        /// On a YouTube WebGL build it is <see cref="PlatformSpecification.YouTubeMobile"/> or
        /// <see cref="PlatformSpecification.YouTubeDesktop"/>, decided once at startup (<see cref="ResolveYouTubeFormFactor"/>).
        /// </summary>
        public static PlatformSpecification CurrentPlatform { get; private set; }

        /// <summary>Raised in the editor when the simulated platform changes (<c>EditorSetPlatform</c>).</summary>
#pragma warning disable CS0067 // raised only in the editor
        public static event Action<PlatformSpecification> CurrentPlatformChanged;
#pragma warning restore CS0067

        static PlatformUtility()
        {
            CurrentPlatform = GetCompileTimePlatform();
        }

        /// <summary>
        /// Platform known at compile time. On a YouTube WebGL build (<c>YOUTUBE_BUILD</c>) the form factor isn't known at
        /// compile time: <see cref="PlatformSpecification.YouTubeDesktop"/> is returned, and
        /// <see cref="ResolveYouTubeFormFactor"/> sets the real one at startup.
        /// </summary>
        public static PlatformSpecification GetCompileTimePlatform()
        {
#if UNITY_STANDALONE_OSX
            return PlatformSpecification.Mac;
#elif UNITY_IOS
            return PlatformSpecification.IOS;
#elif UNITY_ANDROID
    #if SAMSUNG_BUILD
            return PlatformSpecification.Samsung;
    #else
            return PlatformSpecification.GP;
    #endif
#elif UNITY_STANDALONE_WIN
            return PlatformSpecification.Windows;
#elif UNITY_WSA
            return PlatformSpecification.UWP;
#elif UNITY_WEBGL && YOUTUBE_BUILD
            return PlatformSpecification.YouTubeDesktop;
#elif UNITY_WEBGL
            // Also in the editor with WebGL as the active platform. Mobile browsers are not told apart.
            return PlatformSpecification.WebDesktop;
#else
            return PlatformSpecification.None;
#endif
        }

        /// <summary>
        /// True when <paramref name="platformSpecification"/> includes the current platform (see <see cref="Matches"/>).
        /// </summary>
        public static bool IsForCurrentPlatform(PlatformSpecification platformSpecification) =>
            Matches(platformSpecification, CurrentPlatform);

        /// <summary>
        /// True when <paramref name="platformSpecification"/> includes <paramref name="platform"/> (they share a bit).
        /// A mask of <see cref="PlatformSpecification.None"/> matches nothing. An unknown platform
        /// (<see cref="PlatformSpecification.None"/>, e.g. Linux) matches only <see cref="PlatformSpecification.ALL"/>,
        /// the same rule as view variants.
        /// </summary>
        public static bool Matches(PlatformSpecification platformSpecification, PlatformSpecification platform) =>
            platform == PlatformSpecification.None
                ? platformSpecification == PlatformSpecification.ALL
                : (platformSpecification & platform) != 0;

        /// <summary>True on <see cref="PlatformSpecification.YouTubeMobile"/> or <see cref="PlatformSpecification.YouTubeDesktop"/>.</summary>
        public static bool IsYouTube => (CurrentPlatform & PlatformSpecification.YouTube) != 0;

#if !UNITY_EDITOR && UNITY_WEBGL && YOUTUBE_BUILD
        // Runs once, before the first scene loads. To use another source, set YouTubeFormFactor.Detector earlier
        // (RuntimeInitializeLoadType.SubsystemRegistration or AfterAssembliesLoaded).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void ResolveYouTubeFormFactorOnStartup() => ResolveYouTubeFormFactor();
#endif

        /// <summary>
        /// Sets <see cref="CurrentPlatform"/> to YouTubeMobile or YouTubeDesktop from <see cref="YouTubeFormFactor.Detector"/>
        /// (desktop when there is no detector or it throws). Runs automatically at startup on YouTube WebGL builds.
        /// </summary>
        public static void ResolveYouTubeFormFactor()
        {
            bool isMobile;
            try
            {
                isMobile = YouTubeFormFactor.Detector?.IsMobile() ?? false;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                isMobile = false;
            }

            CurrentPlatform = isMobile ? PlatformSpecification.YouTubeMobile : PlatformSpecification.YouTubeDesktop;
            Debug.Log($"[PlatformUtility] Platform: {CurrentPlatform} (detector: {YouTubeFormFactor.Detector?.GetType().Name ?? "none"})");
        }

#if UNITY_EDITOR
        /// <summary>Editor only: used by the platform switch (core Editor) and tests. Not available in builds.</summary>
        public static void EditorSetPlatform(PlatformSpecification platform)
        {
            if (CurrentPlatform == platform)
                return;
            CurrentPlatform = platform;
            CurrentPlatformChanged?.Invoke(platform);
        }
#endif
    }
}
