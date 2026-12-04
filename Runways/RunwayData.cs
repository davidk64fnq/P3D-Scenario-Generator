namespace P3D_Scenario_Generator.Runways
{
    /// <summary>
    /// A data structure to hold all runway-related data, including the list of runways
    /// and the pre-built KD-tree for efficient searching. This class is designed to be
    /// serialized to a cache file.
    /// </summary>
    [Serializable]
    internal class RunwayData
    {
        internal const int CurrentSchemaVersion = 2;

        /// <summary>
        /// Schema version used to invalidate stale cache files when parsing or filtering rules change.
        /// </summary>
        public int SchemaVersion { get; set; }

        /// <summary>
        /// Signature hash of the airport status dataset used to build this cache.
        /// </summary>
        public string StatusSignature { get; set; } = string.Empty;

        /// <summary>
        /// The complete list of runways loaded from the data source.
        /// </summary>
        public List<RunwayParams> Runways { get; set; } = [];

        /// <summary>
        /// The root node of the KD-tree, built from the Runways list for fast spatial queries.
        /// </summary>
        public KDNode? RunwayTreeRoot { get; set; }
    }

    /// <summary>
    /// Represents a node in the KD-tree, containing a runway and references to its children.
    /// </summary>
    [Serializable]
    internal class KDNode
    {
        /// <summary>
        /// The runway data associated with this node.
        /// </summary>
        public RunwayParams Runway { get; set; } = default!;

        /// <summary>
        /// The left child node of the KD-tree.
        /// </summary>
        public KDNode? Left { get; set; }

        /// <summary>
        /// The right child node of the KD-tree.
        /// </summary>
        public KDNode? Right { get; set; }

        /// <summary>
        /// The axis used for splitting at this node (0 for latitude, 1 for longitude).
        /// </summary>
        public int Axis { get; set; }
    }
}