using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using System.Linq;
using ADOFAI;
using GDMiniJSON;

namespace Litematica
{
    /// <summary>
    /// A reusable, ordered selection of ADOFAI floors. Event data is stored in the
    /// game's encoded form so future game-side property migrations still apply when
    /// a blueprint is restored.
    /// </summary>
    public sealed class BackpackBlueprint
    {
        public string Id { get; private set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        public string CreatedUtc { get; private set; } = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        public List<BackpackFloor> Floors { get; } = new();

        public int EventCount => Floors.Sum(floor => floor.Events.Count);
        public int DecorationCount => Floors.Sum(floor => floor.Decorations.Count);

        public static BackpackBlueprint Capture(scnEditor editor)
        {
            var selected = editor.selectedFloors
                .Where(floor => floor != null)
                .OrderBy(floor => floor.seqID)
                .ToList();
            var selectedIndices = new Dictionary<int, int>();
            for (var index = 0; index < selected.Count; index++)
                selectedIndices[selected[index].seqID] = index;

            var blueprint = new BackpackBlueprint
            {
                Name = LmI18n.GetF("backpack.defaultName", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
            };

            foreach (var floor in selected)
            {
                var direction = floor.stringDirection;
                var angle = floor.floatDirection;
                if (floor.seqID == 0)
                {
                    direction = 'R';
                    angle = 0f;
                }
                else if (editor.levelData.isOldLevel)
                {
                    FloorHelper.TryGetPathInDegrees(direction, out angle);
                }
                else
                {
                    direction = 'R';
                }

                var storedFloor = new BackpackFloor(direction, angle);
                foreach (var levelEvent in editor.events.Where(e => e.floor == floor.seqID))
                    storedFloor.Events.Add(BackpackEvent.Capture(levelEvent, floor.seqID, editor, selectedIndices));

                foreach (var decoration in editor.decorations.Where(e => IsTileAttachedDecoration(e, floor.seqID)))
                    storedFloor.Decorations.Add(BackpackEvent.Capture(decoration, floor.seqID, editor, selectedIndices));

                blueprint.Floors.Add(storedFloor);
            }

            return blueprint;
        }

        internal Dictionary<string, object> Encode()
        {
            var floors = new List<object>();
            foreach (var floor in Floors)
                floors.Add(floor.Encode());

            return new Dictionary<string, object>
            {
                ["id"] = Id,
                ["name"] = Name,
                ["createdUtc"] = CreatedUtc,
                ["floors"] = floors
            };
        }

        internal static BackpackBlueprint? Decode(Dictionary<string, object> data)
        {
            var floors = BackpackData.AsList(data.TryGetValue("floors", out var rawFloors) ? rawFloors : null);
            if (floors == null || floors.Count == 0)
                return null;

            var blueprint = new BackpackBlueprint
            {
                Id = BackpackData.AsString(data.TryGetValue("id", out var id) ? id : null, Guid.NewGuid().ToString("N")),
                Name = BackpackData.AsString(data.TryGetValue("name", out var name) ? name : null, "Projection"),
                CreatedUtc = BackpackData.AsString(data.TryGetValue("createdUtc", out var created) ? created : null,
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
            };

            foreach (var rawFloor in floors)
            {
                var floor = BackpackFloor.Decode(BackpackData.AsDictionary(rawFloor));
                if (floor != null)
                    blueprint.Floors.Add(floor);
            }

            return blueprint.Floors.Count == 0 ? null : blueprint;
        }

        private static bool IsTileAttachedDecoration(LevelEvent decoration, int floorId)
        {
            return decoration.IsDecoration
                   && decoration.floor == floorId
                   && decoration.TryGet<DecPlacementType>("relativeTo", out var relativeTo)
                   && relativeTo == DecPlacementType.Tile;
        }
    }

    public sealed class BackpackFloor
    {
        public char StringDirection { get; }
        public float FloatDirection { get; }
        public List<BackpackEvent> Events { get; } = new();
        public List<BackpackEvent> Decorations { get; } = new();

        public BackpackFloor(char stringDirection, float floatDirection)
        {
            StringDirection = stringDirection;
            FloatDirection = floatDirection;
        }

        internal Dictionary<string, object> Encode()
        {
            var events = new List<object>();
            var decorations = new List<object>();
            foreach (var levelEvent in Events)
                events.Add(levelEvent.Encode());
            foreach (var decoration in Decorations)
                decorations.Add(decoration.Encode());

            return new Dictionary<string, object>
            {
                ["stringDirection"] = StringDirection.ToString(),
                ["floatDirection"] = FloatDirection,
                ["events"] = events,
                ["decorations"] = decorations
            };
        }

        internal static BackpackFloor? Decode(Dictionary<string, object>? data)
        {
            if (data == null)
                return null;

            var directionText = BackpackData.AsString(data.TryGetValue("stringDirection", out var direction) ? direction : null, "R");
            var floor = new BackpackFloor(
                string.IsNullOrEmpty(directionText) ? 'R' : directionText[0],
                BackpackData.AsFloat(data.TryGetValue("floatDirection", out var angle) ? angle : null, 0f));

            var events = BackpackData.AsList(data.TryGetValue("events", out var rawEvents) ? rawEvents : null);
            if (events != null)
            {
                foreach (var rawEvent in events)
                {
                    var levelEvent = BackpackEvent.Decode(BackpackData.AsDictionary(rawEvent));
                    if (levelEvent != null)
                        floor.Events.Add(levelEvent);
                }
            }

            var decorations = BackpackData.AsList(data.TryGetValue("decorations", out var rawDecorations) ? rawDecorations : null);
            if (decorations != null)
            {
                foreach (var rawDecoration in decorations)
                {
                    var decoration = BackpackEvent.Decode(BackpackData.AsDictionary(rawDecoration));
                    if (decoration != null)
                        floor.Decorations.Add(decoration);
                }
            }

            return floor;
        }
    }

    /// <summary>
    /// Stores a game-encoded event plus references to tiles inside this blueprint.
    /// The game encodes those references relative to the whole level, so preserving
    /// their blueprint-local target is what makes multi-tile combinations reusable.
    /// </summary>
    public sealed class BackpackEvent
    {
        private readonly Dictionary<string, object> _data;
        private readonly Dictionary<string, int> _internalTileTargets;

        private BackpackEvent(Dictionary<string, object> data, Dictionary<string, int> internalTileTargets)
        {
            _data = data;
            _internalTileTargets = internalTileTargets;
        }

        internal static BackpackEvent Capture(
            LevelEvent source,
            int sourceFloor,
            scnEditor editor,
            IReadOnlyDictionary<int, int> selectedIndices)
        {
            var data = BackpackData.CloneDictionary(source.Encode());
            data["floor"] = sourceFloor;
            var internalTargets = new Dictionary<string, int>();

            foreach (var property in source.info.propertiesInfo)
            {
                if (property.Value.type != PropertyType.Tile || !data.ContainsKey(property.Key))
                    continue;
                if (!source.TryGet<Tuple<int, TileRelativeTo>>(property.Key, out var tile))
                    continue;

                var targetFloor = scnGame.IDFromTile(tile, source.floor, editor.floors);
                if (selectedIndices.TryGetValue(targetFloor, out var targetIndex))
                    internalTargets[property.Key] = targetIndex;
            }

            return new BackpackEvent(data, internalTargets);
        }

        internal LevelEvent? Create(int floorId, int firstInsertedFloor, int finalLastFloor)
        {
            try
            {
                var data = BackpackData.CloneDictionary(_data);
                data["floor"] = floorId;
                var levelEvent = new LevelEvent(data);

                foreach (var target in _internalTileTargets)
                {
                    if (!levelEvent.TryGet<Tuple<int, TileRelativeTo>>(target.Key, out var tile))
                        continue;

                    var targetFloor = firstInsertedFloor + target.Value;
                    var value = tile.Item2 switch
                    {
                        TileRelativeTo.ThisTile => targetFloor - floorId,
                        TileRelativeTo.Start => targetFloor,
                        TileRelativeTo.End => targetFloor - finalLastFloor,
                        _ => tile.Item1
                    };
                    levelEvent[target.Key] = new Tuple<int, TileRelativeTo>(value, tile.Item2);
                }

                return levelEvent;
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] skipped an incompatible event: {error.Message}");
                return null;
            }
        }

        internal Dictionary<string, object> Encode()
        {
            var targets = new Dictionary<string, object>();
            foreach (var target in _internalTileTargets)
                targets[target.Key] = target.Value;

            return new Dictionary<string, object>
            {
                ["data"] = BackpackData.CloneDictionary(_data),
                ["internalTileTargets"] = targets
            };
        }

        internal static BackpackEvent? Decode(Dictionary<string, object>? data)
        {
            if (data == null || !data.TryGetValue("data", out var rawData))
                return null;

            var eventData = BackpackData.AsDictionary(rawData);
            if (eventData == null || !eventData.ContainsKey("eventType"))
                return null;

            var targets = new Dictionary<string, int>();
            var rawTargets = BackpackData.AsDictionary(data.TryGetValue("internalTileTargets", out var targetData) ? targetData : null);
            if (rawTargets != null)
            {
                foreach (var target in rawTargets)
                    targets[target.Key] = BackpackData.AsInt(target.Value, 0);
            }

            return new BackpackEvent(BackpackData.CloneDictionary(eventData), targets);
        }
    }

    internal static class BackpackStore
    {
        private const int FormatVersion = 1;
        private static string? _loadedPath;
        private static List<BackpackBlueprint> _blueprints = new();

        public static IReadOnlyList<BackpackBlueprint> Blueprints => _blueprints;
        public static string? DirectoryPath => string.IsNullOrEmpty(_loadedPath) ? null : Path.GetDirectoryName(_loadedPath);
        public static bool CanPersist => !string.IsNullOrEmpty(_loadedPath);

        public static bool LoadFor(scnEditor editor)
        {
            var path = GetPath(ADOBase.levelPath);
            if (string.Equals(path, _loadedPath, StringComparison.Ordinal))
                return false;

            _loadedPath = path;
            _blueprints = new List<BackpackBlueprint>();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return true;

            try
            {
                var root = Json.Deserialize(File.ReadAllText(path)) as Dictionary<string, object>;
                var list = BackpackData.AsList(root != null && root.TryGetValue("blueprints", out var raw) ? raw : null);
                if (list == null)
                    return true;

                foreach (var item in list)
                {
                    var blueprint = BackpackBlueprint.Decode(BackpackData.AsDictionary(item) ?? new Dictionary<string, object>());
                    if (blueprint != null)
                        _blueprints.Add(blueprint);
                }
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] failed to load '{path}': {error.Message}");
            }

            return true;
        }

        public static bool Save()
        {
            if (string.IsNullOrEmpty(_loadedPath))
                return false;

            try
            {
                var directory = Path.GetDirectoryName(_loadedPath);
                if (string.IsNullOrEmpty(directory))
                    return false;

                Directory.CreateDirectory(directory);
                var blueprintData = new List<object>();
                foreach (var blueprint in _blueprints)
                    blueprintData.Add(blueprint.Encode());

                var root = new Dictionary<string, object>
                {
                    ["formatVersion"] = FormatVersion,
                    ["blueprints"] = blueprintData
                };
                var temporaryPath = _loadedPath + ".tmp";
                File.WriteAllText(temporaryPath, Json.Serialize(root));
                File.Copy(temporaryPath, _loadedPath, overwrite: true);
                File.Delete(temporaryPath);
                return true;
            }
            catch (Exception error)
            {
                Main.Handler?.Error($"{BuildInfo.LogPrefix}[Backpack] failed to save '{_loadedPath}': {error.Message}");
                return false;
            }
        }

        public static void Add(BackpackBlueprint blueprint) => _blueprints.Add(blueprint);

        public static bool Remove(string id)
        {
            var index = _blueprints.FindIndex(blueprint => blueprint.Id == id);
            if (index < 0)
                return false;
            _blueprints.RemoveAt(index);
            return true;
        }

        public static BackpackBlueprint? Find(string? id)
        {
            return string.IsNullOrEmpty(id) ? null : _blueprints.Find(blueprint => blueprint.Id == id);
        }

        private static string? GetPath(string? levelPath)
        {
            var directory = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", "Litematica");
            return Path.Combine(directory, "backpack.json");
        }
    }

