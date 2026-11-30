// Used by Core.Utilities.BrowserFormFactorDetector on WebGL.
// Returns 1 for a touch-primary (mobile/tablet) device, 0 otherwise.
// Uses User-Agent Client Hints, CSS media queries, navigator.maxTouchPoints and navigator.userAgent only.
// Does NOT use the Page Visibility API or any language API (both forbidden by YouTube Playables).
mergeInto(LibraryManager.library, {
  CoreFormFactor_IsMobile: function () {
    try {
      var nav = typeof navigator !== "undefined" ? navigator : null;
      if (nav && nav.userAgentData && nav.userAgentData.mobile === true) return 1;
      if (typeof window !== "undefined" && window.matchMedia) {
        var coarse = window.matchMedia("(pointer: coarse)").matches;
        var noHover = window.matchMedia("(hover: none)").matches;
        if (coarse && noHover) return 1;
        if (window.matchMedia("(pointer: fine)").matches) return 0;
      }
      if (nav) {
        var touch = (nav.maxTouchPoints || 0) > 0;
        var ua = nav.userAgent || "";
        if (touch && /Android|iPhone|iPad|iPod|Mobile|Silk|Kindle/i.test(ua)) return 1;
        // iPadOS reports a desktop Macintosh user agent but has touch points.
        if (touch && /Macintosh/i.test(ua)) return 1;
      }
    } catch (e) { }
    return 0;
  }
});
