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