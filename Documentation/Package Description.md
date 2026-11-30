# com.fixer33.core — Package Description

> **4.0.0:** adds game states, content scopes, screen layout and view-rebuild contracts (section 2.8). Addressables and UniTask are required.
>
> **3.0.0:** purchasing, ads, analytics, the Windows Store layer, `YandexDataSaver`, `UWPFullscreenServices` and the IAP samples moved to `com.fixer33.platform-services` (same namespaces and GUIDs). Mentions of them below describe that package now.


| | |
|---|---|
| Package name | `com.fixer33.core` |
| Display name | Core |
| Version | 4.0.0 (`package.json`) |
| Minimum Unity | 6000.0 |
| Author | Fixer33 |
| License | MIT (`LICENSE.md`) |
| Git URL | `https://github.com/Fixer33/PackageCore.git` |

Anything marked **(assumed)** was inferred rather than read directly from the package files. Unclear points are listed in `Open Questions.md` next to this file.

## 1. Purpose and users

`package.json` describes it as "Core package for other packages" and the README as "abstractions and base classes for other packages". In practice it has two roles:

1. **Shared contracts for other `com.fixer33.*` packages**, most visibly the UI view contract `IView` / `IViewData` (namespace `UI`), which UI packages build on **(assumed)**.
2. **A ready-made "game services" layer for mobile, desktop and web games**: in-app purchases, ads, analytics and local save data, each exposed as a ScriptableObject service with a static facade, plus small utilities (platform-dependent values, singletons, ranges, tags, type references).

