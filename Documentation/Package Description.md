# com.fixer33.core — Package Description

| | |
|---|---|
| Package name | `com.fixer33.core` |
| Display name | Core |
| Version | 2.2.5 (`package.json`) |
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

### 2.3 Purchasing (`Core.Services.Purchasing`)

**Abstract base `IAP : ServiceScriptableObject`**

- Static state: `Instance`, `IsInitialized`.
- Static events: `Initialized`, `InitializeFailed`, `ProductPurchased`, `ProductPurchaseFailed`, `PremiumPurchased`, `ProductPurchaseStarted`, `ProductPurchaseEnded`.
- Static API: `Purchase(product, onComplete, onFail)`, `IsPremiumPurchased()`, `RestorePurchase()`, `WaitForInitialization()` (awaitable), `ExecuteOnInit(Action)`.
- Instance API: `GetProductCost`, `IsProductOwned`, `RestorePurchases` (abstract, public).
- Extension points for implementers: `Initialize(EventCallbackCollection)`, `PurchaseProduct(IAPProductBase)`, optional `DisposeIAP()`, helper `TriggerPremiumPurchasedEvent()`, the protected struct `EventCallbackCollection` (callbacks `Initialized`, `InitializeFailed`, `ProductPurchased`, `ProductPurchaseFailed`, `UnknownErrorOccured`), and the protected fields `_premiumProducts` and `_isDebugPremium`.
- Initialization retries: up to `_maxInitializationAttempts` (default 20) with a quadratic back-off based on `_initializationReattemptIntervalMs` (default 1500 ms), implemented with UniTask.
- "Premium" = any product in the `_premiumProducts` list is owned. In the Editor, `_isDebugPremium` forces `IsPremiumPurchased()` to true.
- A purchased `IAPConsumable` is automatically consumed (`Consume()` → virtual `OnConsume()` + `Consumed` event).

**Products (`Core.Services.Purchasing.Products`)** — ScriptableObjects:

- `IAPProductBase` — `_id` plus per-platform store id overrides (`PlatformDependentReference<string>`); `GetId()` (override if longer than one character, else base id), `GetBaseId()`, `GetPrice()`, `IsOwned()`.
- `IAPConsumable` (menu *Services/Purchasing/Products/Consumable data*).
- `IAPNonConsumable` (menu *…/Non consumable data*), also an `IDataSaveKey` so ownership can be cached in `DataSaver`.
- `IAPSubscription` (menu *…/Subscription data*) — `GetPricePerMonth()` divides the localized price string by `_perMonthDivider`, keeping currency prefix/suffix and the decimal separator, truncating to 2 decimals.

**Implementations**

| Class | Asset menu | Compiles to a real implementation when | Notes |
|---|---|---|---|
| `UnityIAP` (partial) | *Services/Purchasing/Unity IAP* | `USE_UNITY_IAP` (Unity Purchasing ≥ 4.12.2) | Split into `UnityIAP.cs` (fields), `UnityIAP_Latest.cs` (`USE_UNITY_IAP_NEW`, Purchasing ≥ 5.0.1, `StoreController` API) and `UnityIAP_DeprecatedVersion.cs` (Purchasing < 5.0.1, `IDetailedStoreListener`, marked `[Obsolete]`). Optional receipt validation through the static `UnityIAP.ValidationMethod` (`Action<string>`, throw to reject). Optional caching of non-consumables in `DataSaver` (`_saveNonConsumables`). Periodic store sync (`_subscriptionStoreSyncTime`). In the Editor every purchase shows a confirm dialog. Without `USE_UNITY_IAP` it is an empty `ServiceScriptableObject` whose `InitializeService()` throws `NotImplementedException`. |
| `SamsungIAP` | *Services/Purchasing/Samsung IAP* | `SAMSUNG_BUILD` scripting define | Talks to the Samsung IAP Android library through `SamsungGameObject` (a `MonoBehaviour` created at runtime, `DontDestroyOnLoad`, receiving Java callbacks). Supports `BuildMode` and `TestResult` settings, `_additionalProducts`. Consumables are consumed and non-consumables acknowledged. Without `SAMSUNG_BUILD` every override throws `NotImplementedException`. Needs the *Samsung IAP* sample files in the build. |
| `WinStoreIAP` | *Services/Purchasing/Windows store* | always compiled; real store calls only with `ENABLE_WINMD_SUPPORT` (UWP) | Uses the bundled WSA Native layer. Restore is not supported (logs a warning). In the Editor, initialization and purchase are simulated with dialogs. |
| `DebugIAP` | *Services/Purchasing/Debug* | always | Simulation with toggles `_isInitializationSuccessful`, `_areProductsOwned`, `_arePurchasesSuccessful`. |
| `FreePurchaseIAP` | *Services/Purchasing/Free IAP* | always | Every product is owned, every purchase succeeds, configurable price string. |
| `SimpleIAP` | *Services/Purchasing/Simple IAP* | `SIS_IAP` scripting define (third-party "Simple IAP System", namespace `SIS`) | Wraps `IAPManager` / `DBManager`. Without `SIS_IAP` it is an empty service that throws on init; `SimpleIAPEditor` then shows "No SimpleIAP imported!". See Open Questions: with `SIS_IAP` defined it overrides a method `HasFreeTrial` that the base class does not declare **(assumed not to compile)**. |

