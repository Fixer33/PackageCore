using Core.Editor.Utilities;
using Core.Utilities;
using NUnit.Framework;

namespace Core.Editor.Tests
{
    public class PlatformUtilityTests
    {
        private PlatformSpecification _saved;

        [SetUp] public void SetUp() => _saved = PlatformUtility.CurrentPlatform;
        [TearDown] public void TearDown() => PlatformUtility.EditorSetPlatform(_saved);

        private sealed class FixedDetector : IFormFactorDetector
        {
            private readonly bool _mobile;
            public FixedDetector(bool mobile) => _mobile = mobile;
            public bool IsMobile() => _mobile;
        }

        private sealed class ThrowingDetector : IFormFactorDetector
        {
            public bool IsMobile() => throw new System.InvalidOperationException("test");
        }

        [Test]
        public void YouTubeFlags_KeepTheirValues_DoNotOverlapOldOnes_AndAreInsideAll()
        {
            Assert.AreEqual(256, (int)PlatformSpecification.YouTubeMobile);
            Assert.AreEqual(512, (int)PlatformSpecification.YouTubeDesktop);
            Assert.AreEqual(128, (int)PlatformSpecification.Samsung);
            const int oldBits = 1 | 2 | 4 | 8 | 16 | 32 | 64 | 128;
            Assert.AreEqual(0, (int)PlatformSpecification.YouTube & oldBits);
            Assert.AreEqual(PlatformSpecification.YouTube, PlatformSpecification.ALL & PlatformSpecification.YouTube);
        }

        [Test]
        public void UnknownPlatform_MatchesOnlyAll()
        {
            PlatformUtility.EditorSetPlatform(PlatformSpecification.None);
            Assert.IsTrue(PlatformUtility.IsForCurrentPlatform(PlatformSpecification.ALL));
            Assert.IsFalse(PlatformUtility.IsForCurrentPlatform(PlatformSpecification.None));
            Assert.IsFalse(PlatformUtility.IsForCurrentPlatform(PlatformSpecification.GP | PlatformSpecification.YouTube));
        }

        [TestCase(PlatformSpecification.YouTubeMobile, PlatformSpecification.YouTube, true)]
        [TestCase(PlatformSpecification.YouTubeDesktop, PlatformSpecification.YouTubeMobile, false)]
        [TestCase(PlatformSpecification.YouTubeDesktop, PlatformSpecification.ALL, true)]
        [TestCase(PlatformSpecification.YouTubeDesktop, PlatformSpecification.WebDesktop, false)]
        [TestCase(PlatformSpecification.GP, PlatformSpecification.GP | PlatformSpecification.IOS, true)]
        [TestCase(PlatformSpecification.GP, PlatformSpecification.None, false)]
        [TestCase(PlatformSpecification.WebDesktop, (PlatformSpecification)65529, false)]
        public void IsForCurrentPlatform(PlatformSpecification current, PlatformSpecification mask, bool expected)
        {
            PlatformUtility.EditorSetPlatform(current);
            Assert.AreEqual(expected, PlatformUtility.IsForCurrentPlatform(mask));
            Assert.AreEqual(expected, PlatformUtility.Matches(mask, current));
        }

        [Test]
        public void IsYouTube_FollowsCurrentPlatform()
        {
            PlatformUtility.EditorSetPlatform(PlatformSpecification.YouTubeMobile);
            Assert.IsTrue(PlatformUtility.IsYouTube);
            PlatformUtility.EditorSetPlatform(PlatformSpecification.WebDesktop);
            Assert.IsFalse(PlatformUtility.IsYouTube);
        }

        [Test]
        public void EditorSetPlatform_RaisesChangedOnlyOnChange()
        {
            PlatformUtility.EditorSetPlatform(PlatformSpecification.GP);
            int raised = 0;
            void OnChanged(PlatformSpecification _) => raised++;
            PlatformUtility.CurrentPlatformChanged += OnChanged;
            try
            {
                PlatformUtility.EditorSetPlatform(PlatformSpecification.GP);
                PlatformUtility.EditorSetPlatform(PlatformSpecification.YouTubeMobile);
            }
            finally
            {
                PlatformUtility.CurrentPlatformChanged -= OnChanged;
            }

            Assert.AreEqual(1, raised);
        }

