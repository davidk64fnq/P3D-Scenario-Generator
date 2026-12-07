# P3D Scenario Generator - Architecture & Domain Context for AI Assistants

---

## 1. Executive Summary & Tech Stack
* **Project:** P3D Scenario Generator
* **Type:** Standalone Desktop Windows Forms (`WinForms`) application (.NET 8/9).
* **Language & Compiler Settings:** C# 12/13, `#nullable enable`, implicit usings enabled, strict compiler analyzers (`Roslynator.Analyzers`, `CS1591` XML documentation enabled).
* **Target Environment:** Generates mission scenarios, flight plans, HTML briefings, and scenery overlays for Lockheed Martin Prepar3D (v5/v6) flight simulator.
* **Architecture Pattern:** Layered Service Architecture with Dependency Injection (DI) registered at startup in `Program.cs`.

---

## 2. Core Functional Modules & Domain Knowledge

The application generates four primary scenario types, configured via UI tabs:

### A. Circuit Training (`/Circuits`)
* Generates realistic airport traffic patterns (Upwind, Crosswind, Downwind, Base, Final).
* Calculates runway thresholds, headings (true vs. magnetic via `MagVar`), circuit altitudes, and spatial turning radii.
* Places 3D waypoint gates and sets simulator landing triggers (`SimMission.AirportLandingTrigger`).
* Backed by `RunwaySearcher`, `RunwayData`, and a 2D spatial `KDNode` tree for instant proximity searches among global airport runways.

### B. Wikipedia Photo Tour (`/PhotoTour`, `/MapTiles`)
* Queries Wikipedia APIs for geo-referenced articles/landmarks within a radius of a starting airport.
* Downloads OpenStreetMap (OSM) satellite/street tiles, tracks daily download quotas, and caches tiles locally in `%AppData%/P3D Scenario Generator/`.
* Montages, pads, and stitches multi-tile composite images with latitude/longitude calibration for interactive moving map displays in HTML/JavaScript.
* Generates P3D scenery objects and Point of Interest (POI) indicators.

### C. Celestial Navigation (`/CelestialScenario`)
* Downloads live/historical nautical almanacs from web sources for a 3-day window centered on the scenario date.
* Parses Greenwich Hour Angle (GHA) for Aries and Sidereal Hour Angle (SHA) / Declination (DEC) for 57 standard navigational stars.
* Updates simulator star catalogs (`stars.dat`) and generates HTML sextant view overlays for manual in-flight position fixing.

### D. Aerial Sign Writing (`/SignWritingScenario`)
* Converts alphanumeric text messages into flight paths using a 22-segment character grid.
* Computes 3D gate coordinates, entrance bearings, altitude offsets, and pitch angles to support vertical or tilted aerial text displays.

---

## 3. Key Services & Infrastructure

