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
    }
}
