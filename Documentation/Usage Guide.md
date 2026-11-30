# com.fixer33.core — Usage Guide

> **4.0.0:** adds game states, content scopes and screen layout (section 3.0). Addressables and UniTask are now required; `DataSaver.Init()` returns `UniTask` on every platform.
>
> **3.0.0:** purchasing, ads, analytics, the Windows Store layer, `YandexDataSaver`, `UWPFullscreenServices` and the IAP samples moved to `com.fixer33.platform-services` (same namespaces and GUIDs). Mentions of them below describe that package now.


| | |
|---|---|
| Package | `com.fixer33.core` (display name "Core") |
| Version described | 4.0.0 |
| Minimum Unity | 6000.0 |
| Git URL | `https://github.com/Fixer33/PackageCore.git` |

This guide explains how to install and use the package as it is in version 4.0.0. Anything marked **(assumed)** was inferred and not read directly from the package files. For architecture details see `Package Description.md`, and for unresolved points see `Open Questions.md` (both in this folder).

---

## 1. Installation

### 1.1 Recommended: through `com.fixer33.package-installer`

1. Install `com.fixer33.package-installer` by its Git URL (Package Manager > **+** > *Add package from git URL*).
2. Open its window and install **Core** from the **Core** group. The installer entry is:

   ```json
   {
     "PackageName": "Core",
     "PackageId": "com.fixer33.core",
     "PackageUrl": "https://github.com/Fixer33/PackageCore.git",
     "Dependencies": [ "com.fixer33.extenject-fork" ]
   }
   ```

   The installer adds the Extenject fork (`com.fixer33.extenject-fork`, `https://github.com/Fixer33/ZenjectPackage.git`) for you.
3. The installer also adds **UniTask** (`com.cysharp.unitask`, `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`), a required dependency since 4.0.0. UniTask and the Extenject fork are not on the Unity registry, so `package.json` can only name them; they must be installed by git URL (the installer does it).

### 1.2 Manual: by Git URL

In Package Manager > **+** > *Add package from git URL*, add these in order:

```
https://github.com/Fixer33/ZenjectPackage.git
https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask
https://github.com/Fixer33/PackageCore.git
```

`package.json` also declares `com.unity.test-framework`, `com.unity.addressables` 2.8.1 and the UI module, and Unity resolves those automatically. Without the two git packages above, the Package Manager reports `com.fixer33.extenject-fork` / `com.cysharp.unitask` as not found.

### 1.3 Optional packages and SDKs

Install these only for the services you use (see section 5):

- Unity Purchasing (`com.unity.purchasing`) for `UnityIAP`
- Unity Services Core and Analytics (`com.unity.services.core`, `com.unity.services.analytics`) for `UnityAnalytics` and the Unity Services start-up
- Netcode for GameObjects (`com.unity.netcode.gameobjects`) for `SingletonNetworkBehaviour<T>`
- Third-party SDKs that you add yourself: AppLovin MAX (`ApplovinAds`), Samsung IAP (`SamsungIAP`; files ship as a sample), Simple IAP System (`SimpleIAP`), Yandex Games YG2 (`YandexDataSaver`)

### 1.4 Samples

Import these from Package Manager > Core > *Samples*:

- **UnityIAP Validation (Unity IAP below 5.0.0)**: contains `ValidatorInstaller`, which sets `UnityIAP.ValidationMethod` to Unity's `CrossPlatformValidator`. Generate Unity IAP's `GooglePlayTangle` / `AppleTangle` classes first (Unity IAP receipt obfuscation), or the sample will not compile.
- **Samsung IAP**: `Plugins/Android` with `samsung-iap-6.3.0-release.aar`, `AndroidManifest_Samsung.xml` and `proguard-samsungiap.txt`.

---

## 2. Minimal setup

The goal of this setup is local save data plus a debug IAP, with no third-party SDKs.

