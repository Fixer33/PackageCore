using System;

namespace Core.Services.Monetization
{
    /// <summary>
    /// Whether the player owns "premium" (for example an ad-free or full-version purchase), readable by UI and
    /// gameplay code without depending on a purchasing SDK. A purchasing service provides the values
    /// (<c>com.fixer33.platform-services</c> does this automatically when it is installed); without one,
    /// <see cref="IsReady"/> and <see cref="IsOwned"/> stay false.
    /// </summary>
    public static class PremiumStatus
    {
        private static Func<bool> _isReady;
        private static Func<bool> _isOwned;

        /// <summary>Raised when the purchasing service finishes initializing or premium ownership may have changed.</summary>
        public static event Action Changed;

        /// <summary>True once the purchasing service knows the ownership state.</summary>
        public static bool IsReady => _isReady != null && _isReady();

        /// <summary>True when premium is owned. Always false while not <see cref="IsReady"/>.</summary>
        public static bool IsOwned => IsReady && _isOwned != null && _isOwned();

        /// <summary>Connects a purchasing service. Pass nulls to disconnect.</summary>
        public static void SetSource(Func<bool> isReady, Func<bool> isOwned)
        {
            _isReady = isReady;
            _isOwned = isOwned;
            NotifyChanged();
        }

        /// <summary>Called by the purchasing service when it initializes or premium ownership changes.</summary>
        public static void NotifyChanged() => Changed?.Invoke();
    }
}
