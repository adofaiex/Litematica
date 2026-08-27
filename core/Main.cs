namespace Litematica
{
    public static class Main
    {
        public static IHandler Handler { get; private set; } = null!;
        public static Settings Settings { get; private set; } = null!;

        public static bool Initialize(IHandler handler)
        {
            Handler = handler;
            Settings = handler.LoadSettings<Settings>();
            PatchManager.Initialize(BuildInfo.ModId);

            handler.OnToggle += OnToggle;
            handler.OnUpdate += _ => OnGameUpdate();
            handler.OnGUI += LmSettingsUI.Draw;
            handler.OnSaveGUI += () => Handler.SaveSettings(Settings);

            handler.Log($"{BuildInfo.LogPrefix} v{BuildInfo.Version} initialized");
            return true;
        }

        private static void OnGameUpdate()
        {
            if (!Settings.Enabled)
                return;

            // The editor drives per-frame logic via Harmony-patched hooks instead,
            // so the backpack stays tied to the editor's own lifecycle.
        }

        private static void OnToggle(bool value)
        {
            if (value)
            {
                Handler.Log("Mod enabled");
                PatchManager.UpdateAllPatches();
            }
            else
            {
                Handler.Log("Mod disabled");
                PatchManager.UnpatchAll();
            }
        }
    }
}
