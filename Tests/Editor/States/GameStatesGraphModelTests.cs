using System.Collections.Generic;
using System.Linq;
using Core.Editor.States.Graph;
using Core.Editor.Tests.States;
using Core.States;
using NUnit.Framework;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Editor.Tests.States
{
    /// <summary>The graph model of the states window (nodes, edges, problems, layout), built from configs in memory.</summary>
    public class GameStatesGraphModelTests
    {
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created)
            {
                if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        private GameStateDefinition State(string id)
        {
            var state = GameStateDefinition.Create(id);
            _created.Add(state);
            return state;
        }

        private GameStatesConfig Config(GameStateDefinition initial, params GameStateDefinition[] states)
        {
            var config = GameStatesConfig.Create(initial, states);
            _created.Add(config);
            return config;
        }

        [Test]
        public void NodesAndEdgesComeFromTheAssets()
        {
            var menu = State("Menu").WithEntryView(typeof(TestEntryView));
            var game = State("Game").WithScenes(new StateScene(StateSceneSource.BuildSettings, "Assets/Scenes/Game.unity"));
            menu.WithTransitions(new GameStateTransition(game, typeof(TestEntryView)));
            game.WithTransitions(new GameStateTransition(menu));
            var model = GameStatesGraphModel.Build(Config(menu, menu, game));

            var states = model.Nodes.Where(n => n.Kind == GraphNodeKind.State).ToList();
            Assert.AreEqual(new[] { "Menu", "Game" }, states.Select(n => n.Title).ToArray());
            Assert.IsNotNull(model.Global);
            Assert.IsNull(model.AnyState, "no any-state transitions, no node");
            Assert.IsTrue(model.GetNode(menu).IsInitial);
            Assert.IsFalse(model.GetNode(game).IsInitial);
            Assert.AreEqual("Menu", model.GetNode(menu).Title);
            Assert.AreEqual("TestEntryView", model.GetNode(menu).EntryView);
            Assert.AreEqual(new[] { "Game [BuildSettings]" }, model.GetNode(game).Scenes.ToArray());

            Assert.AreEqual(2, model.Edges.Count);
            var toGame = model.FindEdge(menu, game);
            Assert.AreEqual("TestEntryView", toGame.Label);
            Assert.IsFalse(toGame.IsDefaultView);
            var toMenu = model.FindEdge(game, menu);
            Assert.AreEqual("default", toMenu.Label);
            Assert.IsTrue(toMenu.IsDefaultView);
            // The state's own checks are reused: the scene is not in Build Settings
            Assert.AreEqual(1, model.Problems.Count);
            Assert.IsTrue(model.Problems[0].StartsWith("Game: ") && model.Problems[0].Contains("Build Settings"));
        }

        [Test]
        public void InstallersAndModulesAreListed()
        {
            var menu = State("Menu").WithModules(new RecordingModule());
            var model = GameStatesGraphModel.Build(Config(menu, menu));

            Assert.IsNull(model.GetNode(menu).Views);
            Assert.AreEqual(new[] { new RecordingModule().Describe() }, model.GetNode(menu).Modules.ToArray());
        }

        [Test]
        public void AnyStateTransitionsStartFromTheAnyStateNode()
        {
            var menu = State("Menu");
            var game = State("Game");
            menu.WithTransitions(new GameStateTransition(game));
            var config = Config(menu, menu, game).WithAnyStateTransitions(new GameStateTransition(menu, typeof(TestEntryView)));
            var model = GameStatesGraphModel.Build(config);

            Assert.IsNotNull(model.AnyState);
            var edge = model.Edges.Single(e => e.IsAnyState);
            Assert.AreSame(model.AnyState, edge.From);
            Assert.AreSame(model.GetNode(menu), edge.To);
            Assert.AreEqual("TestEntryView", edge.Label);
            // The machine takes it from every state
            Assert.AreSame(edge, model.FindEdge(game, menu));
            Assert.IsNull(model.FindEdge(game, game));
        }

        [Test]
        public void UnreachableStatesAreMarked()
        {
            var menu = State("Menu");
            var game = State("Game");
            var orphan = State("Orphan");
            var island = State("Island");
            menu.WithTransitions(new GameStateTransition(game));
            orphan.WithTransitions(new GameStateTransition(island));
            var model = GameStatesGraphModel.Build(Config(menu, menu, game, orphan, island));

            Assert.IsFalse(model.GetNode(menu).IsUnreachable);
            Assert.IsFalse(model.GetNode(game).IsUnreachable);
            Assert.IsTrue(model.GetNode(orphan).IsUnreachable);
            Assert.IsTrue(model.GetNode(island).IsUnreachable, "reached only from an unreachable state");
            Assert.IsTrue(model.Problems.Any(p => p.Contains("'Orphan'") && p.Contains("reached")));
        }

        [Test]
        public void AnyStateTargetsAreReachable()
        {
            var menu = State("Menu");
            var error = State("Error");
            var model = GameStatesGraphModel.Build(Config(menu, menu, error)
                .WithAnyStateTransitions(new GameStateTransition(error)));

            Assert.IsFalse(model.GetNode(error).IsUnreachable);
            Assert.IsEmpty(model.Problems);
        }

        [Test]
        public void TransitionWithoutATargetPointsAtAMissingNode()
        {
            var menu = State("Menu");
            menu.WithTransitions(new GameStateTransition(null));
            var model = GameStatesGraphModel.Build(Config(menu, menu));

            Assert.IsNotNull(model.MissingTarget);
            var edge = model.Edges.Single();
            Assert.AreSame(model.MissingTarget, edge.To);
            Assert.IsTrue(edge.HasProblem);
            Assert.IsTrue(model.Problems.Any(p => p.Contains("no target")));
        }

        [Test]
        public void TargetOutsideTheConfigIsAProblem()
        {
            var menu = State("Menu");
            var stranger = State("Stranger");
            menu.WithTransitions(new GameStateTransition(stranger));
            var model = GameStatesGraphModel.Build(Config(menu, menu));

            var node = model.GetNode(stranger);
            Assert.IsNotNull(node);
            Assert.IsTrue(node.IsNotInConfig);
            Assert.IsFalse(node.IsUnreachable, "it is flagged for being outside the list instead");
            Assert.IsTrue(model.Edges.Single().HasProblem);
            Assert.AreEqual(1, model.Problems.Count(p => p.Contains("'Stranger'") && p.Contains("not in the list")));
        }

        [Test]
        public void DuplicateIdsAreMarkedOnBothNodes()
        {
            var first = State("Same");
            var second = State("Same");
            first.WithTransitions(new GameStateTransition(second));

            var model = GameStatesGraphModel.Build(Config(first, first, second));

            Assert.IsTrue(model.GetNode(first).IsDuplicateId);
            Assert.IsTrue(model.GetNode(second).IsDuplicateId);
            Assert.AreEqual(1, model.Problems.Count(p => p.Contains("More than one state has the id 'Same'")));
        }

        [Test]
        public void NetworkStateWithoutANetworkSceneIsAProblem()
        {
            var lobby = State("Lobby").WithScenes(new StateScene(StateSceneSource.Network, string.Empty));
            var model = GameStatesGraphModel.Build(Config(lobby, lobby));

            Assert.IsTrue(model.GetNode(lobby).HasProblem);
            Assert.IsTrue(model.Problems.Any(p => p.Contains("Network state without a Network scene")));
        }

        [Test]
        public void NetworkSceneAfterAnotherSourceIsAProblem()
        {
            var lobby = State("Lobby").WithScenes(
                new StateScene(StateSceneSource.BuildSettings, "Assets/Scenes/Ui.unity"),
                new StateScene(StateSceneSource.Network, "Assets/Scenes/Lobby.unity"));
            var model = GameStatesGraphModel.Build(Config(lobby, lobby));

            Assert.IsTrue(model.Problems.Any(p => p.Contains("first scene of a network state")));
        }

        [Test]
        public void NetworkStateWithANetworkSceneHasNoNetworkProblem()
        {
            var lobby = State("Lobby").WithScenes(new StateScene(StateSceneSource.Network, "Assets/Scenes/Lobby.unity"));
            var model = GameStatesGraphModel.Build(Config(lobby, lobby));

            Assert.IsFalse(model.Problems.Any(p => p.Contains("etwork")));
            Assert.AreEqual(new[] { "Lobby [Network]" }, model.GetNode(lobby).Scenes.ToArray());
        }

        [Test]
        public void MissingInitialStateIsReported()
        {
            var menu = State("Menu");
            var model = GameStatesGraphModel.Build(Config(null, menu));

            Assert.IsNull(model.Initial);
            Assert.IsTrue(model.Problems.Contains("No initial state."));
            Assert.IsFalse(model.GetNode(menu).IsUnreachable, "nothing to measure from");
        }

        [Test]
        public void ConfigModulesAreListedOnTheGlobalNode()
        {
            var menu = State("Menu");
            var config = Config(menu, menu).WithModules(new TestConfigModule());
            var model = GameStatesGraphModel.Build(config);

            Assert.AreEqual(new[] { new TestConfigModule().Describe() }, model.Global.Modules.ToArray());
        }

        [Test]
        public void LayoutPutsTheInitialStateFirstAndUnreachableStatesLast()
        {
            var menu = State("Menu");
            var game = State("Game");
            var end = State("End");
            var orphan = State("Orphan");
            menu.WithTransitions(new GameStateTransition(game));
            game.WithTransitions(new GameStateTransition(end));
            var model = GameStatesGraphModel.Build(Config(menu, menu, game, end, orphan));

            Assert.AreEqual(0, model.GetNode(menu).Layer);
            Assert.AreEqual(1, model.GetNode(game).Layer);
            Assert.AreEqual(2, model.GetNode(end).Layer);
            Assert.AreEqual(3, model.GetNode(orphan).Layer);
            Assert.Less(model.GetNode(menu).Position.x, model.GetNode(game).Position.x);
            Assert.Less(model.GetNode(game).Position.x, model.GetNode(end).Position.x);
            Assert.Less(model.Global.Position.y, model.GetNode(menu).Position.y, "global info sits above");
        }

        [Test]
        public void LayoutKeepsNodesOfOneColumnApart()
        {
            var menu = State("Menu");
            var a = State("A");
            var b = State("B");
            menu.WithTransitions(new GameStateTransition(a), new GameStateTransition(b));
            var model = GameStatesGraphModel.Build(Config(menu, menu, a, b));

            var first = model.GetNode(a);
            var second = model.GetNode(b);
            Assert.AreEqual(first.Position.x, second.Position.x);
            Assert.GreaterOrEqual(second.Position.y - first.Position.y, GameStatesGraphLayout.EstimateSize(first).y);
        }

        [Test]
        public void RunningMachinesAreListedUntilDisposed()
        {
            var menu = State("Menu");
            var config = Config(menu, menu);
            GameStateMachine created = null;
            void OnCreated(GameStateMachine m) => created = m;

            GameStateMachine.Created += OnCreated;
            GameStateMachine machine;
            try
            {
                machine = new GameStateMachine(config, new DiContainer());
            }
            finally
            {
                GameStateMachine.Created -= OnCreated;
            }

            Assert.AreSame(machine, created);
            Assert.IsTrue(GameStateMachine.Running.Contains(machine));
            machine.Dispose();
            Assert.IsFalse(GameStateMachine.Running.Contains(machine));
        }

        [System.Serializable]
        private sealed class TestConfigModule : GameStatesConfigModule
        {
            public override string Describe() => "Test config module";
        }
    }
}
