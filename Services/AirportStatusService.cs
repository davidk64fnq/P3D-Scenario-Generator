using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace P3D_Scenario_Generator.Services
{
    /// <summary>
    /// Loads bundled and user-override airport status lists to identify closed or ghost strips
    /// during runway catalog construction.
    /// </summary>
    /// <param name="logger">The application logger instance.</param>
    /// <param name="fileOps">The centralized file operations service.</param>
    internal sealed class AirportStatusService(Logger logger, FileOps fileOps)
    {
        private const string EmbeddedResourceName = "JSON.airport_status.json";
        private const string OverrideFileName = "airport_status.json";
        private const string UsCountryName = "United States";

        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly Logger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        private readonly FileOps _fileOps = fileOps ?? throw new ArgumentNullException(nameof(fileOps));

        private readonly HashSet<string> _activeUsIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _closedIds = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets a deterministic signature representing the embedded status dataset and any local user override file.
        /// </summary>
        internal string StatusSignature { get; private set; } = string.Empty;

        /// <summary>
        /// Loads the embedded airport status snapshot and merges any user override file from AppData.
        /// </summary>
        /// <param name="progressReporter">Optional progress reporter for UI status updates.</param>
        /// <returns>A task representing the asynchronous initialization operation.</returns>
        internal async Task InitializeAsync(IProgress<string>? progressReporter = null)
        {
            _activeUsIds.Clear();
            _closedIds.Clear();

            byte[] embeddedBytes = [];
            byte[] overrideBytes = [];

            var (resSuccess, resStream) = await _fileOps.TryGetResourceStreamAsync(EmbeddedResourceName, progressReporter);
            if (resSuccess && resStream is not null)
            {
                using (resStream)
                using (MemoryStream ms = new())
                {
                    await resStream.CopyToAsync(ms);
                    embeddedBytes = ms.ToArray();
                }

                AirportStatusSnapshot? embeddedSnapshot = TryDeserializeSnapshot(embeddedBytes, "embedded resource");
                if (embeddedSnapshot is not null)
                {
                    ApplySnapshot(embeddedSnapshot);
                }
            }
            else
            {
                await _logger.WarningAsync($"Embedded airport status resource '{EmbeddedResourceName}' was not found. External closed-strip filtering will be skipped.");
            }

            string dataDirectory = await FileOps.GetApplicationDataDirectoryAsync();
            string overridePath = Path.Combine(dataDirectory, OverrideFileName);

            if (FileOps.FileExists(overridePath))
            {
                var (readSuccess, fileBytes) = await _fileOps.TryReadAllBytesAsync(overridePath, progressReporter);
                if (readSuccess && fileBytes is not null)
                {
                    overrideBytes = fileBytes;
                    AirportStatusSnapshot? overrideSnapshot = TryDeserializeSnapshot(overrideBytes, overridePath);
                    if (overrideSnapshot is not null)
                    {
                        ApplySnapshot(overrideSnapshot);
                        await _logger.InfoAsync($"Applied user airport status overrides from '{overridePath}'.");
                    }
                }
            }

            StatusSignature = ComputeSignature(embeddedBytes, overrideBytes);
            await _logger.InfoAsync($"AirportStatusService initialized: {_activeUsIds.Count} active US IDs, {_closedIds.Count} closed IDs.");
        }

        /// <summary>
        /// Determines whether an airport should be excluded as closed or an unverified legacy US ghost strip.
        /// </summary>
        /// <param name="icaoId">The airport identifier from runways.xml.</param>
        /// <param name="country">The airport country string from runways.xml.</param>
        /// <returns><see langword="true"/> if the airport is closed or absent from the active US list; otherwise, <see langword="false"/>.</returns>
        internal bool IsAirportClosed(string icaoId, string country)
        {
            if (string.IsNullOrWhiteSpace(icaoId))
            {
                return false;
            }

            string normalizedId = icaoId.Trim();

            if (_closedIds.Contains(normalizedId))
            {
                return true;
            }

            if (string.Equals(country?.Trim(), UsCountryName, StringComparison.OrdinalIgnoreCase) &&
                _activeUsIds.Count > 0 &&
                !_activeUsIds.Contains(normalizedId))
            {
                return true;
            }

            return false;
        }

        private AirportStatusSnapshot? TryDeserializeSnapshot(byte[] jsonBytes, string sourceLabel)
        {
            if (jsonBytes.Length == 0)
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<AirportStatusSnapshot>(jsonBytes, _jsonOptions);
            }
            catch (Exception ex)
            {
                _ = _logger.ErrorAsync($"AirportStatusService: Failed to parse airport status JSON from '{sourceLabel}'.", ex);
                return null;
            }
        }

        private void ApplySnapshot(AirportStatusSnapshot snapshot)
        {
            if (snapshot.ReplaceDefaults)
            {
                _activeUsIds.Clear();
                _closedIds.Clear();
            }

            if (snapshot.ClosedIds is not null)
            {
                foreach (string id in snapshot.ClosedIds)
                {
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        string trimmed = id.Trim();
                        _closedIds.Add(trimmed);
                        _activeUsIds.Remove(trimmed);
                    }
                }
            }

            if (snapshot.ActiveUsIds is not null)
            {
                foreach (string id in snapshot.ActiveUsIds)
                {
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        string trimmed = id.Trim();
                        _activeUsIds.Add(trimmed);
                        _closedIds.Remove(trimmed);
                    }
                }
            }
        }

        private static string ComputeSignature(byte[] embeddedBytes, byte[] overrideBytes)
        {
            using IncrementalHash sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            sha256.AppendData(embeddedBytes);
            sha256.AppendData([0xFF]);
            sha256.AppendData(overrideBytes);
            return Convert.ToHexString(sha256.GetHashAndReset());
        }

        private sealed class AirportStatusSnapshot
        {
            [JsonPropertyName("replaceDefaults")]
            public bool ReplaceDefaults { get; set; }

            [JsonPropertyName("activeUsIds")]
            public List<string>? ActiveUsIds { get; set; }

            [JsonPropertyName("closedIds")]
            public List<string>? ClosedIds { get; set; }
        }
    }
}

