# com.fixer33.core — Open Questions

Points that could not be settled from the package contents alone. Each item says what was found and why it is ambiguous. The working reading used in `Package Description.md` is given where one was chosen.

## Dependencies and compilation

1. **`USE_EXTENJECT` version expression (follow-up to answered A1).** Extenject is required (see Answered), but `package.json` pins `com.fixer33.extenject-fork` **1.0.0** while the runtime asmdef only defines `USE_EXTENJECT` when that package is **≥ 6.0.2**. If the fork really is 1.0.0, `ServiceInstaller` and `ServiceInitializer` would be compiled out and the "No extenject located" warning shown. Which version does the fork carry, and which number should change?
2. **UniTask used without a guard although not required (follow-up to answered A2).** The installer list does not make UniTask a dependency of this package, yet `IAP` and `WinStoreIAP` use `Cysharp.Threading.Tasks` unconditionally and the asmdef references `UniTask`. Without UniTask the package does not compile **(assumed)**. Should UniTask be added to this package's installer dependencies, or should the code be guarded?
3. **Leftover `USE_EXTENJECT` guards (follow-up to answered A1).** Since Extenject is required, are the `#if USE_EXTENJECT` guards and the `#warning` in `ServiceInstaller` still wanted, or can they go?
4. **`Zenject-usage.dll` precompiled reference** with `overrideReferences: true`. Is this DLL shipped by the Extenject fork? Not verifiable from this package.
5. **`com.unity.test-framework` as a runtime dependency.** It is declared in `package.json` although only the test assembly uses it. Intended, or should it be removed?
6. **Editor asmdef references `UnityEditor.UI`** but no editor code appears to use uGUI editor types. Leftover?

## Purchasing

7. **`SimpleIAP` with `SIS_IAP` defined** overrides `HasFreeTrial(IAPSubscription)`, which does not exist in `IAP` (no other match in the package). This would not compile. Was `HasFreeTrial` removed from the base on purpose (and `SimpleIAP` is abandoned), or should it come back?
8. **`#if SIS_IAP == FALSE` / `#if USE_UNITY_IAP_NEW == FALSE`.** C# preprocessor only knows lowercase `true`/`false`; `FALSE` is treated as an undefined symbol, which happens to give the intended result. Intentional style or accidental?
9. **`SamsungIAP.PurchaseProduct` in the Editor** shows a confirm dialog, invokes success/failure, and then still continues into `_samsungGameObject.StartPayment` (the `return;` is commented out). Is that intended?
10. **`SamsungIAP._freeTrialAvailable`** is serialized but never read. Leftover from the removed free-trial feature?
11. **`SamsungIAP.RestorePurchases()`** is empty. Is ownership supposed to come only from `GetOwnedList` at init?
12. **Samsung SDK version.** CHANGELOG 2.2.1 says "Samsung IAP to version 6.3.2", but the sample ships `samsung-iap-6.3.0-release.aar`.
13. **Samsung sample "check the documentation"** — the sample description refers to documentation on using the files, but none exists in the package. What steps are needed (manifest merge, proguard, `SAMSUNG_BUILD` define)?
14. **`UnityIAP._subscriptionStoreSyncTime`** defaults to 10 but `OnValidate` clamps it to at least 30 in the Editor. Which minimum is intended?
15. **Editor sets `_isDebugPremium = true`** after a simulated purchase in `UnityIAP_Latest`, `SamsungIAP` and `WinStoreIAP` (and `WinStoreIAP` even outside the Editor, on real success). Since `_isDebugPremium` is a serialized field on a ScriptableObject asset, the change may persist in the asset during Editor sessions. Intended?
16. **`IAP.DisposeService`** resets most static events but not `ProductPurchaseFailed`. Oversight?
17. **`ServiceInitializer` waits for every service.** If IAP never initializes (e.g. offline after all retries), `AreServicesInitialized` never becomes true. Is that acceptable?
18. **WSA Native third-party code.** `WindowsStore/` is a copy of "WSA Native for Unity3D" (Michael Clayton). Is redistribution under this package's MIT license allowed, and should it be in its own namespace/asmdef or marked internal?
19. **UnityIAP Validation sample** is labelled "Unity IAP below 5.0.0", but `ValidationMethod` is also called by the 5.x path (`UnityIAP_Latest`). Does the sample still apply to 5.x?

