using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ADOFAI;
using DG.Tweening;
using UnityEngine;

// ReSharper disable UnusedMember.Global
// ReSharper disable UnusedType.Global
// ReSharper disable InconsistentNaming

namespace Litematica
{
    public static class Patches
    {
        internal const LevelEventType BackpackType = (LevelEventType)9001;
        internal const string BackpackName = "LitematicaBackpack";

        [HarmonyPatch]
        public static class RDUtils_ParseEnum
        {
            internal static MethodBase TargetMethod()
            {
                return AccessTools.Method(typeof(RDUtils), "ParseEnum", null, null)
                    .MakeGenericMethod(new Type[] { typeof(LevelEventType) });
            }

            public static bool Prefix(string str, ref LevelEventType defaultValue, ref LevelEventType __result)
            {
                if (str == BackpackName) { __result = BackpackType; return false; }
                return true;
            }
        }

        [HarmonyPatch(typeof(EditorConstants), "IsSetting")]
        public static class EditorConstants_IsSetting
        {
            public static void Postfix(LevelEventType type, ref bool __result)
            {
                if ((int)type == (int)BackpackType) __result = true;
            }
        }

        [HarmonyPatch(typeof(scnEditor), "Awake")]
        public static class scnEditor_Awake
        {
            public static void Postfix(scnEditor __instance)
            {
                if (!Main.Settings.Enabled) return;
                try { RegisterSettingsInfo(); }
                catch (Exception ex) { Main.Handler?.Error($"[Litematica][Patch] Awake: {ex}"); }
            }
        }

        private static void RegisterSettingsInfo()
        {
            if (GCS.settingsInfo == null || GCS.settingsInfo.ContainsKey(BackpackName)) return;
            GCS.settingsInfo[BackpackName] = new LevelEventInfo
            {
                name = BackpackName,
                type = BackpackType,
                categories = new List<LevelEventCategory>(),
                executionTime = LevelEventExecutionTime.Special,
                propertiesInfo = new Dictionary<string, ADOFAI.PropertyInfo>()
            };
        }

        // --- Init 前注入图标，Init 后创建 UI ---
        [HarmonyPatch(typeof(InspectorPanel), "Init")]
        public static class InspectorPanel_Init
        {
            public static void Prefix()
            {
                if (!Main.Settings.Enabled) return;
                try
                {
                    if (GCS.levelEventIcons != null && !GCS.levelEventIcons.ContainsKey(BackpackType))
                    {
                        var icon = BackpackUi.GetIconSprite();
                        if (icon != null) GCS.levelEventIcons[BackpackType] = icon;
                    }
                }
                catch { }
            }

            public static void Postfix(InspectorPanel __instance)
            {
                if (!Main.Settings.Enabled) return;
                try
                {
                    BackpackController.Attach(ADOBase.editor);
                    BackpackUi.BuildCardsInPanel(__instance);
                }
                catch { }
            }
        }

        // --- ShowPanel: 接管 BackpackType ---
        [HarmonyPatch(typeof(InspectorPanel), "ShowPanel")]
        public static class InspectorPanel_ShowPanel
        {
            public static bool Prefix(InspectorPanel __instance, LevelEventType eventType)
            {
                if (!Main.Settings.Enabled) return true;
                if ((int)eventType != (int)BackpackType) return true;

                try
                {
                    foreach (var p in __instance.panelsList)
                        p.gameObject.SetActive(false);

                    foreach (Transform child in __instance.tabs)
                    {
                        var tab = child.GetComponent<InspectorTab>();
                        if (tab != null)
                            tab.SetSelected((int)tab.levelEventType == (int)BackpackType);
                    }

                    // 找到我们的 PropertiesPanel 并显示
                    foreach (var p in __instance.panelsList)
                    {
                        if (p.levelEventType == (LevelEventType)BackpackType)
                        {
                            p.gameObject.SetActive(true);
                            break;
                        }
                    }

                    __instance.title.text = LmI18n.Get("backpack.tabTitle");
                    __instance.titleCanvas.SetActive(true);
                    __instance.selectedEventType = (LevelEventType)BackpackType;
                    BackpackUi.RefreshCards();
                }
                catch { }

                return false;
            }

            public static void Postfix(InspectorPanel __instance, LevelEventType eventType)
            {
                if (!Main.Settings.Enabled) return;
                if ((int)eventType == (int)BackpackType) return;
                try { BackpackUi.HideBackpackPanel(); }
                catch { }
            }
        }

        // --- OnPointerClick ---
        [HarmonyPatch(typeof(InspectorTab), "OnPointerClick")]
        public static class InspectorTab_OnPointerClick
        {
            public static bool Prefix(InspectorTab __instance)
            {
                if ((int)__instance.levelEventType != (int)BackpackType) return true;

                try
                {
                    var panel = __instance.panel;
                    if (panel == null) return true;

                    if (BackpackUi.IsPanelVisible)
                    {
                        BackpackUi.HideBackpackPanel();
                        panel.selectedEventType = LevelEventType.None;
                        __instance.SetSelected(false);
                    }
                    else
                    {
                        panel.selectedEventType = (LevelEventType)BackpackType;
                        panel.ShowPanel((LevelEventType)BackpackType);
                        __instance.SetSelected(true);
                    }
                }
                catch { }

                return false;
            }
        }