### 2.4 Ads (`Core.Services.Ads`)

- `ADS : ServiceScriptableObject` (abstract). Static API: `ShowInterstitial(onComplete, onShowSuccess, onShowFail)`, `ShowRewarded(onShowSuccess, onShowFail)`, `ShowAppOpen(onShowSuccess, onShowFail)`, `SetBannerVisibility(bool)`, `ExecuteOnInit(Action)`; static events `InterstitialShowStarted`, `InterstitialHidden`; delegate `ADS.FailAction(string)`. Inspector options: banner visible from start, and IAP connection (default on) which hides banner/interstitials once `IAP.IsPremiumPurchased()` is true. Implementers override `Initialize(CallbackCollection)`, `ShowInterstitial()`, `DestroyInterstitial()`, `ShowRewarded()`, `ShowAppOpen()`, `SetBanner(bool)`, `DestroyBanner()`, optional `DisposeAds()`.
- `ApplovinAds` (menu *Services/Ads/Applovin*) — AppLovin MAX implementation, active only with the `APPLOVIN` scripting define; SDK key plus per-platform ad unit ids for interstitial, rewarded, app-open and banner. Without the define, initialization reports failure and all calls are no-ops.
- `AutomaticAdTrackingService` (menu *Services/Automatic ad tracking*) — shows ads automatically following a configured "primary" then "looped" sequence of `AutomaticAdCallData` (`AutomaticAdType` None / Paywall / Interstitial / AppOpen, plus a cooldown). Triggered by `AutomaticAdRequest` objects (`Invoke()`; `Trigger()` is `[Obsolete]`), optionally filtered by `PlatformSpecification` and able to ignore the cooldown. Paywalls register through `RegisterPaywall(IAdPaywall)`; `IAdPaywall` exposes `PaywallType` (`Default`/`Special`), `IsValidForSpecialShow` and `View` (defaults to the object cast to `IView`). Disabled once premium is owned.

### 2.5 Analytics and data saving

**Analytics (`Core.Services.Analytics`)**

- `Analytics : ServiceScriptableObject` (abstract) — static `CallEvent(AnalyticsEvent)`; implementers override `Init(Action initCallback)` and `SendEvent(AnalyticsEvent)`.
- `AnalyticsEvent` (ScriptableObject, menu *Analytics event*) — `EventId`, `BindTo<T>()` a parameter collection type, `Send()`. Parameters are the public static fields of a class deriving from `AnalyticsEventParameterCollectionBase` (read by reflection; `EmptyAnalyticsEventParameterCollectionBase` when unbound). Includes a play-mode inspector (`AnalyticsEventEditor`, inside the runtime assembly under `#if UNITY_EDITOR`) showing last fire time and values.
- `UnityAnalytics` (menu *Services/Ads/Unity analytics*) — Unity Gaming Services Analytics implementation when `USE_UNITY_ANALYTICS`; otherwise throws `NotImplementedException`.