Users are Unity developers (the author's own personal and work projects) who install the package by Git URL and wire the services through Extenject (Zenject).

## 2. Architecture

### 2.1 Assemblies

| Asmdef | Root namespace | Platforms | Notes |
|---|---|---|---|
| `Runtime/com.fixer33.core.asmdef` | `Core` | all | `autoReferenced: true`, `overrideReferences: true` with precompiled `Zenject-usage.dll`. References `Unity.Services.Core`, `Unity.Purchasing`, `UnityEngine.Purchasing`, `UnityEngine.Purchasing.Stores`, `Unity.Services.Analytics`, `Zenject`, `UniTask`, `Unity.Netcode.Runtime`. |
| `Editor/com.fixer33.core.Editor.asmdef` | `Core.Editor` | Editor | References `com.fixer33.core`, `UnityEditor.UI`. Property drawers and one custom inspector. |
| `Tests/Editor/com.fixer33.core.Editor.Tests.asmdef` | `Core.Editor.Tests` | Editor | `defineConstraints: UNITY_INCLUDE_TESTS`, NUnit, not auto-referenced. |

Code lives in these namespaces: `Core`, `Core.Installers`, `Core.Security`, `Core.Utilities`, `Core.Services`, `Core.Services.Ads`, `Core.Services.Analytics(.Base/.Concrete)`, `Core.Services.DataSaving(.Concrete, .Concrete.PP, .Concrete.SecurePP, .SerializedValueTypes)`, `Core.Services.Purchasing(.Products, .Samsung)`, `UI` (view contract), and the bundled third-party `CI.WSANative.*` (see 2.6).

### 2.2 Service framework (`Core.Services`)

- `IService` — `IsServiceInitialized`, `InitializeService()`, `DisposeService()`.
- `ServiceScriptableObject` — abstract `ScriptableObject` implementing `IService`. Every service in the package (IAP, ADS, Analytics, DataSaver, AutomaticAdTrackingService, UWPFullscreenServices) derives from it, so services are configured as assets.
- `ServiceInstaller` (only when `USE_EXTENJECT` is defined) — `ScriptableObjectInstaller`, asset menu *Installers/Service*. Holds a `PlatformDependentReference<ServiceScriptableObject[]>` (a separate service list per platform) and an optional `PlatformDependentReference<string>` Unity Services environment name. Binds `ServiceInitializer` as a single instance. If `USE_EXTENJECT` is missing, the file emits a compiler `#warning` asking to import the Extenject fork.
- `ServiceInitializer` (only with `USE_EXTENJECT`) — Zenject `IInitializable`/`IDisposable`. On `Initialize()`: if `USE_UNITY_SERVICES`, calls `UnityServices.InitializeAsync` (with the environment name if set); then calls `InitializeService()` on every service (errors are logged, not thrown), polls every 100 ms until all report `IsServiceInitialized`, then sets static `AreServicesInitialized` and raises static event `ServicesInitialized`. `Dispose()` disposes initialized services.

Typical flow **(assumed from code)**: a Zenject `ProjectContext` lists the `ServiceInstaller` asset; game code then talks to the static facades below.

Important consequence: `ServiceInitializer` waits for **all** services, so a service that never initializes (for example an IAP that keeps failing) blocks `AreServicesInitialized` forever.

### 2.3–2.6 Purchasing, ads, analytics, Windows Store layer

> Moved to `com.fixer33.platform-services` in core 3.0.0 (same namespaces). See that package's documentation.

Data saving (`Core.Services.DataSaving`: `DataSaver`, PlayerPrefs and encrypted PlayerPrefs savers) stays in core; only `YandexDataSaver` moved.

### 2.7 Other runtime pieces

- **UI contract (namespace `UI`)**: `IView` (`VisibilityChanged` event with `ViewVisibilityArgs`, `IsInHierarchy`, `GameObject`, `Show`, `Hide`, `ShowInstant`, `HideInstant`, `IsVisible`, static `IsAlive`), extension `IScreenViewExtensions.IsAlive()`, and `IViewData` with default `Get<T>()` cast helper. No implementation is in this package.
- **Links (`Core.Installers.LinkInstaller`)** — `ScriptableObjectInstaller` (menu *Installers/Link*) binding per-platform privacy policy, terms of use and store link strings with Zenject ids of enum `Core.LinkId`, and exposing static `LinkInstaller.GetLink(LinkId)`.
- **`UWPFullscreenServices`** (menu *Services/UWP Fullscreen*) — after a delay, switches a UWP build to full-screen window mode.
- **Utilities (`Core.Utilities`)**:
  - `PlatformDependentReference<T>` — serializable struct with one value per platform (Android, Samsung, Mac, IOS, Windows, UWP, Web); `Get()` picks by compile-time platform defines (`SAMSUNG_BUILD` selects Samsung on Android). Unsupported targets hit `#error Unexpected platform!`.
  - `PlatformSpecification` (flags enum), `PlatformUtility.CurrentPlatform` / `IsForCurrentPlatform`, `PlatformSpecificObject` (MonoBehaviour that destroys or disables its GameObject on non-matching platforms).
  - `Singleton<T>` (plain class), `SingletonBehaviour<T>` (MonoBehaviour), `SingletonNetworkBehaviour<T>` (only with `NETCODE_FOR_GAMEOBJECTS`).
  - `MinMax` / `MinMaxInt` — serializable ranges with `Validate()`, `Random()`, `Clamp()`.
  - `Tag` — serializable tag name, implicit conversion to `string`.
  - `TypeReference<T>` — serializable type name resolved by reflection through `Get()`.

### 2.8 Game states, content and layout (4.0.0)

Design: `Assets/DOCUMENTATION/Game States/Design.md` in the CustomPackages project.

- **`Core.States`**: `GameStateDefinition` (id, `ScriptableObjectInstaller`s / `MonoInstaller` prefabs, `StateScene`s with source `Addressable` / `BuildSettings` / `Network`, entry view `TypeReference<IView>`, `GameStateTransition`s with an optional transition view, `[SerializeReference]` `GameStateModule`s) and `GameStatesConfig` (states, initial state, default transition view, "from any state" transitions, `UnloadUnusedAssetsMode`, `[SerializeReference]` `GameStatesConfigModule`s). `GameStatesInstaller` binds the config, `GameStateMachine` (non-lazy), the global `ContentScope` and `ScreenLayoutService` into the ProjectContext.
- **`GameStateMachine`** (`IGameStateMachine`): flat, one active state; queued `GoTo(id | definition, payload, ct)` returning `UniTask<StateTransitionResult>`; events `TransitionStarted`, `StateChanged`, `TransitionFailed`. Each state gets a child `DiContainer` of the global one (with `GameStateContext`, its `ContentScope` and `IStatePayload<T>` bound), a hidden root object (`DefaultParent`, `GameStateKernel` for ticking), and its scenes loaded with `SceneContext.ParentContainers` set to the state container. Waits for `ServiceInitializer.ServicesInitialized` before entering the initial state. Undeclared transitions log an error in the editor and development builds only.
- **Extension points used by other packages**: `GameStateModule` / `GameStatesConfigModule` (ui-core's views), `IStateTransitionPresenter` (ui-core's transition and entry views), `IStateSceneLoader` + `ILoadedStateScene` (the Netcode adapter's `Network` scenes), `IContentBackend` (tests).
- **`Core.Content.ContentScope`**: owns Addressables handles (assets and scenes) for one owner and releases them on `Dispose`; failed, cancelled and late loads are released; `Release(asset)`, `UnloadSceneAsync`, `Active`, `DescribeActive()`. `AddressablesContentBackend` is the default backend. Ported from HellTower.
- **`Core.Layout`**: `ScreenLayout` (size, safe area, platform; derived orientation, aspect, short-side ratio) and `ScreenLayoutService` (`IScreenLayoutService.LayoutChanged`), driven by `OnRectTransformDimensionsChange` on a hidden root canvas and debounced to the end of the frame.
- **View contracts (namespace `UI`)**: `IBindableView` / `IBindableView<TData>` and `ICapturableViewState`, so views can be rebuilt without losing state. `IView` itself is unchanged.
- **`[SingleInstanceAsset]` / `ISingleInstanceAsset` (namespace `Core`)**: marks ScriptableObject types that must exist once at runtime. `ServiceScriptableObject` (so every service, `DataSaver` included), `GameStateDefinition` and `GameStatesConfig` are marked.

## 3. Public API summary

| Area | Entry points |
|---|---|
| Game states | `IGameStateMachine.GoTo/Current/StateChanged/TransitionFailed`, `GameStateDefinition`, `GameStatesConfig`, `GameStatesInstaller`, `GameStateContext`, `IAsyncInitializable`, `IStatePayload<T>`, `GameStateModule`, `GameStatesConfigModule`, `IStateTransitionPresenter`, `IStateSceneLoader` |
| Content | `ContentScope.LoadAsync/LoadSceneAsync/UnloadSceneAsync/Release/DescribeActive`, `ContentLoadException`, `IContentBackend` |
| Layout | `IScreenLayoutService.Current/LayoutChanged/Refresh`, `ScreenLayout` |
| Services | `IService`, `ServiceScriptableObject`, `ServiceInstaller`, `ServiceInitializer.AreServicesInitialized` / `ServicesInitialized` |
| IAP | `IAP.Purchase`, `IAP.IsPremiumPurchased`, `IAP.RestorePurchase`, `IAP.WaitForInitialization`, `IAP.ExecuteOnInit`, `IAP.Instance`, events; `IAPProductBase.GetPrice/IsOwned`, `IAPSubscription.GetPricePerMonth`, `IAPConsumable.Consumed`; `UnityIAP.ValidationMethod` |
| Ads | `ADS.ShowInterstitial/ShowRewarded/ShowAppOpen/SetBannerVisibility/ExecuteOnInit`; `AutomaticAdRequest.Invoke`, `AutomaticAdTrackingService.RegisterPaywall` |
| Analytics | `Analytics.CallEvent`, `AnalyticsEvent.BindTo<T>/Send` |
| Data | `DataSaver.SetValue/GetValue/SetValueCustomKey/GetValueCustomKey/WaitForInitialization/ExecuteOnInit`, `SerializedValueBase` conversions |
| Links | `LinkInstaller.GetLink(LinkId)` or Zenject injection `[Inject(Id = LinkId.PrivacyPolicy)] string` |
| UI contract | `IView`, `IViewData`, `ViewVisibilityArgs`, `IBindableView(<TData>)`, `ICapturableViewState` |
| Utilities | `PlatformDependentReference<T>`, `PlatformUtility`, `PlatformSpecificObject`, `Singleton*`, `MinMax(Int)`, `Tag`, `TypeReference<T>`, `StringEncryptor` |

**Extension points**: subclass `IAP`, `ADS`, `Analytics`, `DataSaver`, `ServiceScriptableObject`, `IAPConsumable` (`OnConsume`), `AnalyticsEventParameterCollectionBase`; implement `IDataSaveKey`, `IAdPaywall`, `IView`, `IViewData`; set `UnityIAP.ValidationMethod`.

## 4. Dependencies

**Declared in `package.json`**

- `com.unity.test-framework` 1.4.6
- `com.unity.addressables` 2.8.1 (required since 4.0.0)
- `com.unity.modules.ui` 1.0.0 (the layout detector's canvas)
- `com.fixer33.extenject-fork` 1.0.0 (Extenject/Zenject fork by the same author, `https://github.com/Fixer33/ZenjectPackage.git`)
- `com.cysharp.unitask` 2.5.10 (required on all platforms since 4.0.0)

The two git packages are not on the Unity registry: `package.json` names them, but the project must have them installed by git URL (the Package Installer's `packages-list.json` lists both as dependencies of Core).

**Required vs optional — source of truth.** Whether a package is required is defined by the installer list `packages-list.json` in `com.fixer33.package-installer` (confirmed). Since 4.0.0 that list gives `com.fixer33.core` two dependencies: `com.fixer33.extenject-fork` and `com.cysharp.unitask`. Everything else below is optional by that definition.

**Required**

- **Extenject (`com.fixer33.extenject-fork`)**. `ServiceInstaller` and `ServiceInitializer` no longer have `#if USE_EXTENJECT` guards (4.0.0); the game states use Zenject throughout.
- **UniTask** (`com.cysharp.unitask`, `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`), on all platforms. The old `UnifiedTask` alias (UniTask on WebGL, `Task` elsewhere) is gone.
- **Addressables** (`com.unity.addressables`), from the Unity registry.

**Optional (switched by `versionDefines` in the runtime asmdef)**

| Package | Version expression | Define | Enables |
|---|---|---|---|
| `com.unity.services.core` | ≥ 1.13.0 | `USE_UNITY_SERVICES` | Unity Services init in `ServiceInitializer` |
| `com.unity.purchasing` | ≥ 4.12.2 | `USE_UNITY_IAP` | `UnityIAP` |
| `com.unity.purchasing` | ≥ 5.0.1 | `USE_UNITY_IAP_NEW` | new `StoreController` code path |
| `com.unity.services.analytics` | ≥ 6.0.2 | `USE_UNITY_ANALYTICS` | `UnityAnalytics` |
| `com.fixer33.extenject-fork` | ≥ 6.0.2 | `USE_EXTENJECT` | still defined for other code; core no longer depends on it |
| `com.unity.netcode.gameobjects` | ≥ 2.7.0 | `NETCODE_FOR_GAMEOBJECTS` | `SingletonNetworkBehaviour<T>` |

**Manual scripting defines** (set by the consumer in Player Settings): `APPLOVIN` (AppLovin MAX SDK), `SAMSUNG_BUILD` (Samsung IAP; also switches `PlatformDependentReference`/`PlatformUtility` to Samsung on Android), `SIS_IAP` (Simple IAP System), `PLUGIN_YG_2` + `Storage_yg` (Yandex Games YG2). Unity-provided: `ENABLE_WINMD_SUPPORT`, `UNITY_WEBGL`, platform defines.

**Third-party SDKs that the consumer must add themselves** for the related implementations: AppLovin MAX, Samsung IAP (`.aar` shipped as a sample), Simple IAP System, Yandex Games YG2, Unity Purchasing / Unity Services.

## 5. Editor tools

One window, *Window > Fixer33 > Game States Graph* (`Editor/States/Graph`: a graph model, a layered layout, a GraphView surface behind `IStatesGraphSurface`, a Play Mode monitor). Other editor content:

- Property drawers: `MinMaxDrawer` / `MinMaxIntDrawer` (UI Toolkit), `TagDrawer` (tag dropdown), `TypeReferenceDrawer` (popup of non-abstract types assignable to `T`), `StateSceneDrawer` (Addressable reference or scene asset picker by source).
- Inspectors for `GameStateDefinition` and `GameStatesConfig`: "Add module" menu for the module lists, and a list of problems (missing targets, duplicate ids, scenes not in Build Settings, unknown view types).
- *Assets > Create*: *Game States/State*, *Game States/Config*, *Installers/Game States*.
- `SimpleIAPEditor` — custom inspector for `SimpleIAP`.
- `AnalyticsEventEditor` — play-mode inspector for `AnalyticsEvent` (in runtime assembly, editor-only).
- `DataSaver` context menu *Clear all data*.
- *Assets > Create* entries: *Installers/Service*, *Installers/Link*, *Services/Purchasing/…* (Unity IAP, Samsung IAP, Windows store, Debug, Free IAP, Simple IAP, Products/…), *Services/Ads/Applovin*, *Services/Ads/Unity analytics*, *Services/Automatic ad tracking*, *Services/DataSaving/Player Prefs*, *Services/DataSaving/Player Prefs Encrypted*, *Services/UWP Fullscreen*, *Analytics event*. `ServiceScriptableObject` carries a placeholder *MENUNAME* entry, but the class is abstract.

## 6. Samples and tests

**Samples** (`Samples~`, importable from Package Manager):

- *UnityIAP Validation (Unity IAP below 5.0.0)* — `ValidatorInstaller` sets `UnityIAP.ValidationMethod` at startup to Unity's `CrossPlatformValidator` using the generated `GooglePlayTangle` / `AppleTangle` classes, which must exist first (Unity IAP receipt obfuscation). No asmdef, so it compiles into the default assembly **(assumed)**.
- *Samsung IAP* — `Plugins/Android`: `samsung-iap-6.3.0-release.aar`, `AndroidManifest_Samsung.xml` (billing permission, `SamsungIAPActivity`, `production` mode), `proguard-samsungiap.txt`.

**Tests** (Editor, NUnit, `Core.Editor.Tests`):

- `IAPSubscriptionTests` — `GetPricePerMonth` formats (dollar, comma, GEL, thousands separators, truncation) using a `MockIAP`.
- `StringEncryptorTests` — encrypt/decrypt round trips.
- `WSANativeHelperTests` — `IsPriceZero` cases.

- `GameStateMachineTests` (4.0.0) — transition order, queued and cancelled `GoTo`, container/content/root disposal, failed transitions (before and after exit, entry view), undeclared transition error, payload binding, scene loader extension point and `SceneContext.ParentContainers`.
- `ContentScopeTests` (4.0.0) — release on dispose, failed / wrong-type / cancelled / late loads, early release, scene loads and unloads, all through a fake backend.

No play-mode tests; services themselves are not tested.

## 7. How a project consumes it

1. Preferred: install through `com.fixer33.package-installer`, which installs the required `com.fixer33.extenject-fork` automatically. Manually: add `https://github.com/Fixer33/ZenjectPackage.git` first, then this package by Git URL `https://github.com/Fixer33/PackageCore.git` (Package Manager > Add package from git URL). Also add UniTask (see section 4).
2. Install optional Unity packages / third-party SDKs and set the scripting defines for the services you need (section 4).
3. Create service assets (e.g. *Services/Purchasing/Unity IAP*, *Services/DataSaving/Player Prefs*, *Services/Ads/Applovin*) and product assets.
4. Create a *Installers/Service* asset, fill the per-platform service lists, and add it to a Zenject `ProjectContext` (or scene context) as a ScriptableObject installer. Optionally add an *Installers/Link* asset.
5. In game code use the static facades, waiting for readiness with `IAP.ExecuteOnInit`, `DataSaver.WaitForInitialization`, `ADS.ExecuteOnInit` or `ServiceInitializer.ServicesInitialized`.

```csharp
IAP.ExecuteOnInit(() => premiumBadge.SetActive(IAP.IsPremiumPurchased()));
DataSaver.SetValue(SaveKey.Coins, 120);           // int -> SerializedValueBase
int coins = (int)DataSaver.GetValue(SaveKey.Coins);
ADS.ShowRewarded(GiveReward, error => Debug.Log(error));
```

UI packages that build on this one (for example `com.fixer33.ui-core`) implement `IView` **(assumed)**; their Git URLs are given in their own READMEs.

## 8. Current state

- **Active**: version 2.2.5, latest commits mid-2026 (Samsung consumables, IAP retry loop, subscription per-month price, Microsoft Store IAP).
- **Production-grade (assumed)**: service framework, `IAP` base, `UnityIAP` (Purchasing 5.x), `DebugIAP`, `FreePurchaseIAP`, `ADS` + `ApplovinAds`, `DataSaver` + PlayerPrefs savers, utilities.
- **Legacy**: `UnityIAP_DeprecatedVersion` (Purchasing < 5.0.1, `[Obsolete]`).
- **Partial / stubbed**:
  - `SimpleIAP` — likely broken when `SIS_IAP` is defined (overrides non-existent `HasFreeTrial`); two `#warning`s in it.
  - `SamsungIAP.RestorePurchases()` is empty; `_freeTrialAvailable` field is unused; in the Editor a purchase shows a dialog and then still continues into the real payment path.
  - `WinStoreIAP` has no restore and no consumable consumption.
  - `YandexDataSaver` has no asset menu entry.
  - `LinkInstaller.GetLinks()` is declared but never used.
  - `SerializedValueBase.GetHashCode()` throws `NotImplementedException`.
- **No TODO comments** in the code; open issues are listed in `Open Questions.md`.
- **Changelog / tags lag**: `CHANGELOG.md` ends at 2.2.1 (listed twice, the first entry being the subscription month-price feature); git tags go up to 2.2.4; nothing for 2.2.5.
- **Documentation**: the README covers only installation; this folder is the first package documentation.