        [TestCase(PlatformSpecification.YouTubeMobile, "yt")]
        [TestCase(PlatformSpecification.YouTubeDesktop, "yt")]
        [TestCase(PlatformSpecification.WebDesktop, "web")]
        [TestCase(PlatformSpecification.WebMobile, "web")]
        [TestCase(PlatformSpecification.GP, "android")]
        [TestCase(PlatformSpecification.Samsung, "samsung")]
        [TestCase(PlatformSpecification.IOS, "ios")]
        [TestCase(PlatformSpecification.Mac, "mac")]
        [TestCase(PlatformSpecification.Windows, "windows")]
        [TestCase(PlatformSpecification.UWP, "uwp")]
        public void DependentReference_FollowsCurrentPlatform(PlatformSpecification current, string expected)
        {
            var reference = new PlatformDependentReference<string>
            {
                Android = "android", Samsung = "samsung", Mac = "mac", IOS = "ios",
                Windows = "windows", UWP = "uwp", Web = "web", YouTube = "yt"
            };
            PlatformUtility.EditorSetPlatform(current);
            Assert.AreEqual(expected, reference.Get());
        }

        [TestCase(PlatformSpecification.YouTubeMobile, false, "yt")]
        [TestCase(PlatformSpecification.YouTubeDesktop, false, "yt")]
        [TestCase(PlatformSpecification.YouTubeMobile, true, "yt")]
        [TestCase(PlatformSpecification.YouTubeDesktop, true, "yt-desktop")]
        public void DependentReference_YouTubeSplit(PlatformSpecification current, bool split, string expected)
        {
            var reference = new PlatformDependentReference<string> { YouTube = "yt", SplitYouTube = split, YouTubeDesktop = "yt-desktop" };
            Assert.AreEqual(expected, reference.Get(current));
        }

        [Test]
        public void YouTubeFormFactor_UsesReplaceableDetector()
        {
            var saved = YouTubeFormFactor.Detector;
            try
            {
                YouTubeFormFactor.Detector = new FixedDetector(true);
                PlatformUtility.ResolveYouTubeFormFactor();
                Assert.AreEqual(PlatformSpecification.YouTubeMobile, PlatformUtility.CurrentPlatform);

                YouTubeFormFactor.Detector = new FixedDetector(false);
                PlatformUtility.ResolveYouTubeFormFactor();
                Assert.AreEqual(PlatformSpecification.YouTubeDesktop, PlatformUtility.CurrentPlatform);

                PlatformUtility.EditorSetPlatform(PlatformSpecification.YouTubeMobile);
                YouTubeFormFactor.Detector = null;
                PlatformUtility.ResolveYouTubeFormFactor();
                Assert.AreEqual(PlatformSpecification.YouTubeDesktop, PlatformUtility.CurrentPlatform);
            }
            finally
            {
                YouTubeFormFactor.Detector = saved;
            }
        }

        [Test]
        public void YouTubeFormFactor_ThrowingDetector_FallsBackToDesktop()
        {
            var saved = YouTubeFormFactor.Detector;
            try
            {
                PlatformUtility.EditorSetPlatform(PlatformSpecification.YouTubeMobile);
                YouTubeFormFactor.Detector = new ThrowingDetector();
                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Exception, new System.Text.RegularExpressions.Regex("test"));
                PlatformUtility.ResolveYouTubeFormFactor();
                Assert.AreEqual(PlatformSpecification.YouTubeDesktop, PlatformUtility.CurrentPlatform);
            }
            finally
            {
                YouTubeFormFactor.Detector = saved;
            }
        }

        [Test]
        public void BrowserDetector_InEditor_IsDesktop() =>
            Assert.IsFalse(new BrowserFormFactorDetector().IsMobile());

        [TestCase(PlatformSpecification.YouTube, true, 1920, 1080, PlatformSpecification.YouTubeDesktop)]
        [TestCase(PlatformSpecification.YouTube, true, 1080, 1920, PlatformSpecification.YouTubeMobile)]
        [TestCase(PlatformSpecification.YouTube, true, 1000, 1000, PlatformSpecification.YouTubeDesktop)]
        [TestCase(PlatformSpecification.YouTube, false, 0, 0, PlatformSpecification.YouTubeDesktop)]
        [TestCase(PlatformSpecification.GP, true, 1080, 1920, PlatformSpecification.GP)]
        [TestCase(PlatformSpecification.WebDesktop, true, 1080, 1920, PlatformSpecification.WebDesktop)]
        [TestCase(PlatformSpecification.None, true, 1080, 1920, PlatformSpecification.None)]
        public void Simulation_YouTubeFormFactorFollowsGameViewOrientation(PlatformSpecification platform, bool hasSize,
            int width, int height, PlatformSpecification expected) =>
            Assert.AreEqual(expected, PlatformSimulation.Resolve(platform, "test", hasSize, width, height, out _));

        [Test]
        public void Simulation_MatchesBuildPlatformMappingWhenNotSimulating()
        {
            if (PlatformSimulation.SimulateYouTube)
                Assert.Ignore("Simulate YouTube is on in this editor");
            Assert.AreEqual(Core.Editor.Content.BuildPlatformMapping.ForActiveBuildTarget(), PlatformSimulation.BuildTargetPlatform);
        }
    }
}