        // --- SetEventTabCycleButtonVisibility (PACL2) ---
        [HarmonyPatch("PACL2.Features.Timeline.TimelineUtil", "SetEventTabCycleButtonVisibility")]
        public static class TimelineUtil_SetEventTabCycleButtonVisibility
        {
            public static bool Prefix(InspectorTab inspectorTab, bool selected, bool showCycleButtons)
            {
                if ((int)inspectorTab.levelEventType != (int)BackpackType) return true;

                inspectorTab.cycleButtons.gameObject.SetActive(false);
                var rect = inspectorTab.GetComponent<RectTransform>();
                rect.DOKill();
                rect.DOSizeDelta(new Vector2(0f, rect.sizeDelta.y), 0.05f).SetUpdate(true);
                float posX = selected ? 0f : 3f;
                rect.DOAnchorPosX(posX, 0.05f).SetUpdate(true);

                float alpha = selected ? 0.7f : 0.45f;
                var colors = inspectorTab.button.colors;
                colors.normalColor = new Color(1f, 1f, 1f, alpha);
                inspectorTab.button.colors = colors;

                inspectorTab.icon.DOKill();
                inspectorTab.icon.DOColor(new Color(1f, 1f, 1f, selected ? 1f : 0.6f), 0.05f).SetUpdate(true);

                return false;
            }
        }

        // --- SetSelected fallback ---
        [HarmonyPatch(typeof(InspectorTab), "SetSelected")]
        public static class InspectorTab_SetSelected
        {
            public static bool Prefix(InspectorTab __instance, bool selected)
            {
                if ((int)__instance.levelEventType != (int)BackpackType) return true;

                __instance.cycleButtons.gameObject.SetActive(false);
                var rect = __instance.GetComponent<RectTransform>();
                rect.DOKill();
                rect.DOSizeDelta(new Vector2(0f, rect.sizeDelta.y), 0.05f).SetUpdate(true);
                float posX = selected ? 0f : 3f;
                rect.DOAnchorPosX(posX, 0.05f).SetUpdate(true);

                float alpha = selected ? 0.7f : 0.45f;
                var colors = __instance.button.colors;
                colors.normalColor = new Color(1f, 1f, 1f, alpha);
                __instance.button.colors = colors;

                __instance.icon.DOKill();
                __instance.icon.DOColor(new Color(1f, 1f, 1f, selected ? 1f : 0.6f), 0.05f).SetUpdate(true);

                return false;
            }
        }

        // --- Update ---
        [HarmonyPatch(typeof(scnEditor), "Update")]
        public static class scnEditor_Update
        {
            private static bool _logged;

            public static void Prefix(scnEditor __instance)
            {
                if (!Main.Settings.Enabled) return;
                try
                {
                    if (!_logged)
                    {
                        _logged = true;
                        Main.Handler?.Log($"{BuildInfo.LogPrefix}[Backpatch] Update patch running!");
                    }
                    if (Input.GetMouseButtonDown(2))
                        Main.Handler?.Log($"{BuildInfo.LogPrefix}[Backpack] MiddleClick in Update! alt={Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)}");
                    BackpackController.Tick(__instance);
                }
                catch (Exception ex) { Main.Handler?.Error($"[Litematica][Patch] Update: {ex}"); }
            }
        }

        // --- HandleMouseActions ---
        [HarmonyPatch(typeof(scnEditor), "HandleMouseActions")]
        public static class scnEditor_HandleMouseActions
        {
            public static bool Prefix(scnEditor __instance)
            {
                if (!Main.Settings.Enabled) return true;
                try { return BackpackController.AllowNativeMouse(__instance); }
                catch { return true; }
            }
        }

        // --- entering play mode cancels the armed projection ---
        [HarmonyPatch(typeof(scnEditor), "Play")]
        public static class scnEditor_Play
        {
            public static void Prefix(scnEditor __instance)
            {
                if (!Main.Settings.Enabled) return;
                try { BackpackController.OnPlayStarted(__instance); }
                catch (Exception ex) { Main.Handler?.Error($"[Litematica][Patch] Play: {ex}"); }
            }
        }

        // --- keep the native Enter/Escape keybinds from double-firing while a
        //     projection is armed (they are consumed by the projection flow) ---
        [HarmonyPatch(typeof(ADOFAI.Editor.EditorKeybindManager), "ExecutePressedActions")]
        public static class EditorKeybindManager_ExecutePressedActions
        {
            public static bool Prefix()
            {
                if (!Main.Settings.Enabled) return true;
                try { return !BackpackController.ShouldSuppressKeybinds; }
                catch { return true; }
            }
        }
    }
}
