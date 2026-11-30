#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Core.Utilities
{
    /// <summary>Answers "is this a mobile (touch-primary) device". Asked once, at startup, on YouTube WebGL.</summary>
    public interface IFormFactorDetector
    {
        bool IsMobile();
    }

    /// <summary>
    /// Holds the detector used by <see cref="PlatformUtility.ResolveYouTubeFormFactor"/>. Default:
    /// <see cref="BrowserFormFactorDetector"/>. A Playables SDK bridge can replace it before
    /// RuntimeInitializeLoadType.BeforeSplashScreen (for example in SubsystemRegistration).
    /// </summary>
    public static class YouTubeFormFactor
    {
        public static IFormFactorDetector Detector { get; set; } = new BrowserFormFactorDetector();
    }

    /// <summary>
    /// Uses Runtime/Plugins/WebGL/CoreFormFactor.jslib: navigator.userAgentData.mobile when present, then
    /// CSS media queries "(pointer: coarse)" + "(hover: none)", then navigator.maxTouchPoints with a mobile
    /// user-agent pattern. Uses neither the Page Visibility API nor any language API.
    /// Outside a WebGL player it returns false.
    /// </summary>
    public sealed class BrowserFormFactorDetector : IFormFactorDetector
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int CoreFormFactor_IsMobile();
        public bool IsMobile() => CoreFormFactor_IsMobile() != 0;
#else
        public bool IsMobile() => false;
#endif
    }
}
