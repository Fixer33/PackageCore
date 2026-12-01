## [4.0.2] - 2026-12-02

### Fixed
- `PlatformSimulation` ran in asset import worker processes and refreshed the main window title there, which left one blank white window per import worker next to the Editor. It now does nothing in import workers.

## [4.0.1] - 2026-12-01

### Fixed
- `AddressablesBuildSetup` ran after Addressables had already decided whether to build content with the player (Addressables does it in `BuildPlayerProcessor.PrepareForBuild`). It is now a `BuildPlayerProcessor` (order -30), so "Build with Player" is set in time.
- `SharedContentGrouper.Regroup` removed every `share-` label from the Addressables label table, including labels that entries of other groups use. Addressables then ignores those labels, so groups packed by label built as one bundle each (everything downloaded together). It now removes only labels no entry outside its own group uses.

## [4.0.0] - 2026-11-30

Game states foundation (see the Game States design in the CustomPackages project, `Assets/DOCUMENTATION/Game States/Design.md`).

### Added
- Game states (`Core.States`): `GameStateDefinition` and `GameStatesConfig` ScriptableObjects (menu *Game States/State*, *Game States/Config*), `IGameStateMachine` / `GameStateMachine` (flat, one active state, queued `GoTo` by id or definition with payload and cancellation, `TransitionStarted`, `StateChanged`, `TransitionFailed`), a Zenject child container per state, `GameStatesInstaller` (menu *Installers/Game States*).
- State scenes with source `Addressable`, `BuildSettings` or `Network`; `SceneContext.ParentContainers` is set to the state container before each load. `IStateSceneLoader` lets other packages load more kinds of scenes (the Netcode adapter will load `Network` scenes).
- Extension modules: `[SerializeReference]` `GameStateModule` lists on definitions and `GameStatesConfigModule` lists on the config, with an "Add module" inspector. ui-core adds views this way.
- `IStateTransitionPresenter` (transition and entry views, implemented by ui-core), `IAsyncInitializable` (payload + cancellation), `IStatePayload<T>`, `GameStateContext`.
- `Core.Content.ContentScope` (ported from HellTower): owns Addressables handles and releases them on dispose; failed, cancelled and late loads are released; Addressable scene loading; `Release(asset)`; `DescribeActive()`. `IContentBackend` for tests.
- `Core.Layout.ScreenLayoutService` / `ScreenLayout`: orientation, aspect, short-side ratio, safe area, platform. Event-driven (hidden root canvas, debounced to the end of the frame); no per-frame polling.
- View contracts: `UI.IBindableView`, `UI.IBindableView<TData>`, `UI.ICapturableViewState`.
- `[SingleInstanceAsset]` attribute and `ISingleInstanceAsset`; `ServiceScriptableObject`, `DataSaver`, `GameStateDefinition` and `GameStatesConfig` are marked.
- `TypeReference<T>.IsSet` and a constructor taking a `Type`.
- EditMode tests for the state machine and `ContentScope`.
- `IGameStateMachine.GoToExternallyLoaded(state, payload, ct)`: enters a state whose first scene someone else is already loading in Single mode (a network client following the host). The old state's scenes are left to that load (not unloaded, no `Resources.UnloadUnusedAssets()`); `StateTransition.ScenesLoadedExternally` is true.
- Multiplayer: optional assembly `Fixer33.Core.Netcode` (`Runtime/Netcode`), compiled when Netcode for GameObjects 2.1.1+ is installed (asmdef `versionDefines` → `FIXER33_NETCODE`). `NetcodeStateAdapter` loads `Network` state scenes through `NetworkManager.SceneManager` on the host and waits for every client (configurable timeout; late clients reported through `ClientsTimedOut`); on clients it holds the host's scene before it activates, enters the matching state with `GoToExternallyLoaded` and lets the scene wake up with the state container as parent; when the session ends it goes to the configured offline state with a `NetworkSessionEnded` payload (reason, server message, was host). The scene → state map comes from the state definitions. Payloads are not synced (`FollowPayload` gives clients a local one). Bound by the config module `NetcodeStatesModule` or `NetcodeStateAdapter.Bind(container, settings)`; settings in `NetworkStateSettings` (offline state, client load timeout, activation hold timeout).
- `Core.States.Networking.NetworkStateAdapter`: the library-independent part of the adapter (in the main assembly, tested with a fake session).
- EditMode tests for the adapter: scene → state map, host loads and timeouts, client follow with held activation, additive scenes, hold timeout, failed follow, session end routing.
- Build content check (Editor): before every player build, and from *Tools > Fixer33 > Content > Check bundle content*, `BundleContentCheck` finds every asset that the player build (enabled scenes, Resources, preloaded assets) and the Addressables bundles would each copy, from asset dependencies, without a content build. A `[SingleInstanceAsset]` asset (or a subclass, or an `ISingleInstanceAsset`) reachable from the player and a bundle, or from two bundles, is an error that fails the build (`BuildFailedException`); other duplicated assets are one warning listing them. Ported from HellTower, with the attribute instead of its game-data check.
- `AddressablesBuildSetup` (Editor): every player build sets the project's Addressables setting "Build Addressables on Player Build" to "Build with Player", so it no longer follows a per-machine editor preference.
- `SharedContentGrouper` (Editor, *Tools > Fixer33 > Content > Regroup shared content*): puts every asset that two or more bundles would copy into the group "Shared Content", labeled by the set of bundles using it (packs by label), skipping Resources, Editor folders, scripts, scenes, lighting data and files with editor-only objects. Generic version of HellTower's grouper.
- `BuildPlatformMapping` (Editor): build target (plus `SAMSUNG_BUILD` for Android) to `PlatformSpecification`, the same mapping as `PlatformUtility`. Used by ui-core's variant filter.
- EditMode tests for the check, the grouper, the build setup and the platform mapping.
- Editor window *Window > Fixer33 > Game States Graph*: a read-only graph of a `GameStatesConfig` built on `UnityEditor.Experimental.GraphView` (Unity 6.3) behind a small surface interface, so it can move to Graph Toolkit on 6.6+. One node per state (id, scenes and their source, installers, modules with view counts and policies, entry view, initial marker), an "Any state" node, a "Global" node (global views, config modules such as the Netcode adapter), one edge per declared transition labeled with its transition view or "default". Highlights unreachable states, transitions to missing or out-of-list states, duplicate ids and network states without a Network scene, and lists the problems in a side panel (reusing `Editor_CollectProblems`). Click selects and pings the asset, double-click opens it in a Properties window; layered auto layout; refreshes when the assets change. In Play Mode it highlights the current state and the transition in progress, numbers the last transitions on their edges, lists them with timestamps and shows `ContentScope` held counts. Styled with the redesign tokens (`GameStatesGraph.uss`).
- `GameStateMachine.Running` (machines that exist and are not disposed) and the static event `GameStateMachine.Created`: a hook for tools that watch the running machine (the graph window uses it to record transitions from the first one).
- EditMode tests for the graph model: nodes and edges, any-state edges, unreachable states, missing targets, duplicate ids, network states without a Network scene, layout, and the machine registry.
- YouTube Playables platforms (ported from HellTower): `PlatformSpecification.YouTubeMobile` (256), `YouTubeDesktop` (512) and `YouTube` (both); existing values are unchanged and `ALL` already includes them. With the `YOUTUBE_BUILD` define on WebGL, `PlatformUtility.CurrentPlatform` is decided once at startup (before the splash screen) by `YouTubeFormFactor.Detector` (`IFormFactorDetector`; default `BrowserFormFactorDetector` through `Runtime/Plugins/WebGL/CoreFormFactor.jslib`: user-agent client hints, pointer/hover media queries, touch points; no Page Visibility or language APIs). `PlatformUtility.ResolveYouTubeFormFactor()`, `IsYouTube`, `GetCompileTimePlatform()`, `Matches(mask, platform)`, and editor-only `EditorSetPlatform(platform)` with the `CurrentPlatformChanged` event.
- `PlatformDependentReference<T>`: `YouTube` value, `SplitYouTube` + `YouTubeDesktop` for a separate desktop value, and `Get(PlatformSpecification)`. `Get()` now follows `PlatformUtility.CurrentPlatform` (so the editor simulation and the YouTube form factor apply) and falls back to the compile-time platform when it is `None`.
- `BuildPlatformMapping`: `YOUTUBE_BUILD` on WebGL maps to `PlatformSpecification.YouTube` (both form factors, as `SAMSUNG_BUILD` maps Android to Samsung), `YouTubeDefine`, `HasYouTubeDefine`, `ForTarget(target, samsung, youTube)` and `ForTarget(target, defines)`. The existing `ForTarget(target, samsung)` is unchanged.
- Editor platform switch `PlatformSimulation` (ported from HellTower): the editor's `CurrentPlatform` follows the active build target through `BuildPlatformMapping`; *Tools > Platform Simulation > Simulate YouTube* runs any target as YouTube. Whenever it runs as YouTube the Game view picks the form factor when Play Mode starts (landscape or square → desktop, portrait → mobile), fixed for the session; shown in the main window title.
- EditMode tests for the platform flags, matching, YouTube detection, `PlatformDependentReference`, the editor simulation rule, the YouTube mapping, and `DataSaverData` loading.

