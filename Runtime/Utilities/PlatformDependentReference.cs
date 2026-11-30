using System;

namespace Core.Utilities
{
    [Serializable]
    public struct PlatformDependentReference<T>
    {
        public T Android;
        public T Samsung;
        public T Mac;
        public T IOS;
        public T Windows;
        public T UWP;
        public T Web;
        /// <summary>
        /// YouTube Playables: both form factors, or only YouTubeMobile when <see cref="SplitYouTube"/> is on.
        /// </summary>
        public T YouTube;
        /// <summary>Off (default): <see cref="YouTube"/> serves both form factors. On: YouTubeDesktop uses <see cref="YouTubeDesktop"/>.</summary>
        public bool SplitYouTube;
        /// <summary>YouTubeDesktop value, used only when <see cref="SplitYouTube"/> is on.</summary>
        public T YouTubeDesktop;

        /// <summary>
        /// Value for <see cref="PlatformUtility.CurrentPlatform"/> (which the editor platform switch can simulate).
        /// Falls back to the compile-time platform when the current platform is not set.
        /// </summary>
        public T Get() => Get(PlatformUtility.CurrentPlatform);

        public T Get(PlatformSpecification platform)
        {
            if ((platform & PlatformSpecification.YouTube) != 0)
                return SplitYouTube && (platform & PlatformSpecification.YouTubeDesktop) != 0 ? YouTubeDesktop : YouTube;
            if ((platform & PlatformSpecification.Samsung) != 0) return Samsung;
            if ((platform & PlatformSpecification.GP) != 0) return Android;
            if ((platform & PlatformSpecification.IOS) != 0) return IOS;
            if ((platform & PlatformSpecification.Mac) != 0) return Mac;
            if ((platform & PlatformSpecification.Windows) != 0) return Windows;
            if ((platform & PlatformSpecification.UWP) != 0) return UWP;
            if ((platform & (PlatformSpecification.WebMobile | PlatformSpecification.WebDesktop)) != 0) return Web;
            return GetCompileTime();
        }

        private T GetCompileTime()
        {
#if UNITY_ANDROID
#if SAMSUNG_BUILD
            return Samsung;
#else
            return Android;
#endif
#elif UNITY_IOS
            return IOS;
#elif UNITY_STANDALONE_OSX
            return Mac;
#elif UNITY_STANDALONE_WIN
            return Windows;
#elif UNITY_WSA
            return UWP;
#elif UNITY_WEBGL && YOUTUBE_BUILD
            return YouTube;
#elif UNITY_WEBGL
            return Web;
#else
            #error Unexpected platform!
#endif
        }
    }
}
