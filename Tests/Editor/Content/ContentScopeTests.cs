using System;
using System.Threading;
using Core.Content;
using Core.Editor.Tests.States;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Editor.Tests.Content
{
    public class ContentScopeTests
    {
        private FakeContentBackend _backend;
        private ContentScope _scope;
        private Texture2D _asset;
        private Texture2D _otherAsset;

        [SetUp]
        public void SetUp()
        {
            _backend = new FakeContentBackend();
            _scope = new ContentScope("Test", _backend);
            _asset = new Texture2D(1, 1);
            _otherAsset = new Texture2D(1, 1);
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            Object.DestroyImmediate(_asset);
            Object.DestroyImmediate(_otherAsset);
        }

        [Test]
        public void DisposeReleasesEverythingOnce()
        {
            var first = _scope.LoadAsync<Texture2D>("first");
            var second = _scope.LoadAsync<Texture2D>("second");
            _backend.Loads[0].Complete(_asset);
            _backend.Loads[1].Complete(_otherAsset);

            Assert.AreSame(_asset, first.GetAwaiter().GetResult());
            Assert.AreSame(_otherAsset, second.GetAwaiter().GetResult());
            Assert.AreEqual(2, _scope.HeldCount);
            CollectionAssert.Contains(ContentScope.Active, _scope);

            _scope.Dispose();
            _scope.Dispose();

            Assert.AreEqual(1, _backend.Loads[0].ReleaseCount);
            Assert.AreEqual(1, _backend.Loads[1].ReleaseCount);
            Assert.AreEqual(0, _scope.HeldCount);
            CollectionAssert.DoesNotContain(ContentScope.Active, _scope);
            Assert.Throws<ObjectDisposedException>(() => _scope.LoadAsync<Texture2D>("late").GetAwaiter().GetResult());
        }

        [Test]
        public void FailedLoadThrowsAndReleases()
        {
            var load = _scope.LoadAsync<Texture2D>("missing");
            _backend.Loads[0].Fail("not found");

            var error = Assert.Throws<ContentLoadException>(() => load.GetAwaiter().GetResult());
            StringAssert.Contains("not found", error.Message);
            Assert.AreEqual("missing", error.Key);
            Assert.AreEqual(1, _backend.Loads[0].ReleaseCount);
            Assert.AreEqual(0, _scope.HeldCount);
        }

        [Test]
        public void WrongTypeCountsAsFailed()
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                var load = _scope.LoadAsync<Texture2D>("material");
                _backend.Loads[0].Complete(material);

                Assert.Throws<ContentLoadException>(() => load.GetAwaiter().GetResult());
                Assert.AreEqual(1, _backend.Loads[0].ReleaseCount);
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void CancelledLoadIsReleasedWhenItFinishes()
        {
            var cts = new CancellationTokenSource();
            var load = _scope.LoadAsync<Texture2D>("slow", null, cts.Token);

            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.AreEqual(0, _backend.Loads[0].ReleaseCount, "Released only once the load finishes");

            _backend.Loads[0].Complete(_asset);

            Assert.AreEqual(1, _backend.Loads[0].ReleaseCount);
            Assert.AreEqual(0, _scope.HeldCount);
        }

        [Test]
        public void LoadFinishingAfterDisposeIsReleased()
        {
            var load = _scope.LoadAsync<Texture2D>("slow");

            _scope.Dispose();
            _backend.Loads[0].Complete(_asset);

            Assert.Throws<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.AreEqual(1, _backend.Loads[0].ReleaseCount);
        }

        [Test]
        public void AlreadyCancelledTokenStartsNoLoad()
        {
            var load = _scope.LoadAsync<Texture2D>("any", null, new CancellationToken(true));

            Assert.Throws<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.AreEqual(0, _backend.Loads.Count);
        }

        [Test]
        public void ReleaseLetsGoOfOneLoad()
        {
            var first = _scope.LoadAsync<Texture2D>("same");
            var second = _scope.LoadAsync<Texture2D>("same");
            _backend.Loads[0].Complete(_asset);
            _backend.Loads[1].Complete(_asset);
            first.GetAwaiter().GetResult();
            second.GetAwaiter().GetResult();

            Assert.IsTrue(_scope.Release(_asset));
            Assert.AreEqual(1, _scope.HeldCount);
            Assert.AreEqual(1, _backend.Loads[0].ReleaseCount + _backend.Loads[1].ReleaseCount);
            Assert.IsFalse(_scope.Release(_otherAsset));
        }

        [Test]
        public void ScenesAreUnloadedOnDispose()
        {
            var load = _scope.LoadSceneAsync("Level");
            _backend.SceneLoads[0].Complete();
            load.GetAwaiter().GetResult();

            Assert.AreEqual(1, _scope.SceneCount);
            StringAssert.Contains("scene Level", _scope.Describe());

            _scope.Dispose();

            Assert.AreEqual(1, _backend.SceneLoads[0].UnloadCount);
            Assert.AreEqual(0, _scope.SceneCount);
        }

        [Test]
        public void UnloadSceneUnloadsOnce()
        {
            var load = _scope.LoadSceneAsync("Level");
            _backend.SceneLoads[0].Complete();
            var scene = load.GetAwaiter().GetResult();

            var unload = _scope.UnloadSceneAsync(scene);
            _scope.Dispose();

            Assert.AreEqual(UniTaskStatus.Succeeded, unload.Status);
            Assert.AreEqual(1, _backend.SceneLoads[0].UnloadCount);
        }

        [Test]
        public void FailedSceneLoadThrowsAndUnloads()
        {
            var load = _scope.LoadSceneAsync("Broken");
            _backend.SceneLoads[0].Fail("bad bundle");

            Assert.Throws<ContentLoadException>(() => load.GetAwaiter().GetResult());
            Assert.AreEqual(1, _backend.SceneLoads[0].UnloadCount);
            Assert.AreEqual(0, _scope.SceneCount);
        }

        [Test]
        public void CancelledSceneLoadIsUnloadedWhenItFinishes()
        {
            var cts = new CancellationTokenSource();
            var load = _scope.LoadSceneAsync("Slow", cancellationToken: cts.Token);

            cts.Cancel();
            Assert.Throws<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.AreEqual(0, _backend.SceneLoads[0].UnloadCount);

            _backend.SceneLoads[0].Complete();

            Assert.AreEqual(1, _backend.SceneLoads[0].UnloadCount);
            Assert.AreEqual(0, _scope.SceneCount);
        }

        [Test]
        public void DescribeActiveListsHeldKeys()
        {
            var load = _scope.LoadAsync<Texture2D>("hero");
            _backend.Loads[0].Complete(_asset);
            load.GetAwaiter().GetResult();

            var text = ContentScope.DescribeActive();

            StringAssert.Contains("Test: 1 assets", text);
            StringAssert.Contains("hero", text);
        }
    }
}
