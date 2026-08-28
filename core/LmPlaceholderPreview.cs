using System;
using System.Collections.Generic;
using UnityEngine;

namespace Litematica
{
    internal sealed class LmPlaceholderPreview : IDisposable
    {
        private static readonly Color GhostTint = new(0.45f, 0.85f, 1f, 0.6f);

        private readonly GameObject _root;
        private readonly List<GameObject> _tileObjects;
        private readonly List<FloorMesh?> _tileMeshes;
        private readonly List<FloorMeshRenderer?> _tileRenderers;
        private readonly BackpackBlueprint _blueprint;
        private readonly Material? _tileMaterial;
        private readonly Sprite? _fallbackSprite;
        private readonly List<scrFloor> _movedFloors = new();
        private readonly List<Vector3> _originalPositions = new();
        private FloorMesh? _anchorMesh;
        private float _anchorOriginalExit;

        private LmPlaceholderPreview(
            GameObject root,
            List<GameObject> tileObjects,
            List<FloorMesh?> tileMeshes,
            List<FloorMeshRenderer?> tileRenderers,
            BackpackBlueprint blueprint,
            Material? tileMaterial,
            Sprite? fallbackSprite)
        {
            _root = root;
            _tileObjects = tileObjects;
            _tileMeshes = tileMeshes;
            _tileRenderers = tileRenderers;
            _blueprint = blueprint;
            _tileMaterial = tileMaterial;
            _fallbackSprite = fallbackSprite;
            _root.SetActive(false);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public bool Matches(BackpackBlueprint blueprint) => ReferenceEquals(_blueprint, blueprint);

        public static LmPlaceholderPreview? TryCreate(BackpackBlueprint blueprint, Transform parent, IReadOnlyList<scrFloor> floors)
        {
            try
            {
                var root = new GameObject("LmProjectionPreview");
                root.transform.SetParent(parent, false);

                Material? tileMaterial = null;
                Sprite? fallbackSprite = null;
                float tileWidth = 0.5f;
                float tileLength = 1f;

                var reference = FindMeshReferenceFloor(floors);
                if (reference != null)
                {
                    var referenceRenderer = (FloorMeshRenderer)reference.floorRenderer;
                    tileMaterial = UnityEngine.Object.Instantiate(referenceRenderer.material);
                    tileMaterial.color = GhostTint;
                    try { tileMaterial.SetFloat(scrFloor.ShaderProperty_Alpha, GhostTint.a); } catch { }
                    tileWidth = referenceRenderer.floorMesh._width;
                    tileLength = referenceRenderer.floorMesh._length;
                }
                else
                {
                    fallbackSprite = FindReferenceSprite(floors) ?? CreatePlaceholderSprite();
                }

                var count = blueprint.Floors.Count;
                var tileObjects = new List<GameObject>(count);
                var tileMeshes = new List<FloorMesh?>(count);
                var tileRenderers = new List<FloorMeshRenderer?>(count);
                for (var i = 0; i < count; i++)
                {
                    GameObject go;
                    if (tileMaterial != null)
                    {
                        go = CreateMeshTile(root.transform, tileMaterial, tileWidth, tileLength, out var mesh, out var meshRenderer);
                        tileMeshes.Add(mesh);
                        tileRenderers.Add(meshRenderer);
                    }
                    else
                    {
                        go = CreateSpriteTile(root.transform, fallbackSprite);
                        tileMeshes.Add(null);
                        tileRenderers.Add(null);
                    }
                    tileObjects.Add(go);
                }

                return new LmPlaceholderPreview(root, tileObjects, tileMeshes, tileRenderers, blueprint, tileMaterial, fallbackSprite);
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Preview] create failed: {error.Message}");
                return null;
            }
        }

