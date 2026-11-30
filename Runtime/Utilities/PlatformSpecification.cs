using System;

namespace Core.Utilities
{
    [Flags]
    public enum PlatformSpecification
    {
        None = 0,
        Mac = 1,
        WebMobile = 2,
        WebDesktop = 4,
        Windows = 8,
        IOS = 16,
        GP = 32,
        UWP = 64,
        Samsung = 128,
        /// <summary>YouTube Playables on a touch-primary (phone/tablet) device. WebGL build with <c>YOUTUBE_BUILD</c>.</summary>
        YouTubeMobile = 256,
        /// <summary>YouTube Playables on a desktop (mouse/keyboard) device. WebGL build with <c>YOUTUBE_BUILD</c>.</summary>
        YouTubeDesktop = 512,

        /// <summary>Either YouTube form factor.</summary>
        YouTube = YouTubeMobile | YouTubeDesktop,

        ALL = 65535
    }
}
