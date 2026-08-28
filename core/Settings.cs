namespace Litematica
{
    /// <summary>
    /// User-visible mod settings.
    /// </summary>
    public class Settings
    {
        public bool Enabled { get; set; } = true;

        /// <summary>Language code override (e.g. "en", "zh"); null = follow game language.</summary>
        public string? Language { get; set; }

        /// <summary>
        /// Directory where the projection store (backpack.json + thumbnails) lives.
        /// Null/empty = the game root's .litematica/projections folder.
        /// </summary>
        public string? StoragePath { get; set; }
    }
}