## Ads and analytics

20. **`ApplovinAds.DisposeAds`** calls `_interstitial.Destroy()` without a null check, while the others use `?.`. And `DestroyInterstitial()` only nulls the reference without calling `Destroy()`. Intended?
21. **`UnityAnalytics` asset menu path** is *Services/Ads/Unity analytics*. Should it be *Services/Analytics/…*?
22. **`AnalyticsEventEditor`** lives in the runtime assembly under `#if UNITY_EDITOR` instead of the Editor assembly. Intentional?
23. **`AutomaticAdTrackingService` paywall fallback** dereferences `_defaultPaywall` without a null check when no paywall was registered.

## Data saving

24. **Culture-dependent serialization.** `SerializedFloat` uses `float.ToString()` / `float.TryParse` with the current culture, so saves made on a device with a comma decimal separator may not load elsewhere **(assumed risk)**. Known?
25. **`SerializedValueBase.GetHashCode()` throws `NotImplementedException`.** Any use as a dictionary key or in a hash set will throw.
26. **`YandexDataSaver`** has no `CreateAssetMenu`, and its `Init()` returns `UniTask` while the base returns `System.Threading.Tasks.Task` outside WebGL. Is it meant for WebGL only, and how should the asset be created?
27. **`PlayerPrefsEncrypted` key/IV** are derived from `Application.identifier` only. Is this meant as obfuscation rather than security?
28. **`DataSaver.Validate` error message** mentions a "DataSaver prefab on Init scene", but the saver is a ScriptableObject service. Leftover wording?

## Utilities and platform handling

29. **`MinMaxInt.Random()`** uses `UnityEngine.Random.Range(int, int)`, whose maximum is exclusive, while the XML docs call the range inclusive.
30. **Unsupported platforms.** `PlatformDependentReference<T>.Get()` has `#error Unexpected platform!` for any other target (e.g. Linux, consoles), and `PlatformUtility` leaves `CurrentPlatform` as `None` for those and for WebGL in the Editor. `PlatformSpecification.WebMobile` is never assigned. Intended limits?
31. **`LinkInstaller.GetLinks()`** (virtual, returns an empty array) is never called. Planned extension point or leftover?
32. **`IView` and `IViewData` are in namespace `UI`**, not `Core.*`, unlike everything else. Kept for compatibility with existing consumers?

## Versioning and documentation

33. **Changelog vs version vs tags.** `package.json` is 2.2.5; `CHANGELOG.md` stops at 2.2.1 and lists 2.2.1 twice (the first is the subscription month-price feature, probably 2.2.2); git tags exist for 2.2.2 and 2.2.4 but not 2.2.3 or 2.2.5. Which versions were actually released, and what changed in 2.2.3–2.2.5?
34. **Intended consumers of the UI contract.** Which `com.fixer33.*` packages depend on `IView`/`IViewData`, and should the contract be documented as stable API?

## Answered

- **A1. Is Extenject (Zenject) required or optional?** (was: "Zenject without guard" and the Extenject part of the version question.) Answer: whether a package is required is defined by the installer list `packages-list.json` in `com.fixer33.package-installer`. That list gives `com.fixer33.core` exactly one dependency, `com.fixer33.extenject-fork` (`https://github.com/Fixer33/ZenjectPackage.git`). So **Extenject is required**, which matches `LinkInstaller` using Zenject without a guard. The version-expression mismatch stays open as item 1, and the leftover guards as item 3.
- **A2. Is UniTask required?** (was: "UniTask is required but not declared".) Answer: per the same installer list, UniTask (`com.cysharp.unitask`, `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`) is listed as a separate entry in the installer's "Core" group but is **not** a dependency of `com.fixer33.core`, so it is **not marked required**. The conflict with the code, which uses UniTask unconditionally, stays open as item 2.
- **A3. Required vs optional for the other packages.** Answer: the same rule applies. The installer lists no other dependency for `com.fixer33.core`, so Unity Purchasing, Unity Services Core/Analytics and Netcode for GameObjects remain optional (switched on by the asmdef version defines). The same goes for the third-party SDKs: AppLovin MAX, Samsung IAP, Simple IAP System and Yandex YG2.
