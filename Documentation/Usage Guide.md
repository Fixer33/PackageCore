# com.fixer33.core — Usage Guide

| | |
|---|---|
| Package | `com.fixer33.core` (display name "Core") |
| Version described | 2.2.5 |
| Minimum Unity | 6000.0 |
| Git URL | `https://github.com/Fixer33/PackageCore.git` |

This guide explains how to install and use the package as it is in version 2.2.5. Anything marked **(assumed)** was inferred and not read directly from the package files. For architecture details see `Package Description.md`, and for unresolved points see `Open Questions.md` (both in this folder).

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
3. Also install **UniTask** from the same **Core** group (`com.cysharp.unitask`, `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`). It is not listed as a dependency of Core, but the code uses `Cysharp.Threading.Tasks` without a guard (in `IAP`, `WinStoreIAP`, and on WebGL in `DataSaver`, `ADS`, `Analytics`, `ServiceInitializer`). The package will most likely not compile without it **(assumed)**. See open question 2.

### 1.2 Manual: by Git URL

In Package Manager > **+** > *Add package from git URL*, add these in order:

```
https://github.com/Fixer33/ZenjectPackage.git
https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask
https://github.com/Fixer33/PackageCore.git
```

`package.json` also declares `com.unity.test-framework` 1.4.6, and Unity resolves that one automatically.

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

`ServiceInstaller` and `ServiceInitializer` only exist when the `USE_EXTENJECT` symbol is defined. The runtime asmdef defines it automatically when `com.fixer33.extenject-fork` is installed. If it is missing, the console shows the compiler warning *"No extenject located! …"*. See section 5 and open question 1.

---

## 3. Using the public API

All services are `ScriptableObject` assets derived from `ServiceScriptableObject`. Game code talks to them through **static facades** on the abstract base classes (`IAP`, `ADS`, `Analytics`, `DataSaver`). Only one active implementation of each base is expected at a time.

### 3.1 Service framework (`Core.Services`)

| Member | Use |
|---|---|
| `IService.IsServiceInitialized`, `InitializeService()`, `DisposeService()` | Contract every service implements. |
| `ServiceScriptableObject` | Abstract asset base. Set `IsServiceInitialized = true` when ready. |
| `ServiceInstaller` (*Installers/Service*) | Zenject installer. Binds `ServiceInitializer` with the current platform's service list. |
| `ServiceInitializer.AreServicesInitialized` / `ServicesInitialized` | Static flag and event, set once **every** listed service reports initialized. |

### 3.2 In-app purchases (`Core.Services.Purchasing`)

**Step 1: create the products.** Use *Services/Purchasing/Products/…*:

- `IAPConsumable` (*Consumable data*): raises `Consumed` after a successful purchase. Override `OnConsume()` in a subclass for custom logic.
- `IAPNonConsumable` (*Non consumable data*)
- `IAPSubscription` (*Subscription data*): `GetPricePerMonth()` divides the localized price by the **Per Month Divider** field.

Each product has a base **Id** and optional per-platform **Store Overrides**. `GetId()` returns the override when it is longer than one character, and otherwise the base id. `GetBaseId()` always returns the base id.

**Step 2: create one IAP implementation asset** (*Services/Purchasing/…*): `Unity IAP`, `Samsung IAP`, `Windows store`, `Debug`, `Free IAP`, `Simple IAP`. Put the products that unlock "premium" in **Premium Products**. For `UnityIAP`, also list the other products in **Products**. Add the asset to the `ServiceInstaller`.

**Step 3: use the static API.**

```csharp
using Core.Services.Purchasing;
using Core.Services.Purchasing.Products;
using UnityEngine;
using UnityEngine.UI;

public class RemoveAdsButton : MonoBehaviour
{
    [SerializeField] private IAPNonConsumable _removeAds;
    [SerializeField] private Text _price;

    private void Start()
    {
        // Never call Purchase / GetPrice before IAP is initialized.
        IAP.ExecuteOnInit(() =>
        {
            _price.text = _removeAds.GetPrice();
            gameObject.SetActive(IAP.IsPremiumPurchased() == false);
        });
        IAP.PremiumPurchased += OnPremium;
    }

    private void OnDestroy() => IAP.PremiumPurchased -= OnPremium;

    public void Buy() =>
        IAP.Purchase(_removeAds,
            onComplete: () => Debug.Log("Bought"),
            onFail: () => Debug.Log("Purchase failed"));

    public void Restore() => IAP.RestorePurchase();

    private void OnPremium() => gameObject.SetActive(false);
}
```

You can also wait asynchronously with `await IAP.WaitForInitialization();`.

Other members:

- Static state: `IAP.Instance`, `IAP.IsInitialized`
- Static events: `Initialized`, `InitializeFailed`, `ProductPurchased`, `ProductPurchaseFailed`, `PremiumPurchased`, `ProductPurchaseStarted`, `ProductPurchaseEnded`
- Product helpers: `IAPProductBase.GetPrice()`, `IsOwned()`, `IAPSubscription.GetPricePerMonth()`, `IAPConsumable.Consumed`

