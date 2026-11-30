using System;
using System.Collections.Generic;
using System.Linq;
using Core.States;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.Editor.States.Graph
{
    /// <summary>
    /// Window → Fixer33 → Game States Graph. Shows a <see cref="GameStatesConfig"/> as a graph: states, "any state",
    /// the global scope, every declared transition and the problems found. Read-only; the assets stay the source of
    /// truth. In Play Mode it follows the running state machine.
    /// </summary>
    public sealed class GameStatesGraphWindow : EditorWindow
    {
        private const string ConfigPrefKey = "Fixer33.GameStatesGraph.Config";
        private const string StyleSheetName = "GameStatesGraph";

        private readonly List<GameStatesConfig> _configs = new();
        private IStatesGraphSurface _surface;
        private DropdownField _configField;
        private VisualElement _side;
        private VisualElement _problemsGroup;
        private VisualElement _playGroup;
        private Label _empty;

        private GameStatesConfig _config;
        private GameStatesGraphModel _model;
        private HashSet<int> _watched = new();
        private bool _rebuildQueued;

        [MenuItem("Window/Fixer33/Game States Graph")]
        public static void Open()
        {
            var window = GetWindow<GameStatesGraphWindow>();
            window.titleContent = new GUIContent("Game States Graph");
            window.minSize = new Vector2(560, 320);
            window.Show();
        }

        /// <summary>The config the window shows now (for tests and tools).</summary>
        public GameStatesConfig Config => _config;

        /// <summary>Shows this config; null picks one again.</summary>
        public void ShowConfig(GameStatesConfig config)
        {
            RefreshConfigList();
            Select(config);
        }

        private void CreateGUI()
        {
            titleContent = new GUIContent("Game States Graph");
            var root = rootVisualElement;
            root.AddToClassList("fgs-root");
            var sheet = FindStyleSheet();
            if (sheet != null)
                root.styleSheets.Add(sheet);

            root.Add(BuildToolbar());

            var main = new VisualElement();
            main.AddToClassList("fgs-main");
            root.Add(main);

            _surface = new GraphViewSurface();
            _surface.Element.AddToClassList("fgs-graph");
            _surface.NodeClicked += OnNodeClicked;
            main.Add(_surface.Element);

            _empty = new Label();
            _empty.AddToClassList("fgs-empty");
            _empty.pickingMode = PickingMode.Ignore;
            _surface.Element.Add(_empty);

            _side = BuildSide();
            main.Add(_side);

            RefreshConfigList();
            var saved = EditorPrefs.GetString(ConfigPrefKey, string.Empty);
            Select(_configs.FirstOrDefault(c => AssetDatabase.GetAssetPath(c) == saved) ??
                   (_configs.Count > 0 ? _configs[0] : null));

            root.schedule.Execute(UpdatePlayMode).Every(250);
        }

        private void OnEnable()
        {
            EditorApplication.projectChanged += OnProjectChanged;
            Undo.undoRedoPerformed += QueueRebuild;
            ObjectChangeEvents.changesPublished += OnObjectChanges;
            StatesPlayModeMonitor.Changed += UpdatePlayMode;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= OnProjectChanged;
            Undo.undoRedoPerformed -= QueueRebuild;
            ObjectChangeEvents.changesPublished -= OnObjectChanges;
            StatesPlayModeMonitor.Changed -= UpdatePlayMode;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private VisualElement BuildToolbar()
        {
            var toolbar = new VisualElement();
            toolbar.AddToClassList("fgs-toolbar");

            _configField = new DropdownField { label = string.Empty };
            _configField.AddToClassList("fgs-config-field");
            _configField.RegisterValueChangedCallback(_ =>
            {
                var index = _configField.index;
                if (index >= 0 && index < _configs.Count)
                    Select(_configs[index]);
            });
            toolbar.Add(_configField);

            toolbar.Add(Button("Select asset", () =>
            {
                if (_config != null)
                {
                    Selection.activeObject = _config;
                    EditorGUIUtility.PingObject(_config);
                }
            }));

            var spacer = new VisualElement();
            spacer.AddToClassList("fgs-spacer");
            toolbar.Add(spacer);

            toolbar.Add(Button("Auto layout", () => _surface?.Relayout()));
            toolbar.Add(Button("Frame all", () => _surface?.FrameAll()));
            toolbar.Add(Button("Refresh", () =>
            {
                RefreshConfigList();
                Rebuild(false);
            }));
            return toolbar;
        }

        private VisualElement BuildSide()
        {
            var side = new VisualElement();
            side.AddToClassList("fgs-side");

            var scroll = new ScrollView();
            scroll.AddToClassList("fgs-side-scroll");
            side.Add(scroll);

            _problemsGroup = new VisualElement();
            _problemsGroup.AddToClassList("fgs-panel-group");
            scroll.Add(_problemsGroup);

            _playGroup = new VisualElement();
            _playGroup.AddToClassList("fgs-panel-group");
            scroll.Add(_playGroup);
            return side;
        }

        private static Button Button(string text, Action clicked)
        {
            var button = new Button(clicked) { text = text };
            button.AddToClassList("fgs-button");
            return button;
        }

        private static StyleSheet FindStyleSheet()
        {
            foreach (var guid in AssetDatabase.FindAssets(StyleSheetName + " t:StyleSheet"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/" + StyleSheetName + ".uss", StringComparison.Ordinal))
                    return AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
            }

            return null;
        }

        #region Data

        private void RefreshConfigList()
        {
            _configs.Clear();
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(GameStatesConfig)))
            {
                var config = AssetDatabase.LoadAssetAtPath<GameStatesConfig>(AssetDatabase.GUIDToAssetPath(guid));
                if (config != null)
                    _configs.Add(config);
            }

            _configs.Sort((a, b) => string.Compare(AssetDatabase.GetAssetPath(a), AssetDatabase.GetAssetPath(b),
                StringComparison.OrdinalIgnoreCase));

            if (_configField == null)
                return;

            _configField.choices = _configs
                .Select(c => AssetDatabase.GetAssetPath(c).Replace("Assets/", string.Empty).Replace(".asset", string.Empty))
                .ToList();
            var index = _config != null ? _configs.IndexOf(_config) : -1;
            _configField.SetValueWithoutNotify(index >= 0 ? _configField.choices[index] : string.Empty);
        }

        private void Select(GameStatesConfig config)
        {
            _config = config;
            if (config != null)
            {
                EditorPrefs.SetString(ConfigPrefKey, AssetDatabase.GetAssetPath(config));
                var index = _configs.IndexOf(config);
                if (index >= 0 && _configField != null)
                    _configField.SetValueWithoutNotify(_configField.choices[index]);
            }

            Rebuild(true);
        }

        private void Rebuild(bool frame)
        {
            _rebuildQueued = false;
            if (_surface == null)
                return;

            if (_config == null)
            {
                _model = null;
                _watched.Clear();
                _surface.SetModel(null, false);
                _empty.text = _configs.Count == 0
                    ? "No Game States Config in the project.\nCreate one with Assets > Create > Game States > Config."
                    : "Pick a Game States Config.";
                _empty.style.display = DisplayStyle.Flex;
                ShowProblems(null);
                UpdatePlayMode();
                return;
            }

            _model = GameStatesGraphModel.Build(_config);
            _watched = CollectWatched(_model);
            _empty.style.display = DisplayStyle.None;
            _surface.SetModel(_model, frame);
            ShowProblems(_model);
            UpdatePlayMode();
        }

        private static HashSet<int> CollectWatched(GameStatesGraphModel model)
        {
            var ids = new HashSet<int> { model.Config.GetInstanceID() };
            foreach (var node in model.Nodes)
            {
                if (node.State != null)
                    ids.Add(node.State.GetInstanceID());
            }

            return ids;
        }

        #endregion

        #region Refresh when assets change

        private void OnProjectChanged() => QueueRebuild();

        private void OnObjectChanges(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.ChangeAssetObjectProperties)
                    continue;

                stream.GetChangeAssetObjectPropertiesEvent(i, out var change);
                if (_watched.Contains(change.instanceId))
                {
                    QueueRebuild();
                    return;
                }
            }
        }

        private void QueueRebuild()
        {
            if (_rebuildQueued || _surface == null)
                return;

            _rebuildQueued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                RefreshConfigList();
                if (_config == null && _configs.Count > 0)
                    _config = _configs[0];
                Rebuild(false);
            }).ExecuteLater(150);
        }

        #endregion

        #region Side panel and Play Mode

        private void ShowProblems(GameStatesGraphModel model)
        {
            _problemsGroup.Clear();
            _problemsGroup.Add(PanelTitle("Problems"));

            if (model == null)
            {
                _problemsGroup.Add(Line("No config selected.", "fgs-panel-line--muted"));
                return;
            }

            if (model.Problems.Count == 0)
            {
                _problemsGroup.Add(Line("No problems found.", "fgs-panel-line--ok"));
                return;
            }

            foreach (var problem in model.Problems)
                _problemsGroup.Add(Line(problem, "fgs-panel-line--problem"));
        }

        private void OnPlayModeChanged(PlayModeStateChange change) => UpdatePlayMode();

        private void UpdatePlayMode()
        {
            if (_surface == null || _playGroup == null)
                return;

            var snapshot = _config != null ? StatesPlayModeMonitor.Capture(_config) : null;
            _surface.SetPlayMode(snapshot);

            _playGroup.Clear();
            _playGroup.Add(PanelTitle("Play Mode"));
            if (snapshot == null)
            {
                _playGroup.Add(Line(EditorApplication.isPlaying
                    ? "No state machine is running for this config."
                    : "Enter Play Mode to follow the state machine.", "fgs-panel-line--muted"));
                return;
            }

            if (snapshot.Running != null)
                _playGroup.Add(Line($"Transition in progress: {Name(snapshot.Running.From)} → {Name(snapshot.Running.To)}",
                    "fgs-panel-line--running"));
            else
                _playGroup.Add(Line(snapshot.Current != null ? "Current state: " + snapshot.Current.Id : "No state is active.",
                    "fgs-panel-line--current"));

            if (snapshot.History.Count == 0)
                return;

            _playGroup.Add(Line("Last transitions", "fgs-panel-line--muted"));
            for (int i = snapshot.History.Count - 1; i >= 0; i--)
            {
                var record = snapshot.History[i];
                _playGroup.Add(Line(record.ToString() + (record.Error != null ? " (" + record.Error + ")" : string.Empty),
                    record.Status == TransitionRecordStatus.Failed ? "fgs-panel-line--failed"
                    : record.Status == TransitionRecordStatus.Running ? "fgs-panel-line--running" : null));
            }
        }

        private static string Name(GameStateDefinition state) => state != null ? state.Id : "(none)";

        private static Label PanelTitle(string text)
        {
            var label = new Label(text);
            label.AddToClassList("fgs-panel-title");
            return label;
        }

        private static Label Line(string text, string cssClass)
        {
            var label = new Label(text);
            label.AddToClassList("fgs-panel-line");
            if (cssClass != null)
                label.AddToClassList(cssClass);
            return label;
        }

        #endregion

        private void OnNodeClicked(GraphNode node, int clickCount)
        {
            UnityEngine.Object asset = node.State;
            if (asset == null && node.Kind == GraphNodeKind.Global)
                asset = _config;
            if (asset == null)
                return;

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            if (clickCount >= 2)
                EditorUtility.OpenPropertyEditor(asset);
        }
    }
}
