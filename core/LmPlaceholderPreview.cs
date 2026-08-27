using System;
using System.Collections.Generic;
using UnityEngine;

namespace Litematica
{
    /// <summary>
    /// Lightweight world-space hologram of an armed blueprint. Shows the path and
    /// translucent tile squares exactly where an insert after a hovered tile would
    /// land, so the player can preview before pasting.
    /// </summary>
    internal sealed class LmPlaceholderPreview : IDisposable
    {
        private static readonly Color GhostLine = new(0.5f, 0.85f, 1f, 0.55f);
        private static readonly Color GhostFill = new(0.5f, 0.85f, 1f, 0.32f);

        private readonly GameObject _root;
        private readonly LineRenderer _pathLine;
        private readonly List<SpriteRenderer> _squares;
        private readonly BackpackBlueprint _blueprint;

        private LmPlaceholderPreview(
            GameObject root,
            LineRenderer pathLine,
            List<SpriteRenderer> squares,
            BackpackBlueprint blueprint)
        {
            _root = root;
            _pathLine = pathLine;
            _squares = squares;
            _blueprint = blueprint;
            _root.SetActive(false);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public static LmPlaceholderPreview? TryCreate(BackpackBlueprint blueprint, Sprite tileSprite, Transform parent)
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
                catch { /* keep default */ }

                var sprite = tileSprite != null
                    ? tileSprite
                    : Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 64f);

                var count = blueprint.Floors.Count;
                var squares = new List<SpriteRenderer>(count);
                for (var i = 0; i < count; i++)
                {
                    var go = new GameObject("Tile", typeof(SpriteRenderer));
                    go.transform.SetParent(root.transform, false);
                    var sr = go.GetComponent<SpriteRenderer>();
                    sr.sprite = sprite;
                    sr.color = GhostFill;
                    sr.sortingOrder = 32001;
                    squares.Add(sr);
                }

                return new LmPlaceholderPreview(root, line, squares, blueprint);
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Preview] create failed: {error.Message}");
                return null;
            }
        }

        /// <summary>
        /// Position the hologram as if the blueprint's tiles were inserted right
        /// after a tile whose exit angle (radians) and position are given. Sequence
        /// of subsequent tiles continues along each previous inserted tile's own
        /// exit angle, matching the editor's floor-building math.
        /// </summary>
        public void ShowFor(double anchorExitAngle, Vector3 anchorPos)
        {
            if (_root == null || _squares.Count == 0)
                return;

            var tileSize = ScrTileSize();
            var points = new List<Vector3>(_squares.Count);
            var acc = anchorPos;
            var exit = anchorExitAngle;

            for (var i = 0; i < _squares.Count; i++)
            {
                acc += scrMisc.getVectorFromAngle(exit, tileSize);
                points.Add(acc);
                _squares[i].transform.position = acc;
                exit = ExitAngleFor(_blueprint.Floors[i].FloatDirection);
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

        /// <summary>entry-to-exit convention used by FloorHelper/scrLevelMaker:
        /// exit radians = (90° − angle) in radians for a forward (CW) tile.</summary>
        private static double ExitAngleFor(float degree)
        {
            if (degree < 0f || degree >= 999f)
                return 0.0;
            return double.IsFinite(degree)
                ? (90.0 - degree) * Math.PI / 180.0
                : 0.0;
        }

        private static double ScrTileSize()
        {
            try { return ADOBase.controller.tileSize; }
            catch { return 1.0; }
        }
    }
}