**Data saving (`Core.Services.DataSaving`)**

- `DataSaver : ServiceScriptableObject` (abstract) — static `IsReady`, `SetValue<TEnum>(key, value)`, `GetValue<TEnum>(key)`, `SetValueCustomKey<T>(IDataSaveKey key, value)`, `GetValueCustomKey<T>(key)`, `WaitForInitialization()`, `ExecuteOnInit(Action)`. Implementers override `LoadData()`, `SaveData(DataSaverData)`, `ClearData()` and optional async `Init()`. Every `Set…` call saves immediately. Editor context menu *Clear all data* on the asset.
- Keys: an enum value (stored as enum type name + value name) or an `IDataSaveKey` (`GetDataSaveID()` + `GetDataSaveKey()`).
- Values: `SerializedValueBase` with `SerializedBool`, `SerializedInt`, `SerializedFloat`, `SerializedString`; implicit conversion from `bool/int/float/string` and explicit conversion back, plus `==`/`!=` against those primitives. Storage format: `DataSaverData.Serialize()` → `JsonUtility` JSON with the value's full type name.
- Implementations: `PlayerPrefsSaver` (menu *Services/DataSaving/Player Prefs*, key `StoredData`), `PlayerPrefsEncrypted` (menu *…/Player Prefs Encrypted*, AES via `StringEncryptor`, key and IV derived from `Application.identifier`; falls back to reading unencrypted data), `YandexDataSaver` (real implementation only when both `PLUGIN_YG_2` and `Storage_yg` are defined — Yandex Games plugin YG2; no asset menu entry; otherwise a stub that throws).
- `Core.Security.StringEncryptor` — AES encrypt/decrypt to Base64 with a 32-char key and 16-char IV.

### 2.6 Bundled Windows Store layer (`CI.WSANative.*`)

`Runtime/Services/Purchasing/WindowsStore` contains a copy of the third-party "WSA Native for Unity3D" library (header credits Michael Clayton): `WSANativeCore`, `WSANativeStore` (`GetAppLicense`, `GetAppInfo`, `GetAddOns`, `RequestPurchase`, `ConsumeAddOn`, `GetRemainingBalanceForConsumableAddOn`), store result types (`WSAStoreProduct`, `WSAStorePurchaseResult`, …), an HTTP helper set (`HttpClient`, `HttpRequest`, content types), `ThreadRunner`, layout helpers, a native `PageContent.cpp`, and the package's own helper `WSANativeHelper.IsPriceZero`. Platform calls are wrapped in `#if ENABLE_WINMD_SUPPORT`. It is public API by accident of being in the runtime assembly **(assumed)**.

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

## 3. Public API summary

| Area | Entry points |
|---|---|
| Services | `IService`, `ServiceScriptableObject`, `ServiceInstaller`, `ServiceInitializer.AreServicesInitialized` / `ServicesInitialized` |
| IAP | `IAP.Purchase`, `IAP.IsPremiumPurchased`, `IAP.RestorePurchase`, `IAP.WaitForInitialization`, `IAP.ExecuteOnInit`, `IAP.Instance`, events; `IAPProductBase.GetPrice/IsOwned`, `IAPSubscription.GetPricePerMonth`, `IAPConsumable.Consumed`; `UnityIAP.ValidationMethod` |
| Ads | `ADS.ShowInterstitial/ShowRewarded/ShowAppOpen/SetBannerVisibility/ExecuteOnInit`; `AutomaticAdRequest.Invoke`, `AutomaticAdTrackingService.RegisterPaywall` |
| Analytics | `Analytics.CallEvent`, `AnalyticsEvent.BindTo<T>/Send` |
| Data | `DataSaver.SetValue/GetValue/SetValueCustomKey/GetValueCustomKey/WaitForInitialization/ExecuteOnInit`, `SerializedValueBase` conversions |
| Links | `LinkInstaller.GetLink(LinkId)` or Zenject injection `[Inject(Id = LinkId.PrivacyPolicy)] string` |
| UI contract | `IView`, `IViewData`, `ViewVisibilityArgs` |
| Utilities | `PlatformDependentReference<T>`, `PlatformUtility`, `PlatformSpecificObject`, `Singleton*`, `MinMax(Int)`, `Tag`, `TypeReference<T>`, `StringEncryptor` |