**Receipt validation (Unity IAP).** Assign `UnityIAP.ValidationMethod` (an `Action<string>` that receives the receipt) before purchases happen. Throw an exception to reject a purchase. This is adapted from the *UnityIAP Validation* sample:

```csharp
// using Core.Services.Purchasing; using UnityEngine.Purchasing.Security;
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
private static void Install()
{
    UnityIAP.ValidationMethod = receipt =>
    {
        var validator = new CrossPlatformValidator(GooglePlayTangle.Data(), AppleTangle.Data(),
            Application.identifier);
        validator.Validate(receipt); // throws on an invalid receipt
    };
}
```

### 3.3 Ads (`Core.Services.Ads`)

Create *Services/Ads/Applovin* (`ApplovinAds`), enter the SDK key and per-platform ad unit ids, define `APPLOVIN`, and add the asset to the `ServiceInstaller`.

```csharp
using Core.Services.Ads;

ADS.ExecuteOnInit(() => ADS.SetBannerVisibility(true));

ADS.ShowInterstitial(
    onComplete: ContinueGame,                 // always called, shown or not
    onShowSuccess: () => Debug.Log("shown"),
    onShowFail: error => Debug.Log(error));

ADS.ShowRewarded(GiveReward, error => Debug.Log(error));
ADS.ShowAppOpen(() => Debug.Log("dismissed"), error => Debug.Log(error));
```

- `ADS.InterstitialShowStarted` and `ADS.InterstitialHidden` are static events, for example to pause audio.
- With **Iap Connection Enabled** (on by default), banners and interstitials are destroyed once `IAP.IsPremiumPurchased()` is true, and `ShowInterstitial` then only calls `onComplete` and `onShowFail`.

**Automatic ads.** Create *Services/Automatic ad tracking* (`AutomaticAdTrackingService`). Fill **Primary Sequence** (played once) and **Looped Sequence** with `AutomaticAdCallData` entries (`AdType`: `None`, `Paywall`, `Interstitial`, `AppOpen`; `CooldownAfterCall` in seconds). Then fire requests from game code:

```csharp
using Core.Services.Ads;
using Core.Utilities;

private readonly AutomaticAdRequest _levelEnd = new(PlatformSpecification.ALL);

void OnLevelCompleted() => _levelEnd.Invoke();   // Trigger() is [Obsolete]
```

Paywall entries need a view that implements both `IAdPaywall` and `UI.IView`, registered with `AutomaticAdTrackingService.RegisterPaywall(this)`.

### 3.4 Analytics (`Core.Services.Analytics`)

1. Create *Services/Ads/Unity analytics* (`UnityAnalytics`; the menu path does say "Ads") and add it to the `ServiceInstaller`. It needs `com.unity.services.analytics` (sets `USE_UNITY_ANALYTICS`).
2. Create an event asset with *Assets > Create > Analytics event* (`AnalyticsEvent`) and set its **Event Id**.
3. Declare the parameters as **public static fields** of a class deriving from `AnalyticsEventParameterCollectionBase`, bind it, set the values, and send:

```csharp
using Core.Services.Analytics.Base;

public class LevelCompletedParams : AnalyticsEventParameterCollectionBase
{
    public static int level;
    public static float duration;
}

[SerializeField] private AnalyticsEvent _levelCompleted;

private void Awake() => _levelCompleted.BindTo<LevelCompletedParams>();

void Report(int level, float time)
{
    LevelCompletedParams.level = level;
    LevelCompletedParams.duration = time;
    _levelCompleted.Send();          // reads the static fields, then calls Analytics.CallEvent
}
```

An unbound event is sent with no parameters (`EmptyAnalyticsEventParameterCollectionBase`). In Play Mode, the event's inspector shows the last fire time and parameter values.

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

### 3.8 Utilities (`Core.Utilities`, `Core.Security`)

```csharp
[SerializeField] private PlatformDependentReference<string> _leaderboardId; // fields Android, Samsung, Mac, IOS, Windows, UWP, Web
string id = _leaderboardId.Get();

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

---

## 4. Editor windows and menu paths

The package has **no editor windows and no `MenuItem` entries**. Its editor features are:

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

### 5.2 Defines you set yourself (Player Settings > Scripting Define Symbols)

| Define | Enables |
|---|---|
| `APPLOVIN` | Real `ApplovinAds` (AppLovin MAX SDK required) |
| `SAMSUNG_BUILD` | Real `SamsungIAP`. It also makes `PlatformDependentReference<T>.Get()` return the **Samsung** value and `PlatformUtility.CurrentPlatform` report `Samsung` on Android. |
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
- **`PlatformUtility.CurrentPlatform` is `None`** on unsupported targets and in the Editor when the WebGL target is active. `IsForCurrentPlatform` then returns **true for every flag** (`HasFlag(None)`). WebGL builds always report `WebDesktop`, and `WebMobile` is never set.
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