| Service | Primary Responsibility | Critical Rules |
| :--- | :--- | :--- |
| `FileOps` | Centralized asynchronous file, directory, and stream I/O. | **Never call `System.IO` static methods directly** if `FileOps` provides the operation. Always check and handle the `bool` or tuple return value. |
| `Logger` | Central diagnostic log file writer. | Diagnostic logging (`InfoAsync`, `WarningAsync`, `ErrorAsync`). Injected into almost all services. |
| `FormProgressReporter` | Thread-safe UI status updates. | Human-friendly messages with prefixes: `INFO:`, `WARNING:`, `ERROR:`. |
| `HttpRoutines` | Web downloads, document scraping, API validation. | Uses injected `HttpClient` and `HtmlAgilityPack.HtmlDocument`. |
| `HtmlParser` | XPath querying and text/attribute extraction. | Internal parser utility. |
| `OSMTileCache` & `CacheMetadataService` | OSM tile disk management and quotas. | Operates in `%AppData%/P3D Scenario Generator/`. Tracks daily download quotas via metadata. |
| `SettingsManager` | User UI form state persistence. | Saves form control states to AppData JSON using a safe write-to-temp-then-atomic-replace pattern (`.tmp` -> `.bak` -> `.json`). |
| `ParsingHelpers` | Degree/minute and numerical string validation. | Validates ranges (0–360° for degrees, 0–60' for minutes); returns tuples with error logging. |

---

## 4. Key Models & Data Contracts

* **`ScenarioFormData`:** The central DTO carrying all user selections from the UI to the scenario generators. Passed to top-level entry points.
* **`RunwayParams` / `RunwayData`:** Airport runway parameters (ICAO, dimensions, lighting, coordinates, magnetic variation).
* **`LocationFavourite` / `LocationRegion`:** Regional filter models persisted in `LocationFavouritesJSON.txt` and `LocationRegionsJSON.txt` (`%AppData%/P3D Scenario Generator/`). `LocationRegion` evaluates ray-casting point-in-polygon checks (with precomputed bounding boxes and antimeridian unwrapping) inside `RunwaySearcher.IsRunwayInFilteredLocation`.
* **`MapData` / `Tile` / `BoundingBox`:** Spatial and tile-index structures used for OSM image montaging, handling meridian and antimeridian wrapping.
* **`ScenarioXmlModels.cs`:** 
  * Defines the complete P3D Mission XML schema (`SimBase.Document`).
  * **SPECIAL RULE:** Must remain `public` with parameterless constructors because it is serialized using `System.Xml.Serialization.XmlSerializer`.
  * Contains `#pragma warning disable CS1591` at the file header so individual schema DTO properties do not require XML documentation comments.
* **`ScenarioFXML.cs` & `Resources\XML\source.fxml`:**
  * Defines the `.fxml` flight file template and `XmlSerializer` models (`SimBaseDocument`, `FlightSections`, `Section`, `Property` — also `public` with `#pragma warning disable CS1591`).
  * Uses lowercase `version="1.0"` on `<SimBase.Document>` to match `[XmlAttribute(AttributeName = "version")]`.
  * Configures an explicit Cold & Dark startup baseline (`Engine Parameters.1.0`, `Avionics.0`, `Systems.0`, `Switches.0`, `Controls.0`, and `Fuel.0` with `TankSelector="All"` while omitting tank percentages so P3D loads each aircraft's default fuel).

---

## 5. Non-Negotiable AI Rules & Guardrails

When generating or refactoring code for this repository:

1. **Accessibility Default:** All application classes, records, services, models, and enums **must be `internal`**. The only exceptions are WinForms UI forms (`Form1 : Form`) and `ScenarioXmlModels.cs` (`XmlSerializer` DTOs).
2. **Primary Constructors & DI:** Injected dependencies in primary constructors must use null-coalescing validation:
   ```csharp
   internal class ScenarioService(Logger logger, FileOps fileOps)
   {
       private readonly Logger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
       private readonly FileOps _fileOps = fileOps ?? throw new ArgumentNullException(nameof(fileOps));
   }
   ```
3. **P3D `UIPanelWindow` Extension Invariant:** All in-sim `SimMission.UIPanelWindow` panel files (`MovingMap.html`, `htmlCelestialSextant.html`, `PhotoTour.html`, `htmlSignWriting.html`, `WikipediaItem.html`) **must use the `.html` extension** (both on disk and in `UIPanelFileName`). Prepar3D v5 fails to load `.htm` files into `UIPanelWindow` panels and renders a solid black window. Only scenario briefing pages (`Overview.htm`, `<Title>.htm`) and CHM Help topics use `.htm`.

---

## 6. AI Studio -> Antigravity Edit Delivery Workflow
- **Discuss Before Editing:** Review designs, trade-offs, and options first without emitting edit instructions until the changes are agreed (unless edits are explicitly requested immediately).
- **Single Copy-Paste Block:** Present all agreed edits across all target files inside **one single copyable code block** (using a 4-backtick outer markdown fence so inner 3-backtick code fences stay nested) so the user only needs one copy-paste into Antigravity.
- **File-Edit-Only Guardrail:** Always include this exact instruction at the top of every Antigravity edit block: `Use file-editing tools only. Do not run any terminal, shell, build, or verification commands.` This prevents Antigravity's auto-run safety check from stalling on terminal or `dotnet build` prompts; the user handles building and testing directly in Visual Studio.
- **Verbatim Find & Replace Blocks:** Structure every change with explicit `FILE: path/to/file`, `FIND:`, and `REPLACE WITH:` blocks containing exact, unique surrounding context lines verified against the current codebase.
- **No Shorthand Placeholders:** Never use omissions or placeholders (such as `// ... existing code ...`) inside `FIND` or `REPLACE WITH` blocks; every block must be literally copy-pasteable by a fast model (e.g., Gemini Flash in Antigravity) without guessing or running build checks.

---

---

## 7. Closed & Ghost Strip Filtering

### Problem Context
Legacy stock P3D `APX` files and batch-ported TrueEarth/PNW BGLs can retain long-closed private strips (e.g., `07OR` Bruce's in TrueEarth US Oregon) that are covered by modern photoreal buildings/trees. These strips often are not marked closed in the BGL and may still appear as `small_airport` in OurAirports.

### Critical Domain Invariant
* **NEVER filter out `Width == 0` runways globally.** Orbx intentionally sets runway width to `0` (or `0.1`) on real, active photoreal strips so `08_CUSTOM` imagery renders instead of default P3D runway rectangles.

### Architecture & Target Files
1. **BGL Metadata & Cache Invalidation (`Runways\RunwayParams.cs`, `Runways\RunwayLoader.cs`, `Runways\RunwayData.cs`):**
   * Parse `<ClosedLanding>` and `<ClosedTakeoff>` into `RunwayParams.IsClosed` in `RunwayLoader.ReadRunway` (`TRUE` in either tag marks the runway closed).
   * Add `SchemaVersion` and `StatusSignature` to `RunwayData` so `RunwayLoader.TryLoadFromCacheAsync` automatically invalidates and rebuilds `runways.cache` when parsing rules, the embedded status resource, or AppData overrides change.
2. **Bundled Airport Status Service (`Services\AirportStatusService.cs`, `Resources\JSON\airport_status.json`):**
   * Bundles a pre-extracted JSON snapshot (`activeUsIds` from FAA NASR `ARPT_STATUS == "O"`, `closedIds` from FAA `CI`/`CP` and OurAirports `type == "closed"`).
   * Merges optional user overrides from `%AppData%\<AppName>\airport_status.json` (allowing users to re-include fictional/unregistered US bush strips via `{"activeUsIds": ["BOB1"]}`).
3. **Startup Filtering (`Runways\RunwayLoader.cs`, `Form1.cs`):**
   * Excludes closed runways (`IsClosed`) and closed/unverified US airports (`AirportStatusService.IsAirportClosed`) during `RunwayLoader.TryGetRunwayXMLDataAsync` before building the KD-tree and saving `runways.cache`.

---

## 8. Polygon Region Filtering

### Purpose
Allows targeting regional scenery boundaries (e.g., Orbx PNW/PFJ/SAK/TrueEarth California, Just Flight VFR UK) that cut across Country/State/City metadata without relying on scenery BGL folder names (which higher-priority add-on airports override).

### Architecture & Target Files
1. **Data & Spatial Model (`Runways\LocationRegion.cs`, `Resources\Text\LocationRegionsJSON.txt`):**
   * Defines `LocationRegion` (`Name` + `Vertices` list of `Lat`/`Lon` decimal degrees) with precomputed bounds, antimeridian longitude unwrapping, and ray-casting `Contains(lat, lon)`.
   * Seeded to `%APPDATA%\P3D Scenario Generator\LocationRegionsJSON.txt` on first run and reloaded on **Reload Profile**.
2. **Favourites Integration & Filtering (`Runways\LocationFavourite.cs`, `Runways\RunwayUiManager.cs`, `Runways\RunwaySearcher.cs`, `Models\ScenarioFormData.cs`):**
   * Adds backward-compatible `Regions` (`["None"]` default) to `LocationFavourite` and resolves them onto `ScenarioFormData.LocationRegions`.
   * Evaluates `LocationRegions` as an OR branch alongside Country, State, and City inside `RunwaySearcher.IsRunwayInFilteredLocation`, allowing individual or multi-region favourites.
3. **UI & Help (`Form1.Designer.cs`, `Form1.cs`, `Resources\Help\generalTab.htm`, `Resources\Help\settings.htm`):**
   * Expands `tableLayoutPanelLocationFilter` to 6 rows (`ComboBoxGeneralLocationRegion`), resizes `tableLayoutPanel2` (`62% / 38%`), and documents custom polygon authoring (including an example LLM prompt) in `generalTab.htm`.