**Extension points**: subclass `IAP`, `ADS`, `Analytics`, `DataSaver`, `ServiceScriptableObject`, `IAPConsumable` (`OnConsume`), `AnalyticsEventParameterCollectionBase`; implement `IDataSaveKey`, `IAdPaywall`, `IView`, `IViewData`; set `UnityIAP.ValidationMethod`.

## 4. Dependencies

**Declared in `package.json`**

- `com.unity.test-framework` 1.4.6
- `com.fixer33.extenject-fork` 1.0.0 (Extenject/Zenject fork by the same author, `https://github.com/Fixer33/ZenjectPackage.git`)

**Required vs optional — source of truth.** Whether a package is required is defined by the installer list `packages-list.json` in `com.fixer33.package-installer` (confirmed). That list gives `com.fixer33.core` exactly one dependency: `com.fixer33.extenject-fork`. Everything else below is optional by that definition.

**Required**

- **Extenject (`com.fixer33.extenject-fork`)** (confirmed via the installer list). Consistent with the code, because `LinkInstaller` uses Zenject without an `#if USE_EXTENJECT` guard. The `#if USE_EXTENJECT` guards in `ServiceInstaller`/`ServiceInitializer` and the asmdef version define (≥ 6.0.2, against the declared 1.0.0) are open points.

**Not marked required, but used by the code**

- **UniTask** (`com.cysharp.unitask`, `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`). The installer list offers it as a separate entry, not as a dependency of this package (confirmed). However, `IAP` and `WinStoreIAP` use `Cysharp.Threading.Tasks` unconditionally (and `DataSaver`, `Analytics`, `ADS`, `ServiceInitializer` on WebGL), so in practice the package does not compile without it **(assumed)**. Install it alongside. This mismatch is an open question.

**Optional (switched by `versionDefines` in the runtime asmdef)**

| Package | Version expression | Define | Enables |
|---|---|---|---|
| `com.unity.services.core` | ≥ 1.13.0 | `USE_UNITY_SERVICES` | Unity Services init in `ServiceInitializer` |
| `com.unity.purchasing` | ≥ 4.12.2 | `USE_UNITY_IAP` | `UnityIAP` |
| `com.unity.purchasing` | ≥ 5.0.1 | `USE_UNITY_IAP_NEW` | new `StoreController` code path |
| `com.unity.services.analytics` | ≥ 6.0.2 | `USE_UNITY_ANALYTICS` | `UnityAnalytics` |
| `com.fixer33.extenject-fork` | ≥ 6.0.2 | `USE_EXTENJECT` | `ServiceInstaller`, `ServiceInitializer` |
| `com.unity.netcode.gameobjects` | ≥ 2.7.0 | `NETCODE_FOR_GAMEOBJECTS` | `SingletonNetworkBehaviour<T>` |

**Manual scripting defines** (set by the consumer in Player Settings): `APPLOVIN` (AppLovin MAX SDK), `SAMSUNG_BUILD` (Samsung IAP; also switches `PlatformDependentReference`/`PlatformUtility` to Samsung on Android), `SIS_IAP` (Simple IAP System), `PLUGIN_YG_2` + `Storage_yg` (Yandex Games YG2). Unity-provided: `ENABLE_WINMD_SUPPORT`, `UNITY_WEBGL`, platform defines.

**Third-party SDKs that the consumer must add themselves** for the related implementations: AppLovin MAX, Samsung IAP (`.aar` shipped as a sample), Simple IAP System, Yandex Games YG2, Unity Purchasing / Unity Services.

## 5. Editor tools

No menu items or windows. Editor content:

- Property drawers: `MinMaxDrawer` / `MinMaxIntDrawer` (UI Toolkit), `TagDrawer` (tag dropdown), `TypeReferenceDrawer` (popup of non-abstract types assignable to `T`).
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

No runtime/play-mode tests; services themselves are not tested.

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
