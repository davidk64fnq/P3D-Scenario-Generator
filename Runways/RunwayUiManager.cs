using P3D_Scenario_Generator.Services;
using P3D_Scenario_Generator.Utilities;

namespace P3D_Scenario_Generator.Runways
{
    /// <summary>
    /// Manages the presentation and formatting of runway data for the user interface.
    /// This class is responsible for converting raw data objects into formatted strings
    /// and for parsing user-selected strings back into data components.
    /// </summary>
    /// <param name="searcher">An instance of <see cref="RunwaySearcher"/> to get raw runway data from.</param>
    /// <param name="logger">The application logger instance.</param>
    /// <param name="cacheManager">The cache management service for serialization and deserialization.</param>
    /// <param name="fileOps">The centralized file operations service.</param>
    internal class RunwayUiManager(RunwaySearcher searcher, Logger logger, CacheManager cacheManager, FileOps fileOps)
    {
        private readonly RunwaySearcher _searcher = searcher ?? throw new ArgumentNullException(nameof(searcher));
        private readonly Logger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        private readonly CacheManager _cacheManager = cacheManager ?? throw new ArgumentNullException(nameof(cacheManager));
        private readonly FileOps _fileOps = fileOps ?? throw new ArgumentNullException(nameof(fileOps));

        internal RunwayUILists UILists { get; } = new RunwayUILists();

        // Path where user favourites will be stored.
        private readonly string _favouritesFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppDomain.CurrentDomain.FriendlyName,
            "LocationFavouritesJSON.txt"
        );

