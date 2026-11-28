using System;
using Core.Utilities;

namespace Core.Services.Ads
{
    /// <summary>
    /// A place in the game that may show an automatic ad (interstitial or paywall) when invoked,
    /// for example a button click or a view being shown. UI code can create these without depending
    /// on an ads SDK: they do nothing until an ads service registers a handler
    /// (<c>com.fixer33.platform-services</c> does this automatically when it is installed).
    /// </summary>
    public class AutomaticAdRequest
    {
        private static Action<AutomaticAdRequest> _registrationHandler;

        /// <summary>Raised by <see cref="Invoke"/> with <see cref="IgnoreCooldown"/>.</summary>
        public event Action<bool> Triggered;

        /// <summary>When true the ads service shows an ad even if its cooldown has not passed.</summary>
        public readonly bool IgnoreCooldown;

        private readonly PlatformSpecification _platform;

        public AutomaticAdRequest() : this(PlatformSpecification.ALL)
        {
        }

        public AutomaticAdRequest(PlatformSpecification platforms) : this(false, platforms)
        {
        }

        public AutomaticAdRequest(bool ignoreCooldown) : this(ignoreCooldown, PlatformSpecification.ALL)
        {
        }

        public AutomaticAdRequest(bool ignoreCooldown, PlatformSpecification platforms)
        {
            IgnoreCooldown = ignoreCooldown;
            _platform = platforms;

            _registrationHandler?.Invoke(this);
        }

        /// <summary>
        /// Sets the handler that every request created from now on is passed to (an ads service subscribes to
        /// <see cref="Triggered"/> there). Call it before scenes load; requests created earlier are not passed.
        /// </summary>
        public static void SetRegistrationHandler(Action<AutomaticAdRequest> handler) => _registrationHandler = handler;

        [Obsolete("Use Invoke instead")]
        public void Trigger()
        {
            Invoke();
        }

        /// <summary>Asks the ads service to show an automatic ad, if this request targets the current platform.</summary>
        public void Invoke()
        {
            if (PlatformUtility.IsForCurrentPlatform(_platform) == false)
                return;

            Triggered?.Invoke(IgnoreCooldown);
        }
    }
}