        public void ShowFor(scrFloor? anchorFloor, float anchorDirection, Vector3 anchorPos, IReadOnlyList<scrFloor> tailFloors, double tailDirectionRadians)
        {
            if (_root == null || _tileObjects.Count == 0)
                return;

            var tileSize = (float)ScrTileSize();
            var points = new List<Vector3>(_tileObjects.Count);
            // The chunk grows out of the anchor tile, reserving the exact slots
            // the paste will create: each tile's direction is the anchor's entry
            // direction plus the accumulated relative angles. Tile bodies extend
            // backward from their position node, so the first ghost tile's body
            // starts exactly at the cut point.
            var acc = anchorPos;
            var dirDeg = anchorDirection;
            Vector3 lastStep = Vector3.zero;
            var retrace = false;

            // Direction of the chunk's first segment; the anchor tile's mesh gets
            // retargeted to this exit so the joint rounds exactly like the game's
            // own RemakePath would render it after the paste.
            var firstDirDeg = anchorDirection;
            if (_blueprint.Floors.Count > 0 && _blueprint.Floors[0].FloatDirection < 999f)
                firstDirDeg = anchorDirection + _blueprint.Floors[0].RelativeAngle;

            // Direction INTO the first tail tile in game degrees; the last ghost
            // tile rounds into it so both ends read as truly connected.
            var tailDirDeg = 90f - (float)(tailDirectionRadians * (180.0 / Math.PI));

            RestoreMoved();
            for (var i = 0; i < _tileObjects.Count; i++)
            {
                var floor = _blueprint.Floors[i];
                float entry;
                if (floor.FloatDirection >= 999f)
                {
                    // Midspin: no direction of its own; the game retraces the
                    // previous segment instead of advancing.
                    entry = dirDeg;
                    if (i > 0)
                    {
                        lastStep = -lastStep;
                        acc += lastStep;
                    }
                }
                else
                {
                    dirDeg += floor.RelativeAngle;
                    entry = dirDeg;
                    lastStep = scrMisc.getVectorFromAngle((90.0 - dirDeg) * Math.PI / 180.0, tileSize);
                    acc += lastStep;
                }
                retrace = floor.FloatDirection >= 999f;

                var exit = entry;
                if (i + 1 < _blueprint.Floors.Count)
                {
                    var next = _blueprint.Floors[i + 1];
                    if (next.FloatDirection < 999f)
                        exit = entry + next.RelativeAngle;
                }
                else if (tailFloors.Count > 0)
                {
                    exit = tailDirDeg;
                }

                var go = _tileObjects[i];
                go.transform.position = acc;
                var mesh = _tileMeshes[i];
                var renderer = _tileRenderers[i];
                if (mesh != null && renderer != null)
                {
                    // SetAngle takes radians of (90° - gameAngle); the entry angle
                    // additionally has 180° subtracted (tile body extends backward).
                    renderer.SetAngle(
                        (float)((entry - 180.0) * Math.PI / 180.0),
                        (float)(exit * Math.PI / 180.0));
                }
                else
                {
                    go.transform.rotation = Quaternion.Euler(0f, 0f, 90f - entry);
                    var sprite = go.GetComponent<SpriteRenderer>().sprite;
                    var size = sprite != null && sprite.bounds.size.x > 0.0001f ? sprite.bounds.size.x : 1f;
                    go.transform.localScale = Vector3.one * (tileSize / size);
                }
                points.Add(acc);
            }

            // Anchor corner: retarget the anchor tile's exit angle so its mesh
            // rounds into the chunk's first segment, then rebuild it.
            if (anchorFloor != null && anchorFloor.floorRenderer is FloorMeshRenderer anchorMeshRenderer && anchorMeshRenderer.floorMesh != null)
            {
                RestoreAnchor();
                _anchorMesh = anchorMeshRenderer.floorMesh;
                _anchorOriginalExit = _anchorMesh._angle1;
                _anchorMesh._angle1 = firstDirDeg;
            }

            // Push the old tail forward so the preview shows the post-paste
            // geometry: anchor → ghost chunk → tail, connected at both ends and
            // free of overlap. The tail keeps its own shape; the whole tail is
            // translated so its first tile re-attaches after the chunk.
            if (tailFloors.Count > 0 && points.Count > 0)
            {
                var tailFirstNew = points[points.Count - 1]
                    + scrMisc.getVectorFromAngle(tailDirectionRadians, tileSize);
                var delta = tailFirstNew - tailFloors[0].transform.position;
                if (delta.sqrMagnitude > 0.000001f)
                {
                    foreach (var tailFloor in tailFloors)
                    {
                        if (tailFloor == null)
                            continue;
                        _originalPositions.Add(tailFloor.transform.position);
                        _movedFloors.Add(tailFloor);
                        tailFloor.transform.position += delta;
                    }
                }
            }

            FloorMesh.UpdateAllRequired();
            _root.SetActive(true);
        }

