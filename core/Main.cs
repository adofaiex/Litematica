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

            // Per-frame mod logic goes here.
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