    internal static class BackpackData
    {
        public static Dictionary<string, object>? AsDictionary(object? value) => value as Dictionary<string, object>;
        public static List<object>? AsList(object? value) => value as List<object>;

        public static string AsString(object? value, string fallback)
        {
            return value as string ?? fallback;
        }

        public static int AsInt(object? value, int fallback)
        {
            try { return value == null ? fallback : Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public static float AsFloat(object? value, float fallback)
        {
            try { return value == null ? fallback : Convert.ToSingle(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public static Dictionary<string, object> CloneDictionary(Dictionary<string, object> source)
        {
            var result = new Dictionary<string, object>();
            foreach (var pair in source)
                result[pair.Key] = CloneValue(pair.Value);
            return result;
        }

        private static object CloneValue(object value)
        {
            if (value is Dictionary<string, object> dictionary)
                return CloneDictionary(dictionary);
            if (value is IDictionary map)
            {
                var result = new Dictionary<string, object>();
                foreach (DictionaryEntry entry in map)
                    if (entry.Key is string key && entry.Value != null)
                        result[key] = CloneValue(entry.Value);
                return result;
            }
            if (value is IList list)
            {
                var result = new List<object>();
                foreach (var item in list)
                    result.Add(item == null ? null! : CloneValue(item));
                return result;
            }
            return value;
        }
    }
}
