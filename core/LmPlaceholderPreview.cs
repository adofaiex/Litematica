using System;
using System.Collections.Generic;
using UnityEngine;

namespace Litematica
{
    internal sealed class LmPlaceholderPreview : IDisposable
    {
        private static readonly Color GhostLine = new(0.5f, 0.85f, 1f, 0.55f);
        private static readonly Color GhostFill = new(0.5f, 0.85f, 1f, 0.32f);
        private const int PreviewLayer = 31;

        private readonly GameObject _root;
        private readonly LineRenderer _pathLine;
        private readonly List<GameObject> _tileObjects;
        private readonly BackpackBlueprint _blueprint;

        private LmPlaceholderPreview(
            GameObject root,
            LineRenderer pathLine,
            List<GameObject> tileObjects,
            BackpackBlueprint blueprint)
        {
            _root = root;
            _pathLine = pathLine;
            _tileObjects = tileObjects;
            _blueprint = blueprint;
            _root.SetActive(false);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public static LmPlaceholderPreview? TryCreate(BackpackBlueprint blueprint, Transform parent)
        {
            try
            {
                var root = new GameObject("LmProjectionPreview");
                root.transform.SetParent(parent, false);

                var lineGo = new GameObject("Path", typeof(LineRenderer));
                lineGo.transform.SetParent(root.transform, false);
                var line = lineGo.GetComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.startWidth = 0.18f;
                line.endWidth = 0.18f;
                line.startColor = GhostLine;
                line.endColor = GhostLine;
                line.sortingOrder = 32000;
                try { line.material = new Material(Shader.Find("Sprites/Default")); }
                catch { }

                var count = blueprint.Floors.Count;
                var tileObjects = new List<GameObject>(count);
                for (var i = 0; i < count; i++)
                {
                    var go = new GameObject("Tile_" + i, typeof(SpriteRenderer));
                    go.transform.SetParent(root.transform, false);
                    go.layer = PreviewLayer;
                    var sr = go.GetComponent<SpriteRenderer>();
                    sr.sprite = CreatePlaceholderSprite();
                    sr.color = GhostFill;
                    sr.sortingOrder = 32001;
                    tileObjects.Add(go);
                }

                return new LmPlaceholderPreview(root, line, tileObjects, blueprint);
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Preview] create failed: {error.Message}");
                return null;
            }
        }

        public void ShowFor(double anchorExitAngle, Vector3 anchorPos)
        {
            if (_root == null || _tileObjects.Count == 0)
                return;

            var tileSize = ScrTileSize();
            var points = new List<Vector3>(_tileObjects.Count);
            var acc = anchorPos;
            var exit = anchorExitAngle;

            for (var i = 0; i < _tileObjects.Count; i++)
            {
                acc += scrMisc.getVectorFromAngle(exit, tileSize);
                points.Add(acc);
                _tileObjects[i].transform.position = acc;

                var floor = _blueprint.Floors[i];
                if (floor.FloatDirection >= 999f)
                {
                    // midspin: keep same exit angle
                }
                else
                {
                    exit = (90.0 - floor.FloatDirection) * Math.PI / 180.0;
                }
            }

            _pathLine.positionCount = points.Count;
            _pathLine.SetPositions(points.ToArray());
            _root.SetActive(true);
        }

        public void Hide()
        {
            if (_root != null)
                _root.SetActive(false);
        }

        public void Dispose()
        {
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
        }

        private static Sprite CreatePlaceholderSprite()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 64f);
        }

        private static double ScrTileSize()
        {
            try { return ADOBase.controller.tileSize; }
            catch { return 1.0; }
        }
    }
}
