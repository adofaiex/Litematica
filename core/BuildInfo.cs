namespace Litematica
{
    /// <summary>
    /// Single source of truth for mod metadata. Bump <see cref="Version"/> here;
    /// every csproj picks it up automatically at build time (see
    /// Directory.Build.props) and the loader adapters read these constants for
    /// their own manifests, so no other file needs editing.
    ///
    /// UMM additionally ships a static Info.json manifest next to this repo root;
    /// keep its Id/Version in sync when releasing.
    /// </summary>
    public static class BuildInfo
    {
        public const string ModId = "Litematica";
        public const string DisplayName = "Litematica";
        public const string Author = "adofaiex";
        public const string Description = "Projection mod for ADOFAI.";
        public const string Version = "0.1.0";
        public const string Repository = "https://github.com/adofaiex/Litematica";

        /// <summary>Prefixed tag used in log messages, e.g. "[Litematica][Module]".</summary>
        public const string LogPrefix = $"[{ModId}]";
    }
}