### Changed (breaking)
- Addressables (`com.unity.addressables`) and UniTask (`com.cysharp.unitask`, by git URL) are required on all platforms. The `UnifiedTask` aliasing is gone: `DataSaver.Init()` and `DataSaver.WaitForInitialization()` return `UniTask` on every platform, so `Init` overrides must return `UniTask`.
- Extenject is required: `ServiceInstaller` and `ServiceInitializer` no longer depend on `USE_EXTENJECT` (the define is still set for other code).

### Changed
- `PlatformUtility.IsForCurrentPlatform`: a `None` mask never matches, and an unknown current platform (`None`) matches only `ALL`. It used `HasFlag(CurrentPlatform)`, which was true for every mask when the platform was `None`, so for example an `AutomaticAdRequest` or `CallAdOnShowStart` set to `None` ("never") fired on unknown platforms. Masks with real platforms behave as before.
- `ServiceInitializer` doesn't initialize Unity Services on WebGL with `YOUTUBE_BUILD` (Playables forbid external calls; Unity Services also starts Unity IAP). From HellTower.

### Fixed
- `PlatformUtility.CurrentPlatform` is `WebDesktop` in the editor when WebGL is the active platform (was `None`).
- `DataSaverData.Deserialize` (from HellTower): a record whose type no longer exists was kept as a null entry (`obj != null` bound to `SerializedValueBase`'s `!=` overload for strings and was always true), so the next `Serialize()` threw and saving stopped. Unknown types and types that aren't `SerializedValueBase` are now dropped, and JSON without a `Data` array (`{}`) loads as empty data.

## [3.1.0] - 2026-11-28

### Added
- `Core.Services.Ads.AutomaticAdRequest` (moved back from platform-services, same namespace): UI code can request automatic ads without an ads SDK. Requests go to the handler set with `AutomaticAdRequest.SetRegistrationHandler`; without one they do nothing.
- `Core.Services.Monetization.PremiumStatus`: `IsReady`, `IsOwned`, `Changed`, set by a purchasing service through `SetSource` / `NotifyChanged`. Without a source, premium is not owned.
- EditMode tests for both.

## [3.0.0] - 2026-11-28

### Changed (breaking)
- Purchasing (`Core.Services.Purchasing`, incl. Windows Store, Samsung, SimpleIAP), ads (`Core.Services.Ads`), analytics (`Core.Services.Analytics`), `YandexDataSaver`, `UWPFullscreenServices`, `SimpleIAPEditor`, their tests and both IAP samples moved to the new package `com.fixer33.platform-services`. Namespaces and script GUIDs are unchanged: projects that use them add that package (and add `com.fixer33.platform-services` to their own asmdef references if those used the types through core).
- The runtime asmdef no longer references Unity Purchasing or Unity Analytics and no longer defines `USE_UNITY_IAP`, `USE_UNITY_IAP_NEW`, `USE_UNITY_ANALYTICS`.

### Kept in core
- Service framework (`IService`, `ServiceScriptableObject`, `ServiceInstaller`, `ServiceInitializer` incl. Unity Services initialization), data saving, links, UI contract, utilities, security.

## [2.2.6] - 2026-11-20

### Added
- `IAPSubscription.GetPricePerMonth()` with a per-month divider for subscription prices
- Consumable products can override `OnConsume()` to run logic when consumed
- Non-consumable ownership is synced from store receipts in Unity IAP
- Samsung IAP acknowledges non-consumables and consumes consumables before reporting a purchase
- Package documentation in `Documentation/` (linked from README)

### Changed
- `IAPConsumable.Consume()` is now internal
- `IsPremiumPurchased()` returns false until IAP is initialized instead of validating
- Unity IAP initializes after purchases are fetched and starts store sync from there
- Singleton only clears `Instance` when it is the object being destroyed
- Removed the fixed label width from MinMax and MinMaxInt drawers

### Fixed
- Samsung IAP purchase failures now reset the pending purchase item
- Singleton destroy no longer clears another instance's reference
- MinMax and MinMaxInt drawers layout and `OnGUI` fallback

## [2.2.1] - 2026-04-30

### Added
- Added month price division for Subscriptions

## [2.2.1] - 2026-04-30

### Updated
- Samsung IAP to version 6.3.2

## [2.2.0] - 2026-04-10

### Added
- Setting unity services environment name (optional)
- Added Microsoft Store IAP
- Added UWP fullscreen services

### Changed
- Unity IAP attempted to fix premium reset after few days owning IAP

## [2.1.1] - 2026-03-25

### Changed
- IAP reinitialization is now done in the async loop instead of callbacks. And now is limited to retries

## [2.1.0] - 2026-03-24

### Added
- `MinMax` and `MinMaxInt` utility structs with Random and Clamp helpers.
- `DebugIAP` implementation for simulating in-app purchases in editor/testing.

### Fixed
- IAP crashes on MAC and iOS


## [2.0.0] - 2025-10-06

### Changed
- Updated Unity IAP module to support new 5.0.1 version

### Fixed
- Tag drawer lags


## [1.0.1] - 2025-03-10

### Changed
- IViewData value get

### Fixed
- Scriptable services default names
- Service installer not running correctly
- Player prefs encrypted key errors
- Service initializer Unity services using into directive


## [1.0.0] - 2025-02-24

### Added
- Created first version of package