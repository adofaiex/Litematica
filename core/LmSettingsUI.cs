using System;
using System.Collections.Generic;
using Litematica.UI;
using UnityEngine;
using static Litematica.UI.IridiumLayout;

namespace Litematica
{
    /// <summary>
    /// Settings panel drawn inside the loader's settings window (UMM: the mod's
    /// page in the mod-manager UI). IridiumLayout-styled; every change saves
    /// immediately.
    /// </summary>
    public static class LmSettingsUI
    {
        private static SizesGroup.Holder _sizesHolder = new();

        public static void Draw()
        {
            try
            {
                EnsureTexturesAlive();

                var s = Main.Settings;
                var sizes = _sizesHolder.Begin();

                var langs = LmI18n.AvailableLanguages();
                var langSelections = new List<(string, string)>();
                langSelections.Add(("", LmI18n.Get("settings.languageAuto")));
                foreach (var code in langs)
                    langSelections.Add((code, LmI18n.DisplayName(code)));
                var currentLang = s.Language ?? "";

                Render(
                    VBox(
                        ContainerStyle.Padding,
                        null,
                        WithWidthMax(
                            Text($"{BuildInfo.DisplayName} v{Main.Handler?.ModVersion}", TextStyle.Title),
                            Separator(),
                            HBox(
                                ContainerStyle.None,
                                sizes,
                                WidthMax,
                                Align(
                                    0.5,
                                    0,
                                    Text(LmI18n.Get("settings.language"), TextStyle.Normal, WidthMin),
                                    Fill(),
                                    Selector(currentLang, langSelections, code =>
                                    {
                                        s.Language = string.IsNullOrEmpty(code) ? null : code;
                                        LmI18n.ForceReload();
                                    }, ButtonStyle.Element, ButtonStyle.Primary, WidthMin)
                                )
                            ),
                            Separator(),
                            IridiumPreset.SwitchOption(sizes, s.Enabled,
                                v =>
                                {
                                    s.Enabled = v;
                                    BackpackController.ApplyEnabledState();
                                }, "settings.enabled"),
                            Separator(),
                            HBox(
                                ContainerStyle.None,
                                sizes,
                                WidthMax,
                                Align(
                                    0.5,
                                    0,
                                    Text(LmI18n.Get("settings.storagePath"), TextStyle.Normal, WidthMin),
                                    Fill(),
                                    TextField(s.StoragePath ?? "", v =>
                                    {
                                        var trimmed = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
                                        if (trimmed == s.StoragePath) return;
                                        s.StoragePath = trimmed;
                                        BackpackController.ApplyStoragePathSetting();
                                    }, null, ButtonStyle.Element, WidthMin)
                                )
                            ),
                            Separator(),
                            IridiumPreset.IconText(sizes, IconStyle.Information, "settings.hint")
                        )
                    )
                );

                if (GUI.changed)
                    Main.Handler?.SaveSettings(Main.Settings);
            }
            catch (Exception ex)
            {
                Main.Handler?.Error($"[Litematica][Settings] draw failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private static object[] WithWidthMax(params Element[] children)
        {
            var content = new object[children.Length + 1];
            content[0] = WidthMax;
            Array.Copy(children, 0, content, 1, children.Length);
            return content;
        }
    }
}