        // Path where user polygon regions will be stored.
        private readonly string _regionsFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppDomain.CurrentDomain.FriendlyName,
            "LocationRegionsJSON.txt"
        );

        internal const string DefaultFavouriteName = "[All Locations]";

        /// <summary>
        /// User created location favourites built from combinations of Country/State/City/Region filters.
        /// </summary>
        internal List<LocationFavourite> LocationFavourites { get; private set; } = [];

        /// <summary>
        /// Polygon-based geographic regions loaded from LocationRegionsJSON.txt.
        /// </summary>
        internal List<LocationRegion> LocationRegions { get; private set; } = [];

        /// <summary>
        /// Indicates whether LocationRegionsJSON.txt was seeded to AppData for the first time during startup.
        /// </summary>
        internal bool WasRegionsFileNewlySeeded { get; private set; }

        /// <summary>
        /// Currently selected location favourite displayed on form
        /// </summary>
        internal int CurrentLocationFavouriteIndex { get; set; }

        #region Manage Location favourites region

        /// <summary>
        /// Loads polygon-based geographic region definitions from the AppData LocationRegionsJSON.txt file,
        /// seeding it from the embedded resource on first run if absent.
        /// </summary>
        /// <param name="progressReporter">Optional progress reporter for status messages.</param>
        /// <returns><see langword="true"/> if regions were loaded cleanly; otherwise, <see langword="false"/>.</returns>
        internal async Task<bool> LoadLocationRegionsAsync(IProgress<string>? progressReporter = null)
        {
            LocationRegions = [];
            WasRegionsFileNewlySeeded = false;

            bool localFileExists = FileOps.FileExists(_regionsFilePath);
            if (localFileExists)
            {
                var (success, data) = await _cacheManager.TryDeserializeFromFileAsync<List<LocationRegion>>(_regionsFilePath);
                if (success && data is not null)
                {
                    LocationRegions = [.. data.Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Name) && r.Vertices?.Count >= 3)];
                    foreach (LocationRegion region in LocationRegions)
                    {
                        region.EnsureBoundsComputed();
                    }

                    await _logger.InfoAsync($"Loaded {LocationRegions.Count} location region(s) from '{_regionsFilePath}'.");
                    return true;
                }

                await _logger.WarningAsync($"Local regions file at '{_regionsFilePath}' was invalid. Falling back to embedded resource.");
            }

            var (resSuccess, resData) = await _fileOps.TryDeserializeJsonFromResourceAsync<List<LocationRegion>>("Text.LocationRegionsJSON.txt", null, progressReporter);
            if (resSuccess && resData is not null)
            {
                LocationRegions = [.. resData.Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Name) && r.Vertices?.Count >= 3)];
                foreach (LocationRegion region in LocationRegions)
                {
                    region.EnsureBoundsComputed();
                }

                if (!localFileExists)
                {
                    await _cacheManager.TrySerializeToFileAsync(LocationRegions, _regionsFilePath);
                    WasRegionsFileNewlySeeded = true;
                }

                await _logger.InfoAsync($"Loaded {LocationRegions.Count} location region(s) from embedded resource.");
                return true;
            }

            await _logger.WarningAsync("Failed to load location regions from both local file and embedded resource.");
            return false;
        }

        /// <summary>
        /// Adds starter region-based favourites when LocationRegionsJSON.txt is seeded for the first time,
        /// skipping any names that already exist in the user's favourites list.
        /// </summary>
        /// <param name="progressReporter">Optional progress reporter for status updates.</param>
        /// <returns>A task representing the asynchronous seeding operation.</returns>
        internal async Task SeedStarterRegionFavouritesAsync(IProgress<string>? progressReporter = null)
        {
            if (!WasRegionsFileNewlySeeded || LocationRegions.Count == 0)
            {
                return;
            }

            List<LocationFavourite> starterFavourites =
            [
                new LocationFavourite { Name = "Orbx - PNW", Regions = ["Orbx - Pacific Northwest"] },
                new LocationFavourite { Name = "Orbx - PFJ", Regions = ["Orbx - Pacific Fjords"] },
                new LocationFavourite { Name = "Orbx - SAK", Regions = ["Orbx - Southern Alaska"] },
                new LocationFavourite
                {
                    Name = "Orbx - PNW + PFJ + SAK",
                    Regions = ["Orbx - Pacific Northwest", "Orbx - Pacific Fjords", "Orbx - Southern Alaska"]
                },
                new LocationFavourite { Name = "Orbx - TE NorCal", Regions = ["Orbx - TrueEarth US Northern California"] },
                new LocationFavourite { Name = "Orbx - TE SoCal", Regions = ["Orbx - TrueEarth US Southern California"] },
                new LocationFavourite
                {
                    Name = "Orbx - TE California (All)",
                    Regions = ["Orbx - TrueEarth US Northern California", "Orbx - TrueEarth US Southern California"]
                },
                new LocationFavourite { Name = "Just Flight - VFR UK Vol 1", Regions = ["Just Flight - VFR UK Vol 1 (Southern England & South Wales)"] },
                new LocationFavourite { Name = "Just Flight - VFR UK Vol 2", Regions = ["Just Flight - VFR UK Vol 2 (Central England & North Wales)"] },
                new LocationFavourite { Name = "Just Flight - VFR UK Vol 3", Regions = ["Just Flight - VFR UK Vol 3 (Northern England)"] },
                new LocationFavourite { Name = "Just Flight - VFR UK Vol 4", Regions = ["Just Flight - VFR UK Vol 4 (Scotland)"] },
                new LocationFavourite
                {
                    Name = "Just Flight - VFR UK (All)",
                    Regions =
                    [
                        "Just Flight - VFR UK Vol 1 (Southern England & South Wales)",
                        "Just Flight - VFR UK Vol 2 (Central England & North Wales)",
                        "Just Flight - VFR UK Vol 3 (Northern England)",
                        "Just Flight - VFR UK Vol 4 (Scotland)"
                    ]
                }
            ];

            bool addedAny = false;
            foreach (LocationFavourite starter in starterFavourites)
            {
                if (!LocationFavourites.Any(f => string.Equals(f.Name, starter.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    LocationFavourites.Add(starter);
                    addedAny = true;
                }
            }

            if (addedAny)
            {
                await SaveLocationFavouritesAsync(progressReporter);
            }
        }

        /// <summary>
        /// Gets a sorted list of available region names prefixed with "None".
        /// </summary>
        /// <returns>A list of region names for UI dropdown binding.</returns>
        internal List<string> GetRegionNames()
        {
            List<string> names = [.. LocationRegions
                .Select(r => r.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order()];

            names.Insert(0, "None");
            return names;
        }

        /// <summary>
        /// Resolves the active favourite's selected region names into loaded <see cref="LocationRegion"/> polygon objects.
        /// </summary>
        /// <returns>A list of resolved <see cref="LocationRegion"/> objects.</returns>
        internal List<LocationRegion> GetSelectedRegions()
        {
            LocationFavourite current = GetCurrentLocationFavourite();
            if (current.Regions is null || current.Regions.Count == 0 || current.Regions.Contains("None"))
            {
                return [];
            }

            List<LocationRegion> resolved = [];
            foreach (string regionName in current.Regions)
            {
                LocationRegion? match = LocationRegions.FirstOrDefault(r => string.Equals(r.Name, regionName, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    resolved.Add(match);
                }
            }

            return resolved;
        }

        /// <summary>
        /// Loads the list of location favourites from a file stored in JSON format asynchronously.
        /// It first attempts to load a local user-created version. If the local file does not exist,
        /// or if it contains an empty list, it falls back to a non-empty embedded resource.
        /// </summary>
        /// <param name="progressReporter">Optional. Can be <see langword="null"/> if progress or error reporting to the UI is not required.</param>
        /// <returns>A task that returns <see langword="true"/> if location favourites were successfully loaded, <see langword="false"/> otherwise.</returns>
        internal async Task<bool> LoadLocationFavouritesAsync(IProgress<string>? progressReporter = null)
        {
            LocationFavourites = [];
            bool needsFallback = false;

            try
            {
                await _logger.InfoAsync($"Attempting to load location favourites from local file: {_favouritesFilePath}");
                var (success, data) = await _cacheManager.TryDeserializeFromFileAsync<List<LocationFavourite>>(_favouritesFilePath);

                if (success && data?.Count > 0)
                {
                    LocationFavourites = data;
                }
                else
                {
                    const string warningMessage = "Local favourites file was missing, empty, or invalid. Falling back to embedded resource.";
                    await _logger.WarningAsync(warningMessage);
                    progressReporter?.Report(warningMessage);
                    needsFallback = true;
                }
            }
            catch (Exception ex)
            {
                string errorMessage = $"An error occurred while processing local favourites file: {ex.Message}";
                await _logger.ErrorAsync(errorMessage, ex);
                progressReporter?.Report($"ERROR: {errorMessage}");
                needsFallback = true;
            }

            if (needsFallback)
            {
                var (resSuccess, resData) = await _fileOps.TryDeserializeJsonFromResourceAsync<List<LocationFavourite>>("Text.LocationFavouritesJSON.txt", null, progressReporter);

                if (resSuccess && resData?.Count > 0)
                {
                    LocationFavourites = resData;
                    await _logger.InfoAsync("Successfully loaded location favourites from embedded resource.");
                }
                else
                {
                    LocationFavourites = [new LocationFavourite() { Name = DefaultFavouriteName }];
                    CurrentLocationFavouriteIndex = 0;
                }
            }

            if (LocationFavourites?.Count > 0)
            {
                foreach (LocationFavourite fav in LocationFavourites)
                {
                    if (fav.Countries is null || fav.Countries.Count == 0) fav.Countries = ["None"];
                    if (fav.States is null || fav.States.Count == 0) fav.States = ["None"];
                    if (fav.Cities is null || fav.Cities.Count == 0) fav.Cities = ["None"];
                    if (fav.Regions is null || fav.Regions.Count == 0) fav.Regions = ["None"];
                }

                if (!LocationFavourites.Any(f => string.Equals(f?.Name, DefaultFavouriteName, StringComparison.OrdinalIgnoreCase)))
                {
                    LocationFavourites.Insert(0, new LocationFavourite() { Name = DefaultFavouriteName });
                }

                await _logger.InfoAsync($"Successfully loaded {LocationFavourites.Count} location favourites.");
                progressReporter?.Report($"Location favourites loaded ({LocationFavourites.Count} entries).");
                return true;
            }
            else
            {
                const string warningMessage = "All attempts to load a valid list of location favourites failed. Default item inserted.";
                await _logger.WarningAsync(warningMessage);
                progressReporter?.Report(warningMessage);
                LocationFavourites = [new LocationFavourite() { Name = DefaultFavouriteName }];
                CurrentLocationFavouriteIndex = 0;
                return false;
            }
        }

        /// <summary>
        /// Saves the current list of location favourites to a file in JSON format using CacheManager.
        /// The save operation is skipped if the list is empty to prevent overwriting a valid file.
        /// </summary>
        /// <param name="progressReporter">Optional. Can be <see langword="null"/> if progress or error reporting to the UI is not required.</param>
        internal async Task SaveLocationFavouritesAsync(IProgress<string>? progressReporter = null)
        {
            if (LocationFavourites == null || LocationFavourites.Count == 0)
            {
                const string warningMessage = "Location favourites list is empty. Save operation aborted to prevent data loss.";
                await _logger.WarningAsync(warningMessage);
                progressReporter?.Report(warningMessage);
                return;
            }
            try
            {
                bool success = await _cacheManager.TrySerializeToFileAsync(LocationFavourites, _favouritesFilePath);

                if (success)
                {
                    await _logger.InfoAsync($"Successfully saved {LocationFavourites.Count} location favourites to '{_favouritesFilePath}'.");
                    progressReporter?.Report($"Location favourites saved ({LocationFavourites.Count} entries).");
                }
                else
                {
                    await _logger.ErrorAsync("Failed to save location favourites.");
                    progressReporter?.Report("ERROR: Failed to save location favourites. See log for details.");
                }
            }
            catch (Exception ex)
            {
                await _logger.ErrorAsync($"Failed to save location favourites. Details: {ex.Message}", ex);
                progressReporter?.Report($"ERROR: Failed to save location favourites: {ex.Message}");
            }
        }

        /// <summary>
        /// Adds a new location favourite to the list.
        /// </summary>
        /// <param name="name">The name for the new <see cref="LocationFavourite"/> to be added.</param>
        internal void AddLocationFavourite(string name)
        {
            LocationFavourite deepCopyFav = new(LocationFavourites[CurrentLocationFavouriteIndex])
            {
                Name = name
            };
            LocationFavourites.Add(deepCopyFav);

            CurrentLocationFavouriteIndex = LocationFavourites.Count - 1;
        }

        /// <summary>
        /// Deletes a location favourite from the list and adjusts the current index.
        /// </summary>
        /// <param name="deleteLocationFavouriteName">The name of the <see cref="LocationFavourite"/> to be deleted.</param>
        /// <returns>The name of the zero index <see cref="LocationFavourites"/> location favourite.</returns>
        internal string DeleteLocationFavourite(string deleteLocationFavouriteName)
        {
            if (deleteLocationFavouriteName.Equals(DefaultFavouriteName, StringComparison.OrdinalIgnoreCase))
            {
                return LocationFavourites[CurrentLocationFavouriteIndex].Name;
            }

            if (LocationFavourites.Count > 1)
            {
                LocationFavourite? deleteLocationFavourite = LocationFavourites.Find(favourite => string.Equals(favourite.Name, deleteLocationFavouriteName, StringComparison.OrdinalIgnoreCase));
                if (deleteLocationFavourite != null)
                {
                    LocationFavourites.Remove(deleteLocationFavourite);
                    CurrentLocationFavouriteIndex = 0;
                }
            }
            return LocationFavourites[CurrentLocationFavouriteIndex].Name;
        }

        /// <summary>
        /// Updates the current location favourite with a new name if that name has not already been used.
        /// </summary>
        /// <param name="newLocationFavouriteName">The new location favourite name.</param>
        /// <returns>The replaced current location favourite name.</returns>
        internal string UpdateLocationFavouriteName(string newLocationFavouriteName)
        {
            string oldLocationFavouriteName = LocationFavourites[CurrentLocationFavouriteIndex].Name;

            if (oldLocationFavouriteName.Equals(DefaultFavouriteName, StringComparison.OrdinalIgnoreCase))
            {
                return oldLocationFavouriteName;
            }

            if (LocationFavourites.FindAll(favourite => favourite.Name == newLocationFavouriteName).Count == 0)
                LocationFavourites[CurrentLocationFavouriteIndex].Name = newLocationFavouriteName;

            return oldLocationFavouriteName;
        }

        /// <summary>
        /// Gets a sorted list of the location favourite names.
        /// </summary>
        /// <returns>Sorted list of the location favourite names.</returns>
        internal List<string> GetLocationFavouriteNames()
        {
            if (LocationFavourites.Count == 0) return [];

            LocationFavourite currentSelected = GetCurrentLocationFavourite();

            LocationFavourites = [.. LocationFavourites.OrderBy(f => f.Name)];

            int newIndex = LocationFavourites.IndexOf(currentSelected);
            CurrentLocationFavouriteIndex = Math.Max(0, newIndex);

            return [.. LocationFavourites.Select(f => f.Name)];
        }

        /// <summary>
        /// Reset <see cref="CurrentLocationFavouriteIndex"/> to the instance of <see cref="LocationFavourite"/> with name.
        /// </summary>
        /// <param name="name">The name of the instance to set as active.</param>
        internal void ChangeCurrentLocationFavouriteIndex(string name)
        {
            int index = LocationFavourites.FindIndex(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (index != -1)
            {
                CurrentLocationFavouriteIndex = index;
            }
        }

        /// <summary>
        /// Get the <see cref="CurrentLocationFavouriteIndex"/> instance in <see cref="LocationFavourites"/>
        /// </summary>
        /// <returns>The <see cref="CurrentLocationFavouriteIndex"/> instance in <see cref="LocationFavourites"/>.</returns>
        internal LocationFavourite GetCurrentLocationFavourite()
        {
            if (CurrentLocationFavouriteIndex < 0 || CurrentLocationFavouriteIndex >= LocationFavourites.Count)
            {
                CurrentLocationFavouriteIndex = 0;
            }
            return LocationFavourites[CurrentLocationFavouriteIndex];
        }

        /// <summary>
        /// Adds a filter string to one of Country/State/City for <see cref="CurrentLocationFavouriteIndex"/> in
        /// <see cref="LocationFavourites"/>.
        /// </summary>
        /// <param name="locationType">Which of Country/State/City to add to.</param>
        /// <param name="locationValue">The filter string to be added.</param>
        internal void AddFilterValueToLocationFavourite(string locationType, string locationValue)
        {
            if (LocationFavourites[CurrentLocationFavouriteIndex].Name.Equals(DefaultFavouriteName, StringComparison.OrdinalIgnoreCase) && locationValue != "None")
            {
                return;
            }

            if (locationValue == "None")
            {
                ClearLocationFavouriteList(locationType);
                AddToLocationFavouriteList(locationType, "None");
            }
            else
            {
                AddToLocationFavouriteList(locationType, locationValue);
                DeleteFromLocationFavouriteList(locationType, "None");
            }
        }

        /// <summary>
        /// Deletes filter string from one of Country/State/City for <see cref="CurrentLocationFavouriteIndex"/> in
        /// <see cref="LocationFavourites"/>.
        /// </summary>
        /// <param name="locationType">Which of Country/State/City to delete from.</param>
        /// <param name="locationValue">The filter string to be deleted.</param>
        internal void DeleteFilterValueFromLocationFavourite(string locationType, string locationValue)
        {
            if (locationValue == "None")
            {
                return;
            }

            DeleteFromLocationFavouriteList(locationType, locationValue);
        }

        /// <summary>
        /// Gets a filter string to display in the Country/State/City/Region fields on the General tab of form.
        /// </summary>
        /// <param name="locationType">Which of Country/State/City/Region fields the display filter value is for.</param>
        /// <returns>The Country/State/City/Region field display filter value.</returns>
        internal string GetLocationFavouriteDisplayFilterValue(string locationType)
        {
            var current = GetCurrentLocationFavourite();
            return locationType switch
            {
                "Country" => current.Countries.FirstOrDefault() ?? "None",
                "State" => current.States.FirstOrDefault() ?? "None",
                "City" => current.Cities.FirstOrDefault() ?? "None",
                _ => current.Regions.FirstOrDefault() ?? "None"
            };
        }

        /// <summary>
        /// Builds a compact single-line summary of active location filters tailored to the summary text box width.
        /// </summary>
        /// <param name="font">The font used by the target text box.</param>
        /// <param name="maxWidth">The available client width in pixels of the target text box.</param>
        /// <returns>A compact summary string such as "All Locations", a single location name, or a shortened multi-location summary.</returns>
        internal string GetLocationFavouriteSummaryDisplay(Font font, int maxWidth)
        {
            var current = GetCurrentLocationFavourite();
            List<string> activeFilters = [.. current.Countries
                .Concat(current.States)
                .Concat(current.Cities)
                .Concat(current.Regions)
                .Where(v => !string.IsNullOrWhiteSpace(v) && !string.Equals(v, "None", StringComparison.OrdinalIgnoreCase))];

            if (activeFilters.Count == 0)
            {
                return "All Locations";
            }

            if (activeFilters.Count == 1)
            {
                return UIHelpers.TruncateTextForDisplay(activeFilters[0], font, maxWidth);
            }

            string joined = string.Join(", ", activeFilters);
            if (TextRenderer.MeasureText(joined, font).Width <= maxWidth)
            {
                return joined;
            }

            string suffix = $" (+{activeFilters.Count - 1})";
            int suffixWidth = TextRenderer.MeasureText(suffix, font).Width;
            int remainingWidth = Math.Max(0, maxWidth - suffixWidth);
            string firstPart = UIHelpers.TruncateTextForDisplay(activeFilters[0], font, remainingWidth);
            return firstPart + suffix;
        }

        /// <summary>
        /// Combines the Country/State/City/Region location filters into a single string for display using a tooltip.
        /// </summary>
        /// <returns>Country/State/City/Region location filters combined into a single string.</returns>
        internal string SetTextBoxGeneralLocationFilters()
        {
            var current = GetCurrentLocationFavourite();
            return $"Countries = \"{SetTextBoxGeneralLocationFilter(current.Countries)}\" \n" +
                   $"States = \"{SetTextBoxGeneralLocationFilter(current.States)}\" \n" +
                   $"Cities = \"{SetTextBoxGeneralLocationFilter(current.Cities)}\" \n" +
                   $"Regions = \"{SetTextBoxGeneralLocationFilter(current.Regions)}\"";
        }

        /// <summary>
        /// Adds a filter string to one of Country/State/City/Region for <see cref="CurrentLocationFavouriteIndex"/> in
        /// <see cref="LocationFavourites"/>.
        /// </summary>
        /// <param name="locationType">Which of Country/State/City/Region to add to.</param>
        /// <param name="locationValue">The filter string to be added.</param>
        private void AddToLocationFavouriteList(string locationType, string locationValue)
        {
            switch (locationType)
            {
                case "Country":
                    LocationFavourites[CurrentLocationFavouriteIndex].Countries.Add(locationValue);
                    LocationFavourites[CurrentLocationFavouriteIndex].Countries = [.. LocationFavourites[CurrentLocationFavouriteIndex].Countries.Distinct().Order()];
                    break;
                case "State":
                    LocationFavourites[CurrentLocationFavouriteIndex].States.Add(locationValue);
                    LocationFavourites[CurrentLocationFavouriteIndex].States = [.. LocationFavourites[CurrentLocationFavouriteIndex].States.Distinct().Order()];
                    break;
                case "City":
                    LocationFavourites[CurrentLocationFavouriteIndex].Cities.Add(locationValue);
                    LocationFavourites[CurrentLocationFavouriteIndex].Cities = [.. LocationFavourites[CurrentLocationFavouriteIndex].Cities.Distinct().Order()];
                    break;
                default:
                    LocationFavourites[CurrentLocationFavouriteIndex].Regions.Add(locationValue);
                    LocationFavourites[CurrentLocationFavouriteIndex].Regions = [.. LocationFavourites[CurrentLocationFavouriteIndex].Regions.Distinct().Order()];
                    break;
            }
        }

        /// <summary>
        /// Clears a filter string list for one of Country/State/City/Region for <see cref="CurrentLocationFavouriteIndex"/> in
        /// <see cref="LocationFavourites"/>.
        /// </summary>
        /// <param name="locationType">Which Country/State/City/Region filter string list to clear.</param>
        private void ClearLocationFavouriteList(string locationType)
        {
            switch (locationType)
            {
                case "Country":
                    LocationFavourites[CurrentLocationFavouriteIndex].Countries.Clear();
                    break;
                case "State":
                    LocationFavourites[CurrentLocationFavouriteIndex].States.Clear();
                    break;
                case "City":
                    LocationFavourites[CurrentLocationFavouriteIndex].Cities.Clear();
                    break;
                default:
                    LocationFavourites[CurrentLocationFavouriteIndex].Regions.Clear();
                    break;
            }
        }

        /// <summary>
        /// Deletes filter string from one of Country/State/City/Region for <see cref="CurrentLocationFavouriteIndex"/> in
        /// <see cref="LocationFavourites"/>.
        /// </summary>
        /// <param name="locationType">Which of Country/State/City/Region to delete from.</param>
        /// <param name="locationValue">The filter string to be deleted.</param>
        private void DeleteFromLocationFavouriteList(string locationType, string locationValue)
        {
            List<string> filterList = locationType switch
            {
                "Country" => LocationFavourites[CurrentLocationFavouriteIndex].Countries,
                "State" => LocationFavourites[CurrentLocationFavouriteIndex].States,
                "City" => LocationFavourites[CurrentLocationFavouriteIndex].Cities,
                _ => LocationFavourites[CurrentLocationFavouriteIndex].Regions,
            };
            filterList.Remove(locationValue);
            if (filterList.Count == 0)
                AddToLocationFavouriteList(locationType, "None");
        }

        /// <summary>
        /// Combines one of Country/State/City location filters into a single string for display.
        /// </summary>
        /// <param name="locationFilterStrings">The list of location filter strings to be combined.</param>
        /// <returns>One of Country/State/City location filters combined into a single string.</returns>
        private static string SetTextBoxGeneralLocationFilter(List<string> locationFilterStrings)
        {
            return string.Join(", ", locationFilterStrings);
        }

        #endregion

        /// <summary>
        /// Populates the UILists with data from the RunwaySearcher.
        /// </summary>
        internal void PopulateUiLists()
        {
            UILists.States = _searcher.GetRunwayStates();
            UILists.Cities = _searcher.GetRunwayCities();
            UILists.Countries = _searcher.GetRunwayCountries();
            UILists.IcaoRunwayNumbers = GetIcaoRunwayNumbers();
        }

        /// <summary>
        /// Gets a list of ICAO IDs with their corresponding runway Numbers, formatting them
        /// as "ICAOId (Number)" or just "ICAOId" if the runway Number is empty.
        /// </summary>
        /// <returns>A list of formatted ICAO and runway Numbers.</returns>
        internal List<string> GetIcaoRunwayNumbers()
        {
            return [.. _searcher.GetAllRunways().Select(RunwayUtils.FormatRunwayIcaoString)];
        }
    }
}