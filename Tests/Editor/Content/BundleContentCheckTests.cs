using System.Linq;
using Core.Editor.Content;
using Core.Utilities;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace Core.Editor.Tests.Content
{
    public class BundleContentCheckTests
    {
        private TempAddressables _temp;

        [SetUp]
        public void SetUp() => _temp = new TempAddressables();

        [TearDown]
        public void TearDown() => _temp.Dispose();

        // The player starts from the given assets (instead of the project's scenes and Resources)
        private BundleContentCheck.Result Analyze(params Object[] playerRoots) =>
            BundleContentCheck.Analyze(BundleContentCheck.CollectBundles(_temp.Settings),
                playerRoots.Select(TempAddressables.PathOf).ToList(), BundleContentCheck.IsSingleInstance);

        [Test]
        public void SingleInstanceAssetInPlayerAndBundleIsAnError()
        {
            var single = _temp.Create<BundleTestSingleAsset>("Single");
            var inPlayer = _temp.CreateHolder("InPlayer", single);
            var inBundle = _temp.CreateHolder("InBundle", single);
            _temp.AddEntry(_temp.CreateGroup("Levels"), inBundle);

            var result = Analyze(inPlayer);

            Assert.That(result.HasErrors, Is.True);
            Assert.That(result.SingleInstanceCopies.Keys, Is.EquivalentTo(new[] { TempAddressables.PathOf(single) }));
            Assert.That(result.SingleInstanceCopies[TempAddressables.PathOf(single)],
                Is.EquivalentTo(new[] { BundleContentCheck.PlayerData, "Levels" }));
        }

        [Test]
        public void SingleInstanceAssetInTwoBundlesIsAnError()
        {
            var single = _temp.Create<BundleTestSingleAsset>("Single");
            _temp.AddEntry(_temp.CreateGroup("First"), _temp.CreateHolder("A", single));
            _temp.AddEntry(_temp.CreateGroup("Second"), _temp.CreateHolder("B", single));

            var result = Analyze();

            Assert.That(result.SingleInstanceCopies[TempAddressables.PathOf(single)], Is.EquivalentTo(new[] { "First", "Second" }));
        }

        [Test]
        public void SubclassOfMarkedTypeIsAnError()
        {
            var single = _temp.Create<BundleTestDerivedSingleAsset>("Derived");
            var inPlayer = _temp.CreateHolder("InPlayer", single);
            _temp.AddEntry(_temp.CreateGroup("Levels"), _temp.CreateHolder("InBundle", single));

            Assert.That(Analyze(inPlayer).SingleInstanceCopies.Keys, Does.Contain(TempAddressables.PathOf(single)));
        }

        [Test]
        public void UnmarkedDuplicateIsOnlyAWarning()
        {
            var plain = _temp.Create<BundleTestPlainAsset>("Plain");
            var inPlayer = _temp.CreateHolder("InPlayer", plain);
            _temp.AddEntry(_temp.CreateGroup("Levels"), _temp.CreateHolder("InBundle", plain));

            var result = Analyze(inPlayer);

            Assert.That(result.HasErrors, Is.False);
            Assert.That(result.WarningDuplicates.Select(pair => pair.Key), Does.Contain(TempAddressables.PathOf(plain)));
            StringAssert.Contains(TempAddressables.PathOf(plain), BundleContentCheck.DescribeDuplicates(result));
        }

        [Test]
        public void SingleInstanceAssetThatIsAddressableItselfIsNotCopied()
        {
            var single = _temp.Create<BundleTestSingleAsset>("Single");
            _temp.AddEntry(_temp.CreateGroup("Data"), single);
            _temp.AddEntry(_temp.CreateGroup("First"), _temp.CreateHolder("A", single));
            _temp.AddEntry(_temp.CreateGroup("Second"), _temp.CreateHolder("B", single));

            Assert.That(Analyze().HasErrors, Is.False);
        }

        [Test]
        public void SingleInstanceAssetInOneBundleOnlyIsFine()
        {
            var single = _temp.Create<BundleTestSingleAsset>("Single");
            _temp.AddEntry(_temp.CreateGroup("Levels"), _temp.CreateHolder("A", single));

            var result = Analyze();

            Assert.That(result.HasErrors, Is.False);
            Assert.That(result.Duplicates, Is.Empty);
        }

        [Test]
        public void GroupsOutsideTheBuildAreIgnored()
        {
            var single = _temp.Create<BundleTestSingleAsset>("Single");
            var inPlayer = _temp.CreateHolder("InPlayer", single);
            var group = _temp.CreateGroup("Unused");
            group.GetSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema>().IncludeInBuild = false;
            _temp.AddEntry(group, _temp.CreateHolder("InBundle", single));

            Assert.That(Analyze(inPlayer).HasErrors, Is.False);
        }

        [Test]
        public void SharedGrouperMakesAssetsCopiedIntoTwoBundlesAddressable()
        {
            var texture = new Texture2D(2, 2);
            _temp.Save(texture, "Shared");
            _temp.AddEntry(_temp.CreateGroup("First"), _temp.CreateHolder("A", texture));
            _temp.AddEntry(_temp.CreateGroup("Second"), _temp.CreateHolder("B", texture));
            var path = TempAddressables.PathOf(texture);
            Assert.That(BundleContentCheck.AnalyzeProject(_temp.Settings).Duplicates.Keys, Does.Contain(path));

            var shared = SharedContentGrouper.Regroup(_temp.Settings);

            Assert.That(shared, Is.EqualTo(1));
            var entry = _temp.Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Assert.That(entry.parentGroup.Name, Is.EqualTo(SharedContentGrouper.GroupName));
            Assert.That(entry.labels.Single(), Does.StartWith(SharedContentGrouper.LabelPrefix));
            Assert.That(BundleContentCheck.AnalyzeProject(_temp.Settings).Duplicates.Keys, Does.Not.Contain(path));
        }

        [Test]
        public void SharedGrouperKeepsShareLabelsOtherGroupsUse()
        {
            var texture = new Texture2D(2, 2);
            _temp.Save(texture, "OwnShared");
            var entry = _temp.AddEntry(_temp.CreateGroup("Older Shared"), _temp.CreateHolder("Kept", texture));
            const string label = SharedContentGrouper.LabelPrefix + "older";
            _temp.Settings.AddLabel(label, false);
            entry.SetLabel(label, true, false, false);

            SharedContentGrouper.Regroup(_temp.Settings);

            Assert.That(_temp.Settings.GetLabels(), Does.Contain(label));
            Assert.That(entry.labels, Does.Contain(label));
        }

        [Test]
        public void SharedGrouperSkipsAssetsOnlyOneBundleUses()
        {
            var texture = new Texture2D(2, 2);
            _temp.Save(texture, "Alone");
            _temp.AddEntry(_temp.CreateGroup("First"), _temp.CreateHolder("A", texture));

            Assert.That(SharedContentGrouper.Regroup(_temp.Settings), Is.Zero);
        }

        [Test]
        public void BuildWithPlayerIsForcedOn()
        {
            _temp.Settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.PreferencesValue;

            Assert.That(AddressablesBuildSetup.Ensure(_temp.Settings), Is.True);
            Assert.That(_temp.Settings.BuildAddressablesWithPlayerBuild,
                Is.EqualTo(AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer));
            Assert.That(AddressablesBuildSetup.Ensure(_temp.Settings), Is.False);
            Assert.That(AddressablesBuildSetup.Ensure(null), Is.False);
        }
    }

    public class BuildPlatformMappingTests
    {
        [TestCase(BuildTarget.StandaloneOSX, false, PlatformSpecification.Mac)]
        [TestCase(BuildTarget.iOS, false, PlatformSpecification.IOS)]
        [TestCase(BuildTarget.Android, false, PlatformSpecification.GP)]
        [TestCase(BuildTarget.Android, true, PlatformSpecification.Samsung)]
        [TestCase(BuildTarget.StandaloneWindows64, false, PlatformSpecification.Windows)]
        [TestCase(BuildTarget.StandaloneWindows, false, PlatformSpecification.Windows)]
        [TestCase(BuildTarget.WSAPlayer, false, PlatformSpecification.UWP)]
        [TestCase(BuildTarget.WebGL, false, PlatformSpecification.WebDesktop)]
        [TestCase(BuildTarget.StandaloneLinux64, false, PlatformSpecification.None)]
        [TestCase(BuildTarget.iOS, true, PlatformSpecification.IOS)]
        public void MapsTargetsLikePlatformUtility(BuildTarget target, bool samsung, PlatformSpecification expected) =>
            Assert.That(BuildPlatformMapping.ForTarget(target, samsung), Is.EqualTo(expected));

        [TestCase(BuildTarget.WebGL, false, false, PlatformSpecification.WebDesktop)]
        [TestCase(BuildTarget.WebGL, false, true, PlatformSpecification.YouTube)]
        [TestCase(BuildTarget.Android, false, true, PlatformSpecification.GP)]
        [TestCase(BuildTarget.Android, true, true, PlatformSpecification.Samsung)]
        [TestCase(BuildTarget.StandaloneWindows64, false, true, PlatformSpecification.Windows)]
        public void YouTubeDefineMapsWebGLToBothYouTubeFormFactors(BuildTarget target, bool samsung, bool youTube,
            PlatformSpecification expected) =>
            Assert.That(BuildPlatformMapping.ForTarget(target, samsung, youTube), Is.EqualTo(expected));

        [Test]
        public void DefinesListIsReadForSamsungAndYouTube()
        {
            Assert.That(BuildPlatformMapping.ForTarget(BuildTarget.WebGL, new[] { "A", "YOUTUBE_BUILD" }),
                Is.EqualTo(PlatformSpecification.YouTube));
            Assert.That(BuildPlatformMapping.ForTarget(BuildTarget.WebGL, new[] { "YOUTUBE_BUILD_OLD" }),
                Is.EqualTo(PlatformSpecification.WebDesktop));
            Assert.That(BuildPlatformMapping.ForTarget(BuildTarget.Android, new[] { "SAMSUNG_BUILD" }),
                Is.EqualTo(PlatformSpecification.Samsung));
            Assert.That(BuildPlatformMapping.ForTarget(BuildTarget.WebGL, (string[])null),
                Is.EqualTo(PlatformSpecification.WebDesktop));
            Assert.That(BuildPlatformMapping.HasYouTubeDefine(new[] { "YOUTUBE_BUILD" }), Is.True);
            Assert.That(BuildPlatformMapping.HasYouTubeDefine(null), Is.False);
        }

        [Test]
        public void SamsungComesFromTheDefine()
        {
            Assert.That(BuildPlatformMapping.HasSamsungDefine(new[] { "A", "SAMSUNG_BUILD" }), Is.True);
            Assert.That(BuildPlatformMapping.HasSamsungDefine(new[] { "A", "SAMSUNG_BUILD_OLD" }), Is.False);
            Assert.That(BuildPlatformMapping.HasSamsungDefine(null), Is.False);
        }
    }
}
