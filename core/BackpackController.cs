using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ADOFAI;
using GDMiniJSON;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Litematica
{
    internal static class BackpackController
    {
        private const float ChargeDuration = 1f;

        private static scnEditor? _editor;
        private static LmBackpackRuntime? _runtime;
        private static BackpackBlueprint? _armedBlueprint;
        private static LmPlaceholderPreview? _preview;
        private static bool _charging;
        private static float _chargeStartedAt;
        private static string? _lastLoadedPath;
        private static scrFloor? _previewTarget;
        private static float _rotationOffset;
        private static bool _consumedKeybind;

        public static bool IsCharging => _charging;
        public static float ChargeProgress => _charging
            ? Mathf.Clamp01((Time.unscaledTime - _chargeStartedAt) / ChargeDuration)
            : 0f;
        public static BackpackBlueprint? ArmedBlueprint => _armedBlueprint;

        /// <summary>
        /// While a projection is armed, the frame it consumes Enter/Escape must
        /// not also reach the native editor keybinds (CreateArbitraryFloor /
        /// DeselectAll).
        /// </summary>
        public static bool ShouldSuppressKeybinds =>
            (_armedBlueprint != null
                && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape)))
            || _consumedKeybind;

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

            var consumedKeybind = false;

            if (ADOBase.levelPath != _lastLoadedPath)
            {
                _lastLoadedPath = ADOBase.levelPath;
                _armedBlueprint = null;
                _previewTarget = null;
                _rotationOffset = 0f;
                HidePreview();
                BackpackUi.Refresh(editor);
            }
            // Storage is global, so load once regardless of whether the level has
            // been saved yet; this no-ops after the first successful load.
            BackpackStore.LoadFor(editor);

            if (_armedBlueprint != null && !editor.userIsEditingAnInputField)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    consumedKeybind = true;
                    CancelArmedBlueprint(editor);
                }
                else if (Input.GetKeyDown(KeyCode.Return) && _previewTarget != null)
                {
                    consumedKeybind = true;
                    PasteAfter(editor, _previewTarget, _armedBlueprint);
                }
                else if (Input.GetKeyDown(KeyCode.R))
                {
                    // Create-style rotation: R spins the chunk 90° clockwise,
                    // Shift+R counter-clockwise. R is unbound in the editor.
                    consumedKeybind = true;
                    _rotationOffset = ((_rotationOffset + (IsShiftHeld() ? -90f : 90f)) % 360f + 360f) % 360f;
                    if (_previewTarget != null)
                        ShowPreviewAt(editor, _previewTarget);
                    editor.ShowNotification(LmI18n.GetF("backpack.rotated", _rotationOffset), new Color(0.35f, 0.9f, 1f));
                }
                else
                {
                    // The preview follows the editor's current selection: native
                    // clicks and keyboard tile switching both keep working.
                    var target = editor.selectedFloors.Count > 0 ? editor.selectedFloors[0] : null;
                    if (target == null)
                    {
                        _previewTarget = null;
                        HidePreview();
                    }
                    else if (!ReferenceEquals(target, _previewTarget))
                    {
                        _previewTarget = target;
                        ShowPreviewAt(editor, target);
                    }
                }
            }
            else if (_preview != null && _preview.IsVisible)
            {
                _preview.Hide();
            }

            _consumedKeybind = consumedKeybind;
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

                if (_charging)
                    return HandleCharge(editor);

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
            BackpackStore.LoadFor(editor);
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
            _rotationOffset = 0f;
            if (_preview == null || !_preview.Matches(blueprint))
            {
                _preview?.Dispose();
                _preview = LmPlaceholderPreview.TryCreate(blueprint, _runtime != null ? _runtime.transform : editor.transform, editor.floors);
            }
            BackpackUi.Select(editor, blueprint.Id);
            BackpackUi.UpdateStatus(editor);
            editor.ShowNotification(LmI18n.GetF("backpack.armed", blueprint.Name), new Color(0.35f, 0.9f, 1f));
        }

        /// <summary>Immediately inserts the projection at the current selection.</summary>
        public static void PasteNow(scnEditor editor, string blueprintId)
        {
            var blueprint = BackpackStore.Find(blueprintId);
            if (blueprint == null)
                return;
            if (editor.selectedFloors.Count == 0)
            {
                editor.ShowNotification(LmI18n.Get("backpack.selectTilesFirst"), Color.yellow);
                return;
            }
            PasteAfter(editor, editor.selectedFloors[0], blueprint);
        }

        public static void ImportProjection(scnEditor editor)
        {
            var dir = BackpackStore.DirectoryPath ?? DefaultStorageDir();
            var path = LmFileDialog.ShowOpenFileDialog(LmI18n.Get("backpack.import"), LmI18n.Get("backpack.fileDescription"), "lmproj", dir);
            if (string.IsNullOrEmpty(path)) return;

            try
            {
                var dict = BackpackData.AsDictionary(Json.Deserialize(File.ReadAllText(path)) ?? new Dictionary<string, object>());
                var blueprint = BackpackBlueprint.Decode(dict ?? new Dictionary<string, object>());
                if (blueprint == null)
                {
                    editor.ShowNotification(LmI18n.Get("backpack.importFailed"), Color.red);
                    return;
                }
                if (BackpackStore.Find(blueprint.Id) != null)
                    blueprint.AssignNewId();

                BackpackStore.LoadFor(editor);
                BackpackStore.Add(blueprint);
                if (!BackpackStore.Save())
                {
                    BackpackStore.Remove(blueprint.Id);
                    editor.ShowNotification(LmI18n.Get("backpack.importFailed"), Color.red);
                    return;
                }
                BackpackUi.Select(editor, blueprint.Id);
                BackpackUi.Refresh(editor);
                editor.ShowNotification(LmI18n.GetF("backpack.imported", blueprint.Name), new Color(0.35f, 1f, 0.72f));
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] import failed: {error.Message}");
                editor.ShowNotification(LmI18n.Get("backpack.importFailed"), Color.red);
            }
        }

        public static void ExportProjection(scnEditor editor, string blueprintId)
        {
            var blueprint = BackpackStore.Find(blueprintId);
            if (blueprint == null) return;

            var dir = BackpackStore.DirectoryPath ?? DefaultStorageDir();
            var safeName = string.IsNullOrWhiteSpace(blueprint.Name) ? "projection" : blueprint.Name;
            foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
            var path = LmFileDialog.ShowSaveFileDialog(LmI18n.Get("backpack.export"), LmI18n.Get("backpack.fileDescription"), "lmproj", dir, safeName + ".lmproj");
            if (string.IsNullOrEmpty(path)) return;

            try
            {
                File.WriteAllText(path, Json.Serialize(blueprint.Encode()));
                editor.ShowNotification(LmI18n.GetF("backpack.exported", path), new Color(0.35f, 1f, 0.72f));
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] export failed: {error.Message}");
                editor.ShowNotification(LmI18n.Get("backpack.exportFailed"), Color.red);
            }
        }

        internal static string DefaultStorageDir()
        {
            return !string.IsNullOrWhiteSpace(Main.Settings.StoragePath)
                ? Main.Settings.StoragePath!.Trim()
                : Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", ".litematica", "projections");
        }

        /// <summary>Called when the editor enters play mode: the preview is
        /// cancelled and the projection selection resets.</summary>
        public static void OnPlayStarted(scnEditor editor)
        {
            if (_armedBlueprint == null && _preview is not { IsVisible: true })
                return;
            _armedBlueprint = null;
            _previewTarget = null;
            _rotationOffset = 0f;
            HidePreview();
            BackpackUi.Select(editor, null);
        }

        /// <summary>Reloads the projection store after the storage path setting
        /// changed (no-op outside the editor).</summary>
        public static void ApplyStoragePathSetting()
        {
            var editor = ADOBase.editor;
            if (editor == null)
                return;
            BackpackStore.OnStoragePathChanged(editor);
        }

        /// <summary>
        /// Shows/hides the editor tab when the mod is toggled from the settings
        /// mid-session. (A fresh editor load simply skips registration.)
        /// </summary>
        public static void ApplyEnabledState()
        {
            var editor = ADOBase.editor;
            var panel = editor != null ? editor.settingsPanel : null;
            if (panel == null)
                return;

            InspectorTab? tab = null;
            foreach (Transform child in panel.tabs)
            {
                var candidate = child.GetComponent<InspectorTab>();
                if (candidate != null && (int)candidate.levelEventType == (int)Patches.BackpackType)
                {
                    tab = candidate;
                    break;
                }
            }
            if (tab == null)
                return;

            if (Main.Settings.Enabled)
            {
                tab.gameObject.SetActive(true);
                BackpackUi.BuildCardsInPanel(panel);
                return;
            }

            // Disabling: cancel any armed preview, close the panel if it is the
            // one being shown, and hide the tab itself.
            OnPlayStarted(editor);
            if (panel.selectedEventType == (LevelEventType)Patches.BackpackType)
            {
                foreach (var p in panel.panelsList)
                {
                    if ((int)p.levelEventType == (int)Patches.BackpackType)
                        p.gameObject.SetActive(false);
                }
                panel.selectedEventType = LevelEventType.None;
                tab.SetSelected(false);
                BackpackUi.HideBackpackPanel();
            }
            tab.gameObject.SetActive(false);
        }

        public static void CancelArmedBlueprint(scnEditor editor)
        {
            if (_armedBlueprint == null)
                return;

            _armedBlueprint = null;
            _previewTarget = null;
            _rotationOffset = 0f;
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
                // The clicked tile x marks the cut BETWEEN x-1 and x; the new chunk
                // occupies seqIDs x..x+N-1 and the old tail is pushed forward.
                // Tile 0 cannot be preceded, so there we insert after it instead.
                var insertionAfter = target.seqID > 0 ? target.seqID - 1 : 0;
                var oldFloorCount = editor.floors.Count;
                var insertedCount = blueprint.Floors.Count;
                var firstInsertedFloor = insertionAfter + 1;
                var finalLastFloor = oldFloorCount - 1 + insertedCount;
                var anchorDirection = (insertionAfter < editor.floors.Count
                    ? BackpackBlueprint.AnchorDirectionDeg(editor.floors[insertionAfter])
                    : 0f) + _rotationOffset;

                using (new SaveStateScope(editor))
                {
                    ShiftExistingReferences(editor, insertionAfter, insertedCount, oldFloorCount);
                    InsertFloorData(editor, insertionAfter, anchorDirection, blueprint.Floors);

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

                    // Restore the displaced tail first; the remake then lays out
                    // every tile from the updated angleData.
                    HidePreview();
                    editor.RemakePath();
                    editor.UpdateDecorationObjects();
                    var lastInsertedFloor = firstInsertedFloor + insertedCount - 1;
                    if (firstInsertedFloor >= 0 && lastInsertedFloor < editor.floors.Count)
                        editor.MultiSelectFloors(editor.floors[firstInsertedFloor], editor.floors[lastInsertedFloor], setSelectPoint: true);
                }

                _armedBlueprint = null;
                _previewTarget = null;
                _rotationOffset = 0f;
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

        private static void InsertFloorData(scnEditor editor, int insertionAfter, float anchorDirection, IReadOnlyList<BackpackFloor> floors)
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

            // Relative angles accumulate on top of the anchor's entry direction.
            float prevAbsoluteAngle = anchorDirection;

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

        private static bool PointerIsOverUi()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        /// <summary>
        /// The selected tile x marks the insertion point BETWEEN x-1 and x, so the
        /// ghost chunk is laid out starting from the previous tile (or after tile 0
        /// when x is the first tile, which cannot be preceded).
        /// </summary>
        private static void ShowPreviewAt(scnEditor editor, scrFloor target)
        {
            if (_preview == null)
                return;

            // Undo the previous displacement FIRST: the anchor/tail positions read
            // below must be the original ones, not ones shifted by an earlier
            // preview (e.g. when selecting a tile that was itself pushed away).
            _preview.RestoreDisplacement();

            var anchor = target.seqID > 0 && target.seqID - 1 < editor.floors.Count
                ? editor.floors[target.seqID - 1]
                : target;

            // Everything after the insertion point is pushed forward during the
            // preview so the ghost occupies its own slots and connects with the
            // track at both ends. (Tile 0 cannot be preceded, so when clicking it
            // the tail starts at tile 1 instead.)
            var tailStart = target.seqID > 0 ? target.seqID : 1;
            var tail = new List<scrFloor>();
            for (var i = tailStart; i < editor.floors.Count; i++)
                tail.Add(editor.floors[i]);

            // Direction INTO the first tail tile: the old tail keeps this absolute
            // angle after the paste and re-attaches after the chunk.
            var tailDirection = tailStart < editor.floors.Count
                ? editor.floors[tailStart].entryangle + Math.PI
                : 0.0;
            var anchorDirection = BackpackBlueprint.AnchorDirectionDeg(anchor) + _rotationOffset;
            _preview.ShowFor(anchor, anchorDirection, anchor.transform.position, tail, tailDirection);
        }

        private static bool IsAltHeld()
        {
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        }

        private static bool IsShiftHeld()
        {
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        private static void ResetCharge()
        {
            _charging = false;
            _chargeStartedAt = 0f;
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

                // Embedded in the .lmproj so exported files stay self-contained.
                blueprint.ThumbnailData = Convert.ToBase64String(tex.EncodeToPNG());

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
            _armedBlueprint = null;
            _previewTarget = null;
            _rotationOffset = 0f;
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
