using System.Text.Json.Serialization;

namespace P3D_Scenario_Generator.Runways
{
    /// <summary>
    /// Represents a latitude/longitude vertex defining part of a geographic region polygon.
    /// </summary>
    internal sealed class RegionVertex
    {
        [JsonInclude]
        public double Lat { get; set; }

        [JsonInclude]
        public double Lon { get; set; }
    }

    /// <summary>
    /// Represents a named geographic region defined by a closed polygon of latitude/longitude vertices.
    /// </summary>
    internal sealed class LocationRegion
    {
        private bool _boundsComputed;
        private double _minLat;
        private double _maxLat;
        private double _minUnwrappedLon;
        private double _maxUnwrappedLon;
        private double _refLon;
        private double[] _unwrappedLons = [];

        [JsonInclude]
        public string Name { get; set; } = string.Empty;

        [JsonInclude]
        public List<RegionVertex> Vertices { get; set; } = [];

        /// <summary>
        /// Precomputes the unwrapped bounding box and vertex longitudes for fast point-in-polygon checks.
        /// </summary>
        internal void EnsureBoundsComputed()
        {
            if (_boundsComputed)
            {
                return;
            }

            if (Vertices is null || Vertices.Count < 3)
            {
                _boundsComputed = true;
                _unwrappedLons = [];
                return;
            }

            _refLon = Vertices[0].Lon;
            _unwrappedLons = new double[Vertices.Count];
            _minLat = double.MaxValue;
            _maxLat = double.MinValue;
            _minUnwrappedLon = double.MaxValue;
            _maxUnwrappedLon = double.MinValue;

            for (int i = 0; i < Vertices.Count; i++)
            {
                double lat = Vertices[i].Lat;
                double unwrappedLon = UnwrapLon(Vertices[i].Lon, _refLon);
                _unwrappedLons[i] = unwrappedLon;

                if (lat < _minLat) _minLat = lat;
                if (lat > _maxLat) _maxLat = lat;
                if (unwrappedLon < _minUnwrappedLon) _minUnwrappedLon = unwrappedLon;
                if (unwrappedLon > _maxUnwrappedLon) _maxUnwrappedLon = unwrappedLon;
            }

            _boundsComputed = true;
        }

        /// <summary>
        /// Determines whether the specified geographic coordinate falls inside this region polygon.
        /// </summary>
        /// <param name="lat">The latitude in decimal degrees.</param>
        /// <param name="lon">The longitude in decimal degrees.</param>
        /// <returns><see langword="true"/> if the point lies inside the polygon; otherwise, <see langword="false"/>.</returns>
        internal bool Contains(double lat, double lon)
        {
            EnsureBoundsComputed();

            if (_unwrappedLons.Length < 3)
            {
                return false;
            }

            if (lat < _minLat || lat > _maxLat)
            {
                return false;
            }

            double testLon = UnwrapLon(lon, _refLon);
            if (testLon < _minUnwrappedLon || testLon > _maxUnwrappedLon)
            {
                return false;
            }

            bool inside = false;
            int count = Vertices.Count;

            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double latI = Vertices[i].Lat;
                double lonI = _unwrappedLons[i];
                double latJ = Vertices[j].Lat;
                double lonJ = _unwrappedLons[j];

                bool intersects = ((latI > lat) != (latJ > lat)) &&
                                  (testLon < ((lonJ - lonI) * (lat - latI) / (latJ - latI)) + lonI);

                if (intersects)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        private static double UnwrapLon(double lon, double refLon)
        {
            double delta = lon - refLon;
            while (delta > 180.0) delta -= 360.0;
            while (delta < -180.0) delta += 360.0;
            return refLon + delta;
        }
    }
}

