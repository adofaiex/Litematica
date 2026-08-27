using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ADOFAI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Litematica
{
    internal static class BackpackController
    {
        private const float ChargeDuration = 1f;
        private static readonly MethodInfo? ObjectsAtMouse = AccessTools.Method(typeof(scnEditor), "ObjectsAtMouse");

        private static scnEditor? _editor;
        private static LmBackpackRuntime? _runtime;
        private static BackpackBlueprint? _armedBlueprint;
        private static LmPlaceholderPreview? _preview;
        private static bool _charging;
        private static bool _suppressPasteClick;
        private static float _chargeStartedAt;
        private static string? _lastLoadedPath;
        private static scrFloor? _previewTarget;

        public static bool IsCharging => _charging;
        public static float ChargeProgress => _charging
            ? Mathf.Clamp01((Time.unscaledTime - _chargeStartedAt) / ChargeDuration)
            : 0f;
        public static BackpackBlueprint? ArmedBlueprint => _armedBlueprint;

        public static void Attach(scnEditor editor)
        {
            if (editor == null)
                return;

            if (_editor != null && _editor != editor)
                ResetForEditor();

            _editor = editor;
            _runtime = editor.GetComponent<LmBackpackRuntime>();
            if (_runtime == null)
                _runtime = editor.gameObject.AddComponent<LmBackpackRuntime>();

            BackpackUi.Attach(editor);
            _lastLoadedPath = null;
        }

        public static void Tick(scnEditor editor)
        {
            if (_editor != editor)
                Attach(editor);

            if (ADOBase.levelPath != _lastLoadedPath)
            {
                _lastLoadedPath = ADOBase.levelPath;
                _armedBlueprint = null;
                _previewTarget = null;
                HidePreview();
                BackpackStore.LoadFor(editor);
                BackpackUi.Refresh(editor);
            }

            if (_armedBlueprint != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    CancelArmedBlueprint(editor);
                }
                else if (_previewTarget != null && Input.GetKeyDown(KeyCode.Return))
                {
                    PasteAfter(editor, _previewTarget, _armedBlueprint);
                }
                else
                {
                    UpdateHoverPreview(editor);
                }
            }
            else if (_preview != null && _preview.IsVisible)
            {
                _preview.Hide();
            }

            BackpackUi.UpdateStatus(editor);
        }

        public static void OnRuntimeDestroyed(LmBackpackRuntime runtime)
        {
            if (_runtime != runtime)
                return;

            BackpackUi.Detach(_editor);
            ResetForEditor();
        }

        public static bool AllowNativeMouse(scnEditor editor)
        {
            try
            {
                if (_editor != editor)
                    Attach(editor);

                if (_suppressPasteClick)
                {
                    if (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0))
                        _suppressPasteClick = false;
                    return false;
                }

                if (_charging)
                    return HandleCharge(editor);

                if (_armedBlueprint != null)
                {
                    if (Input.GetMouseButtonDown(1) && !PointerIsOverUi())
                    {
                        CancelArmedBlueprint(editor);
                        return false;
                    }

                    if (Input.GetMouseButtonDown(0) && !PointerIsOverUi())
                    {
                        var target = FloorAtPointer(editor);
                        if (target != null)
                        {
                            _previewTarget = target;
                            _preview?.ShowFor(target.entryangle, target.transform.position);
                            _suppressPasteClick = true;
                            editor.ShowNotification(LmI18n.Get("backpack.previewHint"), new Color(0.35f, 0.9f, 1f));
                            return false;
                        }
                    }
                }

                bool middleDown = Input.GetMouseButtonDown(2);
                bool alt = IsAltHeld();
                bool overUi = PointerIsOverUi();
                bool canPersist = BackpackStore.CanPersist;
                int selCount = editor.selectedFloors.Count;

                if (middleDown && alt && !overUi && selCount > 0)
                {
                    if (!canPersist)
                    {
                        BackpackStore.LoadFor(editor);
                        canPersist = BackpackStore.CanPersist;
                    }

                    if (canPersist)
                    {
                        Main.Handler?.Log($"{BuildInfo.LogPrefix}[Backpack] Alt+MiddleClick detected, starting charge");
                        _charging = true;
                        _chargeStartedAt = Time.unscaledTime;
                        return false;
                    }
                    else
                    {
                        editor.ShowNotification(LmI18n.Get("backpack.saveLevelFirst"), Color.yellow);
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error)
            {
                Main.Handler?.Error($"{BuildInfo.LogPrefix}[Backpack] input handling failed: {error}");
                ResetCharge();
                return true;
            }
        }

        public static void CaptureCurrentSelection(scnEditor editor)
        {
            if (!BackpackStore.CanPersist)
            {
                editor.ShowNotification(LmI18n.Get("backpack.saveLevelFirst"), Color.yellow);
                return;
            }
            if (editor.selectedFloors.Count == 0)
            {
                editor.ShowNotification(LmI18n.Get("backpack.selectTilesFirst"), Color.yellow);
                return;
            }

            var blueprint = BackpackBlueprint.Capture(editor);
            if (blueprint.Floors.Count == 0)
                return;

            GenerateThumbnail(editor, blueprint);

            BackpackStore.Add(blueprint);
            if (!BackpackStore.Save())
            {
                BackpackStore.Remove(blueprint.Id);
                editor.ShowNotification(LmI18n.Get("backpack.saveFailed"), Color.red);
                return;
            }

            BackpackUi.Select(editor, blueprint.Id);
            BackpackUi.Refresh(editor);
            editor.ShowNotification(LmI18n.GetF("backpack.captured", blueprint.Floors.Count), new Color(0.35f, 1f, 0.72f));
        }

        public static void Arm(scnEditor editor, string blueprintId)
        {
            var blueprint = BackpackStore.Find(blueprintId);
            if (blueprint == null)
                return;

            _armedBlueprint = blueprint;
            _previewTarget = null;
            if (_preview == null)
                _preview = LmPlaceholderPreview.TryCreate(blueprint, _runtime != null ? _runtime.transform : editor.transform);
            BackpackUi.Select(editor, blueprint.Id);
            BackpackUi.UpdateStatus(editor);
            editor.ShowNotification(LmI18n.GetF("backpack.armed", blueprint.Name), new Color(0.35f, 0.9f, 1f));
        }

        public static void CancelArmedBlueprint(scnEditor editor)
        {
            if (_armedBlueprint == null)
                return;

            _armedBlueprint = null;
            _previewTarget = null;
            HidePreview();
            BackpackUi.UpdateStatus(editor);
            editor.ShowNotification(LmI18n.Get("backpack.cancelled"));
        }

        public static void Rename(scnEditor editor, string? blueprintId, string? name)
        {
            var blueprint = BackpackStore.Find(blueprintId);
            var trimmed = name?.Trim();
            if (blueprint == null || string.IsNullOrEmpty(trimmed))
                return;

            blueprint.Name = trimmed.Length > 64 ? trimmed.Substring(0, 64) : trimmed;
            if (!BackpackStore.Save())
            {
                editor.ShowNotification(LmI18n.Get("backpack.saveFailed"), Color.red);
                return;
            }

            BackpackUi.Refresh(editor);
        }

        public static void Delete(scnEditor editor, string? blueprintId)
        {
            var blueprint = BackpackStore.Find(blueprintId);
            if (blueprint == null)
                return;

            if (!BackpackStore.Remove(blueprint.Id))
                return;
            if (!BackpackStore.Save())
            {
                BackpackStore.Add(blueprint);
                editor.ShowNotification(LmI18n.Get("backpack.saveFailed"), Color.red);
                return;
            }

            if (_armedBlueprint?.Id == blueprint.Id)
            {
                _armedBlueprint = null;
                _previewTarget = null;
                HidePreview();
            }
            BackpackUi.Select(editor, null);
            BackpackUi.Refresh(editor);
            editor.ShowNotification(LmI18n.Get("backpack.deleted"));
        }

        public static void DrawChargeOverlay()
        {
            if (!_charging || Event.current.type != EventType.Repaint)
                return;

            BackpackUi.DrawChargeRing(ChargeProgress);
        }

        private static bool HandleCharge(scnEditor editor)
        {
            if (Input.GetMouseButtonUp(2))
            {
                var charged = ChargeProgress >= 1f;
                ResetCharge();
                if (charged)
                    CaptureCurrentSelection(editor);
                return false;
            }

            if (!Input.GetMouseButton(2))
            {
                ResetCharge();
                return false;
            }

            return false;
        }

        private static void PasteAfter(scnEditor editor, scrFloor target, BackpackBlueprint blueprint)
        {
            if (blueprint.Floors.Count == 0)
                return;

            try
            {
                var insertionAfter = target.seqID;
                var oldFloorCount = editor.floors.Count;
                var insertedCount = blueprint.Floors.Count;
                var firstInsertedFloor = insertionAfter + 1;
                var finalLastFloor = oldFloorCount - 1 + insertedCount;

                using (new SaveStateScope(editor))
                {
                    ShiftExistingReferences(editor, insertionAfter, insertedCount, oldFloorCount);
                    InsertFloorData(editor, insertionAfter, blueprint.Floors);

                    for (var index = 0; index < blueprint.Floors.Count; index++)
                    {
                        var floor = blueprint.Floors[index];
                        var floorId = firstInsertedFloor + index;
                        foreach (var storedEvent in floor.Events)
                        {
                            var levelEvent = storedEvent.Create(floorId, firstInsertedFloor, finalLastFloor);
                            if (levelEvent != null)
                                editor.events.Add(levelEvent);
                        }
                        foreach (var storedDecoration in floor.Decorations)
                        {
                            var decoration = storedDecoration.Create(floorId, firstInsertedFloor, finalLastFloor);
                            if (decoration != null)
                                editor.decorations.Add(decoration);
                        }
                    }

                    editor.RemakePath();
                    editor.UpdateDecorationObjects();
                    var lastInsertedFloor = firstInsertedFloor + insertedCount - 1;
                    if (firstInsertedFloor >= 0 && lastInsertedFloor < editor.floors.Count)
                        editor.MultiSelectFloors(editor.floors[firstInsertedFloor], editor.floors[lastInsertedFloor], setSelectPoint: true);
                }

                _armedBlueprint = null;
                _previewTarget = null;
                HidePreview();
                BackpackUi.UpdateStatus(editor);
                editor.ShowNotification(LmI18n.GetF("backpack.pasted", blueprint.Floors.Count), new Color(0.35f, 1f, 0.72f));
            }
            catch (Exception error)
            {
                Main.Handler?.Error($"{BuildInfo.LogPrefix}[Backpack] paste failed: {error}");
                editor.ShowNotification(LmI18n.Get("backpack.pasteFailed"), Color.red);
            }
        }

        private static void InsertFloorData(scnEditor editor, int insertionAfter, IReadOnlyList<BackpackFloor> floors)
        {
            if (editor.levelData.isOldLevel)
            {
                var insertionIndex = insertionAfter;
                foreach (var floor in floors)
                {
                    editor.levelData.pathData = editor.levelData.pathData.Insert(insertionIndex, floor.StringDirection.ToString());
                    insertionIndex++;
                }
                return;
            }

            float prevAbsoluteAngle;
            if (insertionAfter >= 0 && insertionAfter < editor.levelData.angleData.Count)
                prevAbsoluteAngle = editor.levelData.angleData[insertionAfter];
            else
                prevAbsoluteAngle = 0f;

            var insertIndex = insertionAfter;
            foreach (var floor in floors)
            {
                float absoluteAngle;
                if (floor.RelativeAngle == 0f && floor.FloatDirection >= 999f)
                {
                    absoluteAngle = 999f;
                }
                else
                {
                    absoluteAngle = prevAbsoluteAngle + floor.RelativeAngle;
                    absoluteAngle = ((absoluteAngle % 360f) + 360f) % 360f;
                    prevAbsoluteAngle = absoluteAngle;
                }
                editor.levelData.angleData.Insert(insertIndex, absoluteAngle);
                insertIndex++;
            }
        }

        private static void ShiftExistingReferences(scnEditor editor, int insertionAfter, int offset, int oldFloorCount)
        {
            foreach (var levelEvent in editor.events)
                ShiftEventReference(levelEvent, insertionAfter, offset, oldFloorCount);
            foreach (var decoration in editor.decorations)
                ShiftEventReference(decoration, insertionAfter, offset, oldFloorCount);
        }

        private static void ShiftEventReference(LevelEvent levelEvent, int insertionAfter, int offset, int oldFloorCount)
        {
            var oldFloorId = levelEvent.floor;
            var finalLastFloor = oldFloorCount - 1 + offset;
            foreach (var property in levelEvent.info.propertiesInfo)
            {
                if (property.Value.type != PropertyType.Tile
                    || !levelEvent.TryGet<Tuple<int, TileRelativeTo>>(property.Key, out var tile)
                    || oldFloorId < 0 && tile.Item2 == TileRelativeTo.ThisTile)
                {
                    continue;
                }

                var targetFloor = scnGame.IDFromTile(tile, oldFloorId, _editor!.floors);
                var shiftedTarget = targetFloor > insertionAfter ? targetFloor + offset : targetFloor;
                var shiftedSource = oldFloorId > insertionAfter ? oldFloorId + offset : oldFloorId;
                var value = tile.Item2 switch
                {
                    TileRelativeTo.ThisTile => shiftedTarget - shiftedSource,
                    TileRelativeTo.Start => shiftedTarget,
                    TileRelativeTo.End => shiftedTarget - finalLastFloor,
                    _ => tile.Item1
                };
                levelEvent[property.Key] = new Tuple<int, TileRelativeTo>(value, tile.Item2);
            }

            if (oldFloorId > insertionAfter)
                levelEvent.floor += offset;
        }

        private static scrFloor? FloorAtPointer(scnEditor editor)
        {
            try
            {
                if (ObjectsAtMouse?.Invoke(editor, null) is not GameObject[] objects)
                    return null;

                foreach (var gameObject in objects)
                {
                    if (gameObject == null)
                        continue;
                    var floor = gameObject.GetComponent<scrFloor>() ?? gameObject.GetComponentInParent<scrFloor>();
                    if (floor != null)
                        return floor;
                }
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] could not identify the tile under the cursor: {error.Message}");
            }
            return null;
        }

        private static bool PointerIsOverUi()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        private static bool IsAltHeld()
        {
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        }

        private static void ResetCharge()
        {
            _charging = false;
            _chargeStartedAt = 0f;
        }

        private static void UpdateHoverPreview(scnEditor editor)
        {
            if (_preview == null || _armedBlueprint == null)
                return;

            var target = PointerIsOverUi() ? null : FloorAtPointer(editor);
            if (target == null)
            {
                if (_previewTarget != null)
                {
                    _preview.ShowFor(_previewTarget.entryangle, _previewTarget.transform.position);
                }
                else if (_preview.IsVisible)
                {
                    _preview.Hide();
                }
                return;
            }

            _previewTarget = target;
            _preview.ShowFor(target.entryangle, target.transform.position);
        }

        private static void HidePreview()
        {
            if (_preview != null)
            {
                _preview.Hide();
            }
        }

        private static void GenerateThumbnail(scnEditor editor, BackpackBlueprint blueprint)
        {
            try
            {
                var selectedFloors = editor.selectedFloors
                    .Where(f => f != null)
                    .OrderBy(f => f.seqID)
                    .ToList();
                if (selectedFloors.Count == 0) return;

                var thumbsDir = BackpackStore.ThumbnailsDirectory;
                if (thumbsDir == null) return;
                Directory.CreateDirectory(thumbsDir);

                const int thumbSize = 256;
                const int previewLayer = 31;

                var rt = new RenderTexture(thumbSize, thumbSize, 16, RenderTextureFormat.ARGB32);
                var camGo = new GameObject("Litematica_ThumbCam");
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false;
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f, 1f);
                cam.cullingMask = 1 << previewLayer;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 50f;
                cam.targetTexture = rt;

                var allRenderers = new List<Renderer>();
                var allTransforms = new List<Transform>();
                var layerBackups = new List<int>();

                Bounds bounds = default;
                bool hasBounds = false;

                foreach (var floor in selectedFloors)
                {
                    floor.GetComponentsInChildren(true, allTransforms);
                    foreach (var t in allTransforms)
                    {
                        layerBackups.Add(t.gameObject.layer);
                        t.gameObject.layer = previewLayer;
                    }

                    floor.GetComponentsInChildren(false, allRenderers);
                    foreach (var r in allRenderers)
                    {
                        if (!r.enabled) continue;
                        if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                        else bounds.Encapsulate(r.bounds);
                    }
                    allRenderers.Clear();
                    allTransforms.Clear();
                }

                if (!hasBounds)
                {
                    RestoreLayers(selectedFloors, previewLayer, layerBackups);
                    UnityEngine.Object.Destroy(camGo);
                    rt.Release();
                    return;
                }

                float extent = Mathf.Max(bounds.extents.x, bounds.extents.y);
                cam.orthographicSize = Mathf.Clamp(extent * 1.5f, 0.5f, 5f);
                cam.transform.position = new Vector3(bounds.center.x, bounds.center.y, -10f);
                cam.Render();

                var activeRT = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(thumbSize, thumbSize, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, thumbSize, thumbSize), 0, 0);
                tex.Apply();
                RenderTexture.active = activeRT;

                var thumbPath = BackpackStore.GetThumbnailPath(blueprint);
                if (thumbPath != null)
                {
                    File.WriteAllBytes(thumbPath, tex.EncodeToPNG());
                    blueprint.ThumbnailPath = thumbPath;
                }

                RestoreLayers(selectedFloors, previewLayer, layerBackups);
                UnityEngine.Object.Destroy(camGo);
                UnityEngine.Object.Destroy(tex);
                rt.Release();
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] thumbnail generation failed: {error.Message}");
            }
        }

        private static void RestoreLayers(IList<scrFloor> floors, int targetLayer, List<int> backups)
        {
            var idx = 0;
            var transforms = new List<Transform>();
            foreach (var floor in floors)
            {
                floor.GetComponentsInChildren(true, transforms);
                foreach (var t in transforms)
                {
                    if (idx < backups.Count && t.gameObject.layer == targetLayer)
                        t.gameObject.layer = backups[idx];
                    idx++;
                }
                transforms.Clear();
            }
        }

        private static void ResetForEditor()
        {
            ResetCharge();
            _suppressPasteClick = false;
            _armedBlueprint = null;
            _previewTarget = null;
            if (_preview != null)
            {
                _preview.Dispose();
                _preview = null;
            }
            _runtime = null;
            _editor = null;
        }
    }
}