1. Make sure a Zenject `ProjectContext` exists (Extenject's standard `Resources/ProjectContext` prefab) **(assumed standard Extenject workflow)**.
2. Create the service assets with *Assets > Create*:
   - *Services/DataSaving/Player Prefs* → `PlayerPrefsSaver`
   - *Services/Purchasing/Debug* → `DebugIAP`
   - (optional) *Services/Purchasing/Products/Non consumable data* → an `IAPNonConsumable` product. Set its **Id**.
3. Create *Assets > Create > Installers/Service* → `ServiceInstaller`. In **Services**, fill the array for every platform you build for (Android, Samsung, Mac, IOS, Windows, UWP, Web) with the assets from step 2. Leave **Unity Services Environment** empty unless you use Unity Gaming Services environments.
4. Add the `ServiceInstaller` asset to the `ProjectContext`'s **Scriptable Object Installers** list.
5. Enter Play Mode. `ServiceInitializer` initializes every listed service and then raises `ServiceInitializer.ServicesInitialized`.

```csharp
using Core.Services;
using UnityEngine;

public class Boot : MonoBehaviour
{
    private void Start()
    {
        if (ServiceInitializer.AreServicesInitialized)
            OnReady();
        else
            ServiceInitializer.ServicesInitialized += OnReady;
    }

    private void OnReady()
    {
        ServiceInitializer.ServicesInitialized -= OnReady;
        Debug.Log("All services ready");
    }
}
```

Since 4.0.0 `ServiceInstaller` and `ServiceInitializer` always exist: Extenject is a required dependency. To add game states, continue with section 3.0.

---

## 3. Using the public API

All services are `ScriptableObject` assets derived from `ServiceScriptableObject`. Game code talks to them through **static facades** on the abstract base classes (`IAP`, `ADS`, `Analytics`, `DataSaver`). Only one active implementation of each base is expected at a time.

### 3.0 Game states, content scopes, screen layout (4.0.0)

The design behind this is `Assets/DOCUMENTATION/Game States/Design.md` in the CustomPackages project. Views (transition views, entry views, state views) come from `com.fixer33.ui-core`; core only defines the contracts.

#### Setup

1. *Assets > Create > Game States > State* for each state (`GameStateDefinition`). Fill in:
   - **Id**: stable string used in code, saves and logs (filled with the asset name when empty; it doesn't follow renames).
   - **Installers** (`ScriptableObjectInstaller`s) and **Installer Prefabs** (`MonoInstaller` prefabs): bind the state's controllers. They are installed into the state's own child container.
   - **Scenes** (optional): `Addressable` (default), `BuildSettings` or `Network`. The first scene replaces the loaded scenes and becomes active; the rest load additively.
   - **Entry View** (optional) and **Transitions**: one entry per target state, each with an optional transition view.
   - **Modules**: "Add module" lists the module types of installed packages (ui-core adds the state's views this way).
2. *Assets > Create > Game States > Config* (`GameStatesConfig`): list every state, pick the **Initial State**, the **Default Transition View** (usually Loading), "from any state" transitions (e.g. Any → Menu), and **Unload Unused Assets** (`Auto` = on for Android, iOS, Web).
3. *Assets > Create > Installers > Game States* (`GameStatesInstaller`), reference the config, and add it to the `ProjectContext`'s installers **after** the `ServiceInstaller`.
4. Enter Play Mode: once `ServiceInitializer.ServicesInitialized` fires (right away when no `ServiceInitializer` is bound), the machine enters the initial state. Turn off **Enter Initial State On Start** to call `GoTo` yourself.

The inspectors list problems (missing targets, duplicate ids, scenes not in Build Settings, unknown view types).

#### Controllers and state changes

```csharp
using System.Threading;
using Core.States;
using Cysharp.Threading.Tasks;
using Zenject;

public class LevelPayload { public int Level; }

// Bound in the Gameplay state's installer: Container.BindInterfacesAndSelfTo<LevelController>().AsSingle();
public class LevelController : IInitializable, IAsyncInitializable, ITickable, System.IDisposable
{
    [Inject] private IGameStateMachine _states;
    [Inject] private GameStateContext _state;                     // this state: container, content, lifetime
    [InjectOptional] private IStatePayload<LevelPayload> _payload; // not bound when GoTo got no payload

    public void Initialize() { }                                   // after the installers, before scenes load

    public async UniTask InitializeAsync(object payload, CancellationToken ct)
    {
        // All IAsyncInitializables of the state run in parallel; the transition view stays until they finish
        var level = await _state.Content.LoadAsync<LevelData>($"Level{_payload.Value.Level}", null, ct);
    }

    public void Tick() { }                                         // only while the state is active

    public void Exit() => _states.GoTo("Menu").Forget();
    public void Dispose() { }                                      // the state exits
}

// Anywhere with the machine injected:
await _states.GoTo("Gameplay", new LevelPayload { Level = 3 });
```

- `GoTo` calls made during a transition are queued and run in order. The returned `UniTask<StateTransitionResult>` never throws; check `Status`. **Don't await `GoTo` from code that runs inside a transition** (an `IAsyncInitializable`, a module): it would wait for itself. Use `.Forget()`.
- A transition that isn't declared (in the old state's **Transitions** or as "from any state") logs an error in the editor and development builds and runs anyway. Re-entering the same state (restart) is a transition like any other and must be declared too.
- `TransitionFailed` is raised when a step fails. `StateTransitionFailure.StateLost` says whether the old state had already exited (then `Current` is null and the transition view stays shown; the project decides: retry, go to the menu).
- Cancelling the token drops a queued request. While the new state enters, it cancels the entering (the old state has already exited, so it counts as a failure with `StateLost`).
- Prefabs never reference `GameStateDefinition` assets: ask for a state by id, or inject `GameStatesConfig`.
- Use classes as payloads (IL2CPP may fail to bind `IStatePayload<T>` for a struct).

Pipeline (Design §4.3): show transition view → old state exits (modules' `ExitAsync`, scenes unloaded, container disposed, modules' `Release`, root destroyed, `ContentScope` disposed) → optional `Resources.UnloadUnusedAssets()` → child container + installers + modules' `InstallBindings` + `IInitializable` → scenes (with `SceneContext.ParentContainers` = the state container, so a scene's `SceneContext` is a child of the state) → modules' `EnterAsync` → `IAsyncInitializable`s → entry view → hide transition view → `StateChanged`. `ITickable`s of the state tick only while it is active.

#### Content scopes (`Core.Content`)

`ContentScope` loads through Addressables and releases everything it holds when disposed. The state container binds the state's scope as `ContentScope`; the global one is also bound with `[Inject(Id = ContentScope.GlobalId)]`.

```csharp
var icon = await _content.LoadAsync<Sprite>(itemData.IconReference, progress, ct); // ContentLoadException on failure
_content.Release(icon);                                                           // optional early release
Debug.Log(ContentScope.DescribeActive());                                         // who holds what
```

No synchronous loads (`WaitForCompletion`): WebGL can't wait. Failed, cancelled and late loads are released for you.

#### Screen layout (`Core.Layout`)

`IScreenLayoutService.Current` gives `Size`, `Orientation`, `Aspect`, `ShortSideRatio` (short / long side: phones about 0.45–0.56, tablets 0.65–0.8), `SafeArea` and `Platform`. `LayoutChanged(old, new)` fires at the end of a frame in which the screen (or the Game view) was resized. Nothing is polled per frame; on Android and iOS players the safe area is also compared once a second, because rotating landscape-left to landscape-right moves it without a resize.

#### Game States Graph window (Editor)

*Window > Fixer33 > Game States Graph* draws a `GameStatesConfig` as a read-only graph (design §10). Pick the config in the toolbar (the only one in the project is selected automatically; the choice is remembered). The assets stay the source of truth: edit them in the Inspector, and the graph refreshes by itself.

- **State nodes** show the state id, its scenes with their source (`Addressable`, `BuildSettings`, `Network`), installers, modules and the entry view. When a module lists views (ui-core's state views module) the node shows the view count with load and keep policies; other modules show their `Describe()` text (their type name by default). The initial state has a **START** badge.
- The **Any state** node (only when the config has "from any state" transitions) is the source of those edges. The **Global** node lists the config modules: global views (names and policies), the Netcode adapter settings and the like.
- **Edges** are the declared transitions, labeled with the transition view type or `default` (the config's default view). Nodes can be moved; nothing can be connected or deleted. *Auto layout* arranges them in columns from the initial state (by shortest path), with unreachable states and missing targets in the last column.
- **Problems** are drawn in red on the node and listed in the side panel: states unreachable from the initial state (a "from any state" transition counts as a path), transitions with no target or to a state outside the config's list, duplicate ids, network states (those with `Network` scenes) whose Network scene entries are empty or whose first scene is not a Network scene, plus everything the state inspector reports (scenes not in Build Settings, missing installers, unknown view types).
- **Click** a node to select and ping its asset; **double-click** opens it in a Properties window. The Global node selects the config.
- **Play Mode:** the window follows the running `GameStateMachine` of the selected config. The current state is green, the state being entered is amber, the last five transitions are highlighted on their edges and numbered in order (`#1`, `#2`, ...), and the side panel lists the last transitions with timestamps (running and failed ones marked). States that hold content show their `ContentScope` counts (assets, scenes). The history starts when the machine is created, whether or not the window was open.

Tools can find running machines through `GameStateMachine.Running` (the machines that exist and are not disposed) and `GameStateMachine.Created` (raised from the constructor, before the first transition, so a tool can subscribe to the events).

#### Extension points

- `GameStateModule` / `GameStatesConfigModule`: `[Serializable]` classes added to the definitions or the config. They must keep no per-run state in fields (they live in shared assets); bind runtime objects into the state container instead. `ExitAsync` and `Release` can also run for a state whose entering failed part-way.
- `IStateTransitionPresenter`: bind one in the global container to show transition and entry views (ui-core does this).
- `IStateSceneLoader`: bind one in the global container to load more scene sources (the Netcode adapter loads `Network` scenes, see Multiplayer below). Bound loaders are asked before the built-in Addressable and BuildSettings loaders.
- `IGameStateMachine.GoToExternallyLoaded(state, payload, ct)`: enter a state whose first scene someone else is already loading in Single mode (a network client following the host). It runs like `GoTo`, but leaves the old state's scenes to that load (no unload, no `Resources.UnloadUnusedAssets()`), and `StateTransition.ScenesLoadedExternally` is true. The state's scenes still go through the scene loaders, which wait for the external load instead of starting one.

#### Multiplayer (Netcode for GameObjects)

The optional assembly `Fixer33.Core.Netcode` (folder `Runtime/Netcode`) compiles only when `com.unity.netcode.gameobjects` **2.1.1 or newer** is installed. The state machine stays local; `NetcodeStateAdapter` connects it to `NetworkManager.SceneManager`. Design: §8.1.

Setup:

1. Make the network states' scenes `Network` scenes (they must be in Build Settings; Netcode loads by name). The **first** scene of a network state must be a `Network` scene (it is loaded Single for everyone); more `Network` scenes load additively. Keep offline states (menu) on `BuildSettings` or `Addressable` scenes.
2. On the `GameStatesConfig`, *Modules > Add > NetcodeStatesModule* and fill in:
   - **Offline State**: where every peer goes when its session ends (usually Menu). Declare an Any → Menu transition.
   - **Client Load Timeout** (host, default 30 s): how long the host waits for all clients to load a state's scene before going on without them. 0 = wait for Netcode's own `LoadEventCompleted` (`NetworkConfig.LoadSceneTimeOut`, 120 s by default).
   - **Activation Hold Timeout** (client, default 15 s): see "Client side" below.
   Or, from your own installer next to the `GameStatesInstaller` bindings: `NetcodeStateAdapter.Bind(Container, new NetworkStateSettings().WithOfflineState(menu))`.
3. Keep `NetworkConfig.EnableSceneManagement` on. The adapter finds the `NetworkManager` itself (`NetworkManager.Singleton`, or the next one created).

Host / client flow:

```csharp
using Core.States;
using Core.States.Networking;
using Cysharp.Threading.Tasks;
using Unity.Netcode;
using Zenject;

public class MenuController
{
    [Inject] private IGameStateMachine _states;

    // Host: start the session, then go to the lobby like any other state. The Lobby state's Network scene
    // loads through NetworkManager.SceneManager; clients follow on their own. GoTo completes once every client
    // loaded it (or the Client Load Timeout ran out).
    public async UniTaskVoid Host()
    {
        NetworkManager.Singleton.StartHost();
        var result = await _states.GoTo("Lobby");
        if (result.Succeeded == false) NetworkManager.Singleton.Shutdown();   // the adapter then routes to Menu
    }

    // Client: just connect. Netcode's synchronization loads the host's scenes, and the adapter enters the
    // matching state (Lobby) on this client. Don't call GoTo for network states on a client.
    public void Join() => NetworkManager.Singleton.StartClient();

    // Leaving: shut down; the adapter sends everyone (this peer) to the Offline State.
    public void Leave() => NetworkManager.Singleton.Shutdown();
}

// Host, in the Lobby state: start the run. Clients follow to Level.
public class LobbyController
{
    [Inject] private IGameStateMachine _states;
    [Inject] private NetworkStateAdapter _network;   // optional: timed-out clients, scene → state map

    public void StartRun() => _states.GoTo("Level").Forget();
}

// In the Menu state: why did we come back?
public class MenuMessages : IInitializable
{
    [InjectOptional] private IStatePayload<NetworkSessionEnded> _ended;

    public void Initialize()
    {
        if (_ended?.Value.Reason == NetworkSessionEndReason.Disconnected)
            ShowPopup("Disconnected: " + _ended.Value.Message);   // host left, kicked (with the server's reason)
    }

    private void ShowPopup(string text) { }
}
```

What happens:

- **Host/server**: a local `GoTo` runs the normal pipeline. At the scene step the adapter calls `NetworkManager.SceneManager.LoadScene` (Single for the first scene, Additive for the rest; `SceneContext.ParentContainers` is the state container), waits for the host's own load, then for `LoadEventCompleted` or the Client Load Timeout. Late clients are logged and raised through `NetworkStateAdapter.ClientsTimedOut`. If another scene event is still running, the adapter retries until it ends. Leaving a network state unloads its additive scenes through the network; the first (Single) scene stays until the next Single load replaces it (Netcode only unloads additive scenes).
- **Client**: when the host starts loading the first `Network` scene of a state (live or during the join synchronization), the adapter **holds the scene before it activates** (`allowSceneActivation = false`) and calls `GoToExternallyLoaded(state)`. The machine shows the transition view, exits the current state, creates the new state container and sets it as `SceneContext.ParentContainers`; then the adapter releases the scene and waits for the client's own `LoadComplete`. So the scene's `SceneContext` is a child of the state container, as on the host. Additive scenes of the state are taken when the host loads them. A client never starts scene loads itself.
- **Session end** (host left, kicked, connection lost or refused, transport failure, local `Shutdown`): pending loads fail (the transition reports `TransitionFailed`), then `GoTo(OfflineState, new NetworkSessionEnded(reason, message, wasHost))`, unless the machine is already in or heading to that state. Without an Offline State nothing is routed. Don't also `GoTo` the menu yourself after `Shutdown()`.
- **Payloads are not synced.** A client enters the followed state with `NetworkStateAdapter.FollowPayload(state)` (null by default). Send what clients need (level id, game mode) the way you do today: network variables or RPCs before the host changes state, and read them in the state's controllers.

Pitfalls:

- While a client's scene is held, Unity runs no later scene or asset loads. The adapter releases it at the scene step, or after the Activation Hold Timeout with a warning (the scene then wakes up with the wrong parent container). Keep transition views preloaded (global views marked Preload) and don't start Addressables loads in `ExitAsync` of states that clients leave by following the host.
- `GoToExternallyLoaded` doesn't unload the old state's scenes: the host's Single load replaces them. An old state's Addressable scene is released with its `ContentScope` after that load; prefer `BuildSettings` scenes for states that clients leave by following the host (the menu).
- On a client, additive network scenes are unloaded when the host unloads them, which can be just before the client leaves the state.
- Network scenes are matched by **scene name** (Netcode's own key); two states can't share a `Network` scene (the adapter logs an error).
- `IContentBackend`: bind one in the global container to change where state content comes from (tests use a fake).
- `[SingleInstanceAsset]` / `ISingleInstanceAsset`: marks ScriptableObject types that must exist once at runtime (never in a bundle and the player build at once). The build check (below) reports every violation and fails the player build.

### 3.1 Service framework (`Core.Services`)

| Member | Use |
|---|---|
| `IService.IsServiceInitialized`, `InitializeService()`, `DisposeService()` | Contract every service implements. |
| `ServiceScriptableObject` | Abstract asset base. Set `IsServiceInitialized = true` when ready. |
| `ServiceInstaller` (*Installers/Service*) | Zenject installer. Binds `ServiceInitializer` with the current platform's service list. |
| `ServiceInitializer.AreServicesInitialized` / `ServicesInitialized` | Static flag and event, set once **every** listed service reports initialized. |

### 3.2–3.4 In-app purchases, ads, analytics

Two hooks stay in core (3.1.0) so UI and gameplay code need no SDK:
- `Core.Services.Monetization.PremiumStatus`: `IsReady`, `IsOwned`, event `Changed`. A purchasing service calls `SetSource(isReady, isOwned)` and `NotifyChanged()`.
- `Core.Services.Ads.AutomaticAdRequest`: `new AutomaticAdRequest(ignoreCooldown).Invoke()` asks for an automatic ad. An ads service receives each new request through `AutomaticAdRequest.SetRegistrationHandler`. Without a handler it does nothing.

`com.fixer33.platform-services` connects both automatically.

> Moved to `com.fixer33.platform-services` in core 3.0.0 (same namespaces). See that package's documentation.

### 3.5 Save data (`Core.Services.DataSaving`)

Create *Services/DataSaving/Player Prefs* (`PlayerPrefsSaver`) or *Services/DataSaving/Player Prefs Encrypted* (`PlayerPrefsEncrypted`) and add it to the `ServiceInstaller`.

```csharp
using Core.Services.DataSaving;

public enum SaveKey { Coins, MusicOn, PlayerName }

DataSaver.ExecuteOnInit(() =>
{
    DataSaver.SetValue(SaveKey.Coins, 120);           // int -> SerializedInt (implicit)
    DataSaver.SetValue(SaveKey.MusicOn, true);
    DataSaver.SetValue(SaveKey.PlayerName, "Ivy");

    int coins    = (int)DataSaver.GetValue(SaveKey.Coins);     // 0 when missing
    bool music   = (bool)DataSaver.GetValue(SaveKey.MusicOn);  // false when missing
    bool isRich  = DataSaver.GetValue(SaveKey.Coins) == 1000;  // == / != against int, float, bool, string
});
```

- `DataSaver.IsReady` tells you whether the saver is initialized, and `await DataSaver.WaitForInitialization()` waits for it.
- For non-enum keys, implement `IDataSaveKey` (`GetDataSaveID()` = group, `GetDataSaveKey()` = key) and use `SetValueCustomKey` / `GetValueCustomKey`. `IAPNonConsumable` implements it already.
- Supported value types: `SerializedBool`, `SerializedInt`, `SerializedFloat`, `SerializedString` (all `SerializedValueBase`).
- Every `Set…` call saves immediately.

### 3.6 Links (`Core.Installers.LinkInstaller`)

Create *Installers/Link*, fill **Privacy Policy Main**, **Terms Of Use Main** and **Store Link** per platform, and add the asset to a Zenject context.

```csharp
using Core;
using Core.Installers;
using Zenject;

[Inject(Id = LinkId.PrivacyPolicy)] private string _privacyUrl;   // via Zenject
string store = LinkInstaller.GetLink(LinkId.StoreLink);           // static; "" before InstallBindings ran
Application.OpenURL(_privacyUrl);
```

### 3.7 UI contract (namespace `UI`)

`IView` (`Show`, `Hide`, `ShowInstant`, `HideInstant`, `IsVisible()`, `IsInHierarchy`, `GameObject`, `VisibilityChanged` with `ViewVisibilityArgs`) and `IViewData` (default `Get<T>()` cast helper) only define the contract. This package contains no implementation. Use `view.IsAlive()` (extension in `IScreenViewExtensions`) or `IView.IsAlive(view)` to check that a view still exists.

Since 4.0.0 views can be thrown away and rebuilt (for a new screen layout) without losing state: implement `IBindableView<TData>` (`Bind(data)` is called by the controller, or by the view service on show and after a rebuild; the view doesn't keep the data as its source of truth) and, for purely UI-local state such as scroll position or the selected tab, `ICapturableViewState` (`Capture()` on the old instance, `Restore(state)` on the new one after `Bind`).

### 3.8 Utilities (`Core.Utilities`, `Core.Security`)

```csharp
[SerializeField] private PlatformDependentReference<string> _leaderboardId; // fields Android, Samsung, Mac, IOS, Windows, UWP, Web, YouTube (+ SplitYouTube, YouTubeDesktop)
string id = _leaderboardId.Get();                 // value for PlatformUtility.CurrentPlatform
string other = _leaderboardId.Get(PlatformSpecification.YouTubeMobile);

if (PlatformUtility.IsForCurrentPlatform(PlatformSpecification.GP | PlatformSpecification.IOS)) { … }

[SerializeField] private MinMax _spawnDelay;     // drawer shows min/max fields
float d = _spawnDelay.Random();
float c = _spawnDelay.Clamp(value);

[SerializeField] private Tag _enemyTag;          // tag dropdown
bool isEnemy = other.CompareTag(_enemyTag);      // implicit string conversion

[SerializeField] private TypeReference<IMyStrategy> _strategy;   // popup of non-abstract types assignable to IMyStrategy
var instance = (IMyStrategy)System.Activator.CreateInstance(_strategy.Get());

public class GameState : Singleton<GameState> { }                    // GameState.Instance
public class AudioRoot : SingletonBehaviour<AudioRoot> { }           // MonoBehaviour singleton

var enc = new StringEncryptor(key32Chars, iv16Chars);
string cipher = enc.Encrypt("text");
string plain  = enc.Decrypt(cipher);
```

`PlatformSpecificObject` is a component that destroys its GameObject (or disables it when **Disable Instead Of Destroy** is set) when the current platform is not in its **Platform** flags.

**Platforms.** `PlatformSpecification` is a flags enum: `Mac` 1, `WebMobile` 2, `WebDesktop` 4, `Windows` 8, `IOS` 16, `GP` 32, `UWP` 64, `Samsung` 128, `YouTubeMobile` 256, `YouTubeDesktop` 512, `YouTube` (both), `ALL` 65535. `PlatformUtility.CurrentPlatform` is set from compile defines: Android is `GP` or `Samsung` (`SAMSUNG_BUILD`), WebGL is `WebDesktop`, or with `YOUTUBE_BUILD` one of the two YouTube flags. `IsForCurrentPlatform(mask)` / `Matches(mask, platform)`: true when they share a bit; a `None` mask matches nothing; an unknown platform (`None`, e.g. Linux) matches only `ALL`.

**YouTube Playables (WebGL + `YOUTUBE_BUILD`).** Mobile vs desktop is decided once at startup (before the splash screen) by `YouTubeFormFactor.Detector` (default `BrowserFormFactorDetector`: `navigator.userAgentData.mobile`, then the CSS media queries `(pointer: coarse)` + `(hover: none)`, then touch points with a mobile user agent, through `Runtime/Plugins/WebGL/CoreFormFactor.jslib`; it uses neither the Page Visibility API nor language APIs, both forbidden by Playables). To use another source (a Playables SDK bridge), assign your own `IFormFactorDetector` to `YouTubeFormFactor.Detector` in a `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` method. `PlatformUtility.IsYouTube` is true on both. On YouTube builds `ServiceInitializer` doesn't start Unity Services (Playables forbid external calls, and Unity Services also starts Unity IAP).

```csharp
if (PlatformUtility.IsYouTube) { … }
if (PlatformUtility.IsForCurrentPlatform(PlatformSpecification.YouTubeMobile)) { … } // touch controls
```

**Platform in the editor.** `CurrentPlatform` follows the active build target (`BuildPlatformMapping.ForActiveBuildTarget()`, so the build profile's `SAMSUNG_BUILD` / `YOUTUBE_BUILD` count). *Tools > Platform Simulation > Simulate YouTube* (per machine and project) makes the editor run as YouTube on any target. Whenever it runs as YouTube, the Game view decides the form factor when Play Mode starts: landscape or square → `YouTubeDesktop`, portrait → `YouTubeMobile`; it stays fixed for the session (restart Play Mode after resizing). The current platform is shown in the main window title and logged when Play Mode starts. `PlatformUtility.EditorSetPlatform(platform)` sets it from editor code and tests (raises `CurrentPlatformChanged`).

---

#### Build content checks (Editor)

Needs no setup. Before every player build, `BundleContentCheck` works from asset dependencies (no content build) and compares what the player (enabled scenes, Resources, preloaded assets) and each Addressables bundle would contain:

- **Error, build fails:** a `[SingleInstanceAsset]` asset reachable from the player and a bundle, or from two bundles. Fix: don't reference it from prefabs/scenes that go into bundles (inject it from the container), or make it Addressable itself so every bundle shares one copy (that fixes the two-bundle case, not player + bundle).
- **Warning:** other duplicated assets (fonts, shaders, materials), listed in one message. *Tools > Fixer33 > Content > Regroup shared content* moves assets that two or more bundles copy into the group "Shared Content" (labeled per set of users, packed by label). Run it again after content changes.
- Every player build also sets "Build Addressables on Player Build" to "Build with Player" in the project's Addressables settings (it used to follow a per-machine editor preference). If you build content separately and don't want that, you can't turn it off through the package.
- *Tools > Fixer33 > Content > Check bundle content* runs the same check on demand and prints the report. Limits: the type is read from the asset's main object, so a single-instance ScriptableObject nested as a sub-asset isn't seen; assets outside `Assets/` and `Packages/` are ignored.
- In tests, `BundleContentCheck.Analyze(bundles, playerRoots, isSingleInstance)` takes bundles and player roots as data.


## 4. Editor windows and menu paths

Its editor features are:

| Where | What |
|---|---|
| *Assets > Create > Installers/Service* | `ServiceInstaller` (only with `USE_EXTENJECT`) |
| *Assets > Create > Installers/Link* | `LinkInstaller` |
| *Assets > Create > Services/Purchasing/* `Unity IAP` (needs `USE_UNITY_IAP`), `Samsung IAP`, `Windows store`, `Debug`, `Free IAP`, `Simple IAP` (needs `SIS_IAP`) | IAP implementations |
| *Assets > Create > Services/Purchasing/Products/* `Consumable data`, `Non consumable data`, `Subscription data` | Products |
| *Assets > Create > Services/Ads/Applovin* | `ApplovinAds` |
| *Assets > Create > Services/Ads/Unity analytics* | `UnityAnalytics` |
| *Assets > Create > Services/Automatic ad tracking* | `AutomaticAdTrackingService` |
| *Assets > Create > Services/DataSaving/Player Prefs* and *…/Player Prefs Encrypted* | Save data services |
| *Assets > Create > Services/UWP Fullscreen* | `UWPFullscreenServices` |
| *Assets > Create > Analytics event* | `AnalyticsEvent` |
| `DataSaver` asset context menu (⋮) *Clear all data* | Calls the saver's `ClearData()` (deletes the PlayerPrefs key `StoredData` for both PlayerPrefs savers) |
| *Window > Fixer33 > Game States Graph* | Read-only graph of a `GameStatesConfig` (states, transitions, problems, Play Mode state); see "Game States Graph window" in section 3.0 |
| *Tools > Platform Simulation > Simulate YouTube* | Editor runs as YouTube (mobile or desktop from the Game view's orientation); see "Platforms" in section 3.8 |
| *Tools > Fixer33 > Content* | **Check bundle content** (single-instance and duplicate check), **Regroup shared content** (shared-assets group) |
| Inspectors | `MinMaxDrawer` / `MinMaxIntDrawer`, `TagDrawer`, `TypeReferenceDrawer`, `SimpleIAPEditor` (shows "No SimpleIAP imported!" without `SIS_IAP`), Play Mode inspector for `AnalyticsEvent` |

`YandexDataSaver` has no *Create* menu entry.

---

## 5. Configuration and scripting defines

### 5.1 Defines set automatically by the runtime asmdef (`versionDefines`)

| Package installed | Version | Define | Effect |
|---|---|---|---|
| `com.fixer33.extenject-fork` | ≥ 6.0.2 | `USE_EXTENJECT` | Compiles `ServiceInstaller` and `ServiceInitializer` |
| `com.unity.services.core` | ≥ 1.13.0 | `USE_UNITY_SERVICES` | `ServiceInitializer` calls `UnityServices.InitializeAsync` first (with the environment name if set) |
| `com.unity.purchasing` | ≥ 4.12.2 | `USE_UNITY_IAP` | Real `UnityIAP` |
| `com.unity.purchasing` | ≥ 5.0.1 | `USE_UNITY_IAP_NEW` | `UnityIAP` uses the 5.x `StoreController` path. Older versions use the `[Obsolete]` legacy path. |
| `com.unity.services.analytics` | ≥ 6.0.2 | `USE_UNITY_ANALYTICS` | Real `UnityAnalytics` |
| `com.unity.netcode.gameobjects` | ≥ 2.7.0 | `NETCODE_FOR_GAMEOBJECTS` | `SingletonNetworkBehaviour<T>` |
| `com.unity.netcode.gameobjects` | ≥ 2.1.1 | `FIXER33_NETCODE` (in `Fixer33.Core.Netcode` only) | Compiles the Netcode state adapter assembly (`NetcodeStateAdapter`, `NetcodeStatesModule`) |

### 5.2 Defines you set yourself (Player Settings > Scripting Define Symbols)

| Define | Enables |
|---|---|
| `APPLOVIN` | Real `ApplovinAds` (AppLovin MAX SDK required) |
| `SAMSUNG_BUILD` | Real `SamsungIAP`. It also makes `PlatformDependentReference<T>.Get()` return the **Samsung** value and `PlatformUtility.CurrentPlatform` report `Samsung` on Android. |
| `YOUTUBE_BUILD` | WebGL only: YouTube Playables. `PlatformUtility.CurrentPlatform` is `YouTubeMobile` or `YouTubeDesktop` (detected at startup), `PlatformDependentReference<T>.Get()` returns the **YouTube** value (or **YouTubeDesktop** with **Split YouTube**), `ServiceInitializer` skips Unity Services, and the build tools map the build to `YouTube` (both form factors' view variants are kept). |
| `SIS_IAP` | `SimpleIAP` (Simple IAP System). See pitfalls. |
| `PLUGIN_YG_2` **and** `Storage_yg` | Real `YandexDataSaver` (Yandex Games YG2 plugin) |

Unity's own `ENABLE_WINMD_SUPPORT` (UWP) enables the real Microsoft Store calls in `WinStoreIAP` and the full-screen switch in `UWPFullscreenServices`.

### 5.3 Inspector settings worth knowing

- `IAP` (all implementations): **Max Initialization Attempts** (default 20; retry delay = interval × attempt²), **Initialization Reattempt Interval Ms** (default 1500), **Is Debug Premium** (Editor only: forces `IsPremiumPurchased()` to true), **Premium Products**.
- `UnityIAP`: **Products**, **Save Non Consumables** (caches ownership in `DataSaver`, so a `DataSaver` service is required), **Subscription Store Sync Time** (default 10, clamped to at least 30 when edited in the Editor).
- `SamsungIAP`: **Build Mode**, **Test Result**, **Additional Products**.
- `DebugIAP`: **Is Initialization Successful**, **Are Products Owned**, **Are Purchases Successful**.
- `FreePurchaseIAP`: **Price String**.
- `ADS`: **Is Banner Visible From Start**, **Iap Connection Enabled**.
- `AutomaticAdTrackingService`: **Run Ad On Initialize**, **Primary Sequence**, **Looped Sequence**.
- `UWPFullscreenServices`: **Init Delay** (seconds).

---

## 6. Extension points

| Subclass / implement | Override |
|---|---|
| `ServiceScriptableObject` | `InitializeService()`, optional `DisposeService()`. Set `IsServiceInitialized = true`. |
| `IAP` | `Initialize(EventCallbackCollection)`, `PurchaseProduct(IAPProductBase)`, `GetProductCost`, `IsProductOwned`, `RestorePurchases`, optional `DisposeIAP()`. Report results through the `EventCallbackCollection` callbacks (`Initialized`, `InitializeFailed`, `ProductPurchased`, `ProductPurchaseFailed`, `UnknownErrorOccured`). |
| `ADS` | `Initialize(CallbackCollection)`, `ShowInterstitial()`, `DestroyInterstitial()`, `ShowRewarded()`, `ShowAppOpen()`, `SetBanner(bool)`, `DestroyBanner()`, optional `DisposeAds()` |
| `Analytics` | `Init(Action initCallback)`, `SendEvent(AnalyticsEvent)` |
| `DataSaver` | `LoadData()`, `SaveData(DataSaverData)`, `ClearData()`, optional `Init()` |
| `IAPConsumable` | `OnConsume()` |
| `AnalyticsEventParameterCollectionBase` | Public static fields = parameters |
| `IDataSaveKey`, `IAdPaywall`, `UI.IView`, `UI.IViewData` | Implement the interface |
| `UnityIAP.ValidationMethod` | Assign a delegate |

### Worked example: a JSON-file `DataSaver`

```csharp
using System.IO;
using Core.Services.DataSaving;
using UnityEngine;

[CreateAssetMenu(fileName = "File saver", menuName = "Services/DataSaving/JSON File")]
public class JsonFileDataSaver : DataSaver
{
    [SerializeField] private string _fileName = "save.json";

    private string FilePath => Path.Combine(Application.persistentDataPath, _fileName);

    protected override DataSaverData LoadData()
    {
        if (File.Exists(FilePath) == false)
            return new DataSaverData();

        // Same pattern as PlayerPrefsSaver: fall back to empty data if the content cannot be read.
        try { return DataSaverData.Deserialize(File.ReadAllText(FilePath)); }
        catch { return new DataSaverData(); }
    }

    protected override void SaveData(DataSaverData data)
    {
        File.WriteAllText(FilePath, data.Serialize());
    }

    protected override void ClearData()
    {
        if (File.Exists(FilePath))
            File.Delete(FilePath);
    }
}
```

Create the asset from *Services/DataSaving/JSON File*, put it in the `ServiceInstaller` in place of `PlayerPrefsSaver`, and the static `DataSaver.SetValue` / `GetValue` calls keep working unchanged. To do asynchronous preparation, override `Init()`. It returns `System.Threading.Tasks.Task` on most platforms and `Cysharp.Threading.Tasks.UniTask` on WebGL, so wrap the override in `#if UNITY_WEBGL` if you target both.

---

## 7. Common pitfalls (current code)

**Initialization**

- **`ServiceInitializer` waits for every service.** `AreServicesInitialized` / `ServicesInitialized` never fire while any listed service stays uninitialized, for example:
  - an IAP that failed all retries (offline)
  - `ApplovinAds` without `APPLOVIN` (it reports init failure)
  - `UnityIAP` / `UnityAnalytics` / `SamsungIAP` / `YandexDataSaver` stubs whose required package or define is missing (they throw `NotImplementedException`, which is logged)

  Only list services that can actually initialize on that platform.
- **`ServicesInitialized` is not replayed.** Check `AreServicesInitialized` before subscribing (see section 2). On dispose, the event's subscribers are cleared.
- **Calling facades too early throws.** `IAP.Purchase`, `IAP.RestorePurchase`, `DataSaver.SetValue/GetValue…` and `IAPProductBase.GetPrice/IsOwned` throw if the service is missing or not yet initialized. Use `ExecuteOnInit` / `WaitForInitialization`. The error texts mention an "Init scene" or "prefab", but the services are ScriptableObject assets in the `ServiceInstaller`.
- **`IAP.IsPremiumPurchased()` returns false until IAP is initialized.**
- **Only one IAP and one DataSaver.** A second `InitializeService()` on another `IAP` or `DataSaver` asset throws "Trying to initialize second instance". `ADS` and `Analytics` silently use the last one initialized.
- **`ServiceInstaller` missing.** If `USE_EXTENJECT` is not defined, *Installers/Service* does not exist and only a compiler warning is shown.
- **Play Mode without domain reload** **(assumed)**: static state (`IAP.Instance`, `DataSaver` instance, events) is reset only in `DisposeService()`, and `ServiceInitializer.Dispose()` disposes only services that finished initializing. A service that never initialized can keep its static instance into the next Play session and then throw "second instance".

**Purchasing**

- **`UnityIAP` with empty Products and Premium Products** throws "No products defined!" inside an `async void`. The retry loop then waits forever, and IAP never initializes.
- **Purchase callbacks are a single slot.** `onComplete` / `onFail` passed to `IAP.Purchase` are stored statically and replaced by the next `Purchase` call. Do not start two purchases at once. They are not cleared after use, so a later store-driven purchase event can invoke them again **(assumed)**.
- **Consumables are never "owned"** in `UnityIAP` (`IsProductOwned` returns false). Handle them with `IAPConsumable.Consumed` or `IAP.ProductPurchased`.
- **Editor purchases.** `UnityIAP` (5.x path) shows a "Purchase confirm" dialog and then sets **Is Debug Premium** on the asset, so the Editor may report premium afterwards. `SamsungIAP` in the Editor shows a dialog and then still continues into the real payment call. `WinStoreIAP` simulates initialization and purchase with dialogs.
- **Restore is not implemented everywhere.** `WinStoreIAP.RestorePurchases()` only logs a warning, `SamsungIAP.RestorePurchases()` is empty, and `FreePurchaseIAP` does nothing.
- **`SimpleIAP` with `SIS_IAP` defined** overrides a `HasFreeTrial` method that `IAP` does not declare, so it most likely fails to compile **(assumed)**.
- **`IAP.ProductPurchaseFailed`** is not cleared in `DisposeService()` (the other static events are), so unsubscribe from it yourself.
- **Per-platform store ids of one character are ignored.** `GetId()` uses an override only when it is longer than one character.

**Ads and analytics**

- **Automatic paywall without a registered default paywall** throws a `NullReferenceException`, because the fallback `_defaultPaywall` is not null-checked.
- `ADS.ShowRewarded` / `ShowAppOpen` callbacks are also single-slot, so a second call before the first finishes replaces them.
- **Use `AnalyticsEvent.Send()`, not `Analytics.CallEvent(evt)` directly.** `Parameters` is filled only by `Send()`, and `UnityAnalytics` iterates it.
- **Analytics parameters are global static fields.** Every event bound to the same collection type shares the values. A `null` parameter value (for example an unset `static string`) throws inside `Send()` when the values are cached. `BindTo<T>()` is not serialized, so call it at runtime.
- `Analytics.CallEvent` before the analytics service is initialized drops the event (with a warning, Editor only).

**Save data**

- **Do not compare with `== null`.** `SerializedValueBase` defines `==` against `string`, so `DataSaver.GetValue(key) == null` binds to the string operator and is always false **(assumed from C# overload rules)**. Use `is null`.
- **Wrong cast = default value.** `(int)` on a stored `SerializedFloat` returns 0, and so does a missing key.
- **Enum keys are stored by the enum's short type name plus the value name.** Renaming an enum or a value loses data, and two enums with the same name in different namespaces collide.
- **`SerializedValueBase.GetHashCode()` throws `NotImplementedException`**, so do not put values in a `HashSet` or use them as dictionary keys.
- **`SerializedFloat` uses the current culture** to format and parse **(assumed risk)**. A save written with a comma decimal separator may not load under another culture.
- **`PlayerPrefsEncrypted`** derives its key and IV from `Application.identifier`. Treat it as obfuscation, not security. Both PlayerPrefs savers use the key `StoredData`, and the encrypted saver falls back to reading unencrypted data.
- Neither PlayerPrefs saver calls `PlayerPrefs.Save()`. Unity writes PlayerPrefs on quit **(assumed)**, so a crash can lose recent writes.

**Utilities and platforms**

- **Unsupported build targets** (for example Linux or consoles) fail to compile on `#error Unexpected platform!` in `PlatformDependentReference<T>`.
- **`PlatformUtility.CurrentPlatform` is `None`** on unsupported targets. `IsForCurrentPlatform` then matches only `ALL` (it used to return true for every mask, `None` included, through `HasFlag(None)`). WebGL builds report `WebDesktop` (or a YouTube flag with `YOUTUBE_BUILD`), and `WebMobile` is never set.
- **`MinMaxInt.Random()` excludes `Max`** (it uses `Random.Range(int, int)`), although the docs call the range inclusive.
- **`SingletonBehaviour<T>` / `SingletonNetworkBehaviour<T>`**: a duplicate's `OnDestroy` now clears `Instance` only if it still refers to that object, so the original keeps its static reference. This fix is in the source but not yet committed.
- **`LinkInstaller.GetLink`** returns `""` until the installer's `InstallBindings()` has run.
- **`IView.IsObjectAlive` is a `protected` interface member.** Implement it explicitly: `bool IView.IsObjectAlive => this;`.

---

## 8. Working with other `com.fixer33.*` packages

| Package | Git URL | Relationship |
|---|---|---|
| `com.fixer33.extenject-fork` | `https://github.com/Fixer33/ZenjectPackage.git` | Required. It provides Zenject (`ScriptableObjectInstaller`, `IInitializable`, injection ids) and enables `USE_EXTENJECT`. |
| `com.fixer33.package-installer` | Install by its own Git URL | Recommended way to install this package together with its dependencies (section 1). |
| `com.fixer33.ui-core` | `https://github.com/Fixer33/UI-Core.git` | Depends on Core. Its views implement the `UI.IView` contract from this package, and its buttons and selectable elements react to `IAP.Initialized` / `IAP.PremiumPurchased`. Use ui-core views as `IAdPaywall` paywalls for `AutomaticAdTrackingService` **(assumed)**. |
| `com.fixer33.item-combining` | `https://github.com/Fixer33/ItemCombiningPackage.git` | Depends on Core and uses `Core.Utilities.TypeReference<T>` (and its drawer) for type selection. |

Third-party, also offered by the installer: UniTask (`https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`), needed in practice (section 1.1).

---

## 9. Remaining open questions

These questions from `Open Questions.md` are still open and affect usage:

1. **`USE_EXTENJECT` version expression.** `package.json` declares `com.fixer33.extenject-fork` 1.0.0, but the asmdef defines `USE_EXTENJECT` only for ≥ 6.0.2. The symbol is meant to be set automatically, which works only if the fork resolved from Git carries a version ≥ 6.0.2 **(assumed)**.
2. **UniTask** is used without a guard but is not an installer dependency of Core. Install it manually.
3. Whether the leftover `#if USE_EXTENJECT` guards and the `#warning` in `ServiceInstaller` stay.
5. Whether `com.unity.test-framework` should remain a declared dependency.
7. `SimpleIAP` with `SIS_IAP` (`HasFreeTrial` override): abandoned or to be fixed.
9. `SamsungIAP` in the Editor continues into the real payment after the dialog.
11. `SamsungIAP.RestorePurchases()` is empty.
12. Samsung SDK version: the changelog says 6.3.2, but the sample ships 6.3.0.
13. Steps for using the *Samsung IAP* sample files (manifest merge, proguard, `SAMSUNG_BUILD`) are not documented.
14. `UnityIAP` **Subscription Store Sync Time**: is the intended minimum 10 or 30?
15. Editor purchases set **Is Debug Premium** on the asset, and the change may persist.
16. `IAP.ProductPurchaseFailed` is not cleared on dispose.
17. Is it acceptable that `ServiceInitializer` waits forever for a service that never initializes?
19. Does the *UnityIAP Validation* sample also apply to Unity IAP 5.x? (`ValidationMethod` is called on the 5.x path too.)
20. `ApplovinAds` interstitial dispose/destroy handling.
21. `UnityAnalytics` menu path under *Services/Ads/*.
23. Automatic paywall fallback without a null check.
24. Culture-dependent `SerializedFloat` serialization.
25. `SerializedValueBase.GetHashCode()` throws.
26. How to create and use `YandexDataSaver` (no menu entry; WebGL only?).
27. `PlayerPrefsEncrypted` key/IV: obfuscation only?
29. `MinMaxInt.Random()`: should `Max` be inclusive?
30. Unsupported platforms and `PlatformSpecification.WebMobile`.
31. `LinkInstaller.GetLinks()`: planned extension point or leftover?
32. / 34. Namespace and stability of the `UI.IView` / `UI.IViewData` contract.
33. Which versions were actually released (changelog stops at 2.2.1).
