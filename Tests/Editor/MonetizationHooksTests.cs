using System.Collections.Generic;
using Core.Services.Ads;
using Core.Services.Monetization;
using Core.Utilities;
using NUnit.Framework;

namespace Core.Editor.Tests
{
    public class MonetizationHooksTests
    {
        [TearDown]
        public void TearDown()
        {
            AutomaticAdRequest.SetRegistrationHandler(null);
            PremiumStatus.SetSource(null, null);
        }

        [Test]
        public void AutomaticAdRequest_WithoutHandler_InvokeDoesNothing()
        {
            AutomaticAdRequest.SetRegistrationHandler(null);
            var request = new AutomaticAdRequest(true);
            Assert.DoesNotThrow(request.Invoke);
        }

        [Test]
        public void AutomaticAdRequest_HandlerReceivesRequestAndTrigger()
        {
            var registered = new List<AutomaticAdRequest>();
            bool? triggeredWith = null;
            AutomaticAdRequest.SetRegistrationHandler(r =>
            {
                registered.Add(r);
                r.Triggered += ignoreCooldown => triggeredWith = ignoreCooldown;
            });

            var request = new AutomaticAdRequest(true, PlatformSpecification.ALL);
            request.Invoke();

            Assert.That(registered, Is.EquivalentTo(new[] { request }));
            Assert.That(triggeredWith, Is.True);
        }

        [Test]
        public void PremiumStatus_WithoutSource_IsNotOwned()
        {
            PremiumStatus.SetSource(null, null);
            Assert.That(PremiumStatus.IsReady, Is.False);
            Assert.That(PremiumStatus.IsOwned, Is.False);
        }

        [Test]
        public void PremiumStatus_OwnedOnlyWhenReady()
        {
            bool ready = false;
            PremiumStatus.SetSource(() => ready, () => true);
            Assert.That(PremiumStatus.IsOwned, Is.False);

            ready = true;
            Assert.That(PremiumStatus.IsOwned, Is.True);
        }

        [Test]
        public void PremiumStatus_NotifyChangedRaisesChanged()
        {
            int calls = 0;
            void OnChanged() => calls++;
            PremiumStatus.Changed += OnChanged;
            try
            {
                PremiumStatus.NotifyChanged();
                Assert.That(calls, Is.EqualTo(1));
            }
            finally
            {
                PremiumStatus.Changed -= OnChanged;
            }
        }
    }
}
