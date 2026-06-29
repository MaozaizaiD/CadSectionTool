# CHANGELOG

All notable changes to this project are documented in this file.

## Unreleased

### Added
- UI: "ÆÊÃæ²ÎÊý" panel with controls for:
  - MapScale, HorizontalScale, VerticalScale
  - Scan buffer (units or percent)
  - Sample points per curve
  - Profile line layer, text style name, profile line linetype
  - Show grid option
  - Apply and Save defaults buttons
- Support selecting existing entities as profile lines: `Line`, `Polyline`, `Polyline3d`, `Arc`, `Circle`, `Spline`, generic `Curve`.
  - For curves (Arc/Circle/Spline/Curve) sample points are generated using `SamplePointsPerCurve` setting.
- Best-effort automatic creation of missing layers required for profile generation.
- Best-effort attempt to use specified text style; falls back to `Standard` if missing.
- Best-effort attempt to load requested linetype via reflection on `Database` methods; falls back to `Continuous` if missing.
- Non-interactive automated test helpers and robust command wait logic (improved CommandEnded usage to avoid timeouts when panel fires commands).

### Changed
- Profile generator now accepts `Transaction` when creating text and sets text style safely.
- Scanning area for contours uses profile bounds plus buffer (units or percent of profile length).
- UI sends non-interactive automated flows by default, reducing chance of command timeouts.

### Fixed
- Removed usage of non-existent `Extents3d.Union` API and replaced with manual extents accumulation.
- Various stability improvements: safer transactions, fallbacks for missing resources, and improved logging.


## Notes
- Automatic linetype loading is implemented as a best-effort feature using reflection to call potential `Database` methods available in different AutoCAD .NET versions. If automatic loading fails, the generator will fall back to a safe default (`Continuous`) to avoid runtime errors.
- If you require strict control over linetype resources, ensure required `.lin` files are available in AutoCAD search paths or load them manually before generating profiles.