        /// <summary>
        /// Undoes the tail displacement and the anchor mesh override immediately.
        /// Must run BEFORE any new preview positions are read, otherwise a stale
        /// displacement would bake into the next preview.
        /// </summary>
        public void RestoreDisplacement() => RestoreMoved();

        private void RestoreAnchor()
        {
            if (_anchorMesh != null)
                _anchorMesh._angle1 = _anchorOriginalExit;
            _anchorMesh = null;
        }

        private void RestoreMoved()
        {
            RestoreAnchor();
            for (var i = 0; i < _movedFloors.Count; i++)
            {
                if (_movedFloors[i] != null)
                    _movedFloors[i].transform.position = _originalPositions[i];
            }
            _movedFloors.Clear();
            _originalPositions.Clear();
        }

        public void Hide()
        {
            RestoreMoved();
            if (_root != null)
                _root.SetActive(false);
        }

        public void Dispose()
        {
            RestoreMoved();
            if (_tileMaterial != null)
                UnityEngine.Object.Destroy(_tileMaterial);
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
        }

        private static scrFloor? FindMeshReferenceFloor(IReadOnlyList<scrFloor> floors)
        {
            try
            {
                foreach (var floor in floors)
                {
                    if (floor == null)
                        continue;
                    if (floor.floorRenderer is FloorMeshRenderer meshRenderer
                        && meshRenderer.material != null
                        && meshRenderer.floorMesh != null)
                    {
                        return floor;
                    }
                }
            }
            catch { }
            return null;
        }

        private static Sprite? FindReferenceSprite(IReadOnlyList<scrFloor> floors)
        {
            try
            {
                foreach (var floor in floors)
                {
                    if (floor == null)
                        continue;
                    if (floor.floorRenderer is FloorSpriteRenderer spriteRenderer && spriteRenderer.sprite != null)
                        return spriteRenderer.sprite;
                }
            }
            catch { }
            return null;
        }

        private static GameObject CreateMeshTile(Transform parent, Material material, float width, float length, out FloorMesh mesh, out FloorMeshRenderer meshRenderer)
        {
            var go = new GameObject("GhostTile", typeof(MeshFilter), typeof(MeshRenderer), typeof(FloorMesh), typeof(FloorMeshRenderer));
            go.transform.SetParent(parent, false);

            meshRenderer = go.GetComponent<FloorMeshRenderer>();
            mesh = go.GetComponent<FloorMesh>();
            meshRenderer.floorMesh = mesh;
            meshRenderer.SetMaterial(material);
            meshRenderer.sortingOrder = 32000;
            meshRenderer.color = GhostTint;
            mesh._width = width;
            mesh._length = length;
            mesh._curvaturePoints = 40;
            mesh._isSprite = false;
            mesh._isHexagon = false;
            return go;
        }

        private static GameObject CreateSpriteTile(Transform parent, Sprite? sprite)
        {
            var go = new GameObject("GhostTile", typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = GhostTint;
            sr.sortingOrder = 32001;
            return go;
        }

        private static Sprite CreatePlaceholderSprite()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        }

        private static double ScrTileSize()
        {
            try { return ADOBase.controller.tileSize; }
            catch { return 1.0; }
        }
    }
}
