using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Overdrive.UI
{
    /// <summary>
    /// Lightweight single-mesh UI polyline renderer (MaskableGraphic) for the purple GPS route
    /// on both the Full Map and the circular Minimap. Zero per-segment GameObjects, high contrast outline.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class RouteGraphic : MaskableGraphic
    {
        [SerializeField] private float lineWidth = 6f;
        [SerializeField] private float outlineWidth = 2.5f;
        [SerializeField] private Color routeColor = new Color(0.72f, 0.28f, 1.0f, 1.0f);
        [SerializeField] private Color outlineColor = new Color(0.10f, 0.04f, 0.18f, 0.90f);

        private readonly List<Vector2> _points = new List<Vector2>(256);
        private bool _hasOffRoadTail;
        private Vector2 _tailStart;
        private Vector2 _tailEnd;

        public void SetStyle(float width, float outline, Color mainCol, Color borderCol)
        {
            lineWidth = width;
            outlineWidth = outline;
            routeColor = mainCol;
            outlineColor = borderCol;
            SetVerticesDirty();
        }

        public void SetLineWidth(float width, float outline)
        {
            if (Mathf.Approximately(lineWidth, width) && Mathf.Approximately(outlineWidth, outline)) return;
            lineWidth = width;
            outlineWidth = outline;
            SetVerticesDirty();
        }

        public void SetPoints(List<Vector2> localPoints, bool hasOffRoadConnector = false, Vector2 connectorStart = default, Vector2 connectorEnd = default)
        {
            _points.Clear();
            if (localPoints != null && localPoints.Count > 0)
                _points.AddRange(localPoints);
            _hasOffRoadTail = hasOffRoadConnector;
            _tailStart = connectorStart;
            _tailEnd = connectorEnd;
            SetVerticesDirty();
        }

        public void Clear()
        {
            if (_points.Count == 0 && !_hasOffRoadTail) return;
            _points.Clear();
            _hasOffRoadTail = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            // Draw dark outline pass first for crisp readability over roads & grass
            if (_points.Count >= 2)
            {
                if (outlineWidth > 0.01f)
                    EmitPolyline(vh, _points, lineWidth + outlineWidth * 2f, outlineColor);
                EmitPolyline(vh, _points, lineWidth, routeColor);
            }

            // Optional dashed connector from nearest road point to an off-road waypoint pin
            if (_hasOffRoadTail)
            {
                Vector2 dir = _tailEnd - _tailStart;
                float len = dir.magnitude;
                if (len > 2f)
                {
                    Vector2 n = dir / len;
                    float dashLen = Mathf.Max(6f, lineWidth * 1.4f);
                    float gapLen = Mathf.Max(5f, lineWidth * 1.1f);
                    float pos = 0f;
                    while (pos < len)
                    {
                        float end = Mathf.Min(pos + dashLen, len);
                        Vector2 a = _tailStart + n * pos;
                        Vector2 b = _tailStart + n * end;
                        EmitSegment(vh, a, b, Mathf.Max(2f, lineWidth * 0.72f), new Color(routeColor.r, routeColor.g, routeColor.b, 0.78f));
                        pos += dashLen + gapLen;
                    }
                }
            }
        }

        private static void EmitPolyline(VertexHelper vh, List<Vector2> pts, float width, Color col)
        {
            float halfW = width * 0.5f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[i + 1];
                if ((b - a).sqrMagnitude < 0.01f) continue;
                EmitSegment(vh, a, b, width, col);
                // Small diamond joint cap to keep corners smooth and gap-free
                if (i < pts.Count - 2)
                    EmitCap(vh, b, halfW, col);
            }
        }

        private static void EmitSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
        {
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            int baseIdx = vh.currentVertCount;

            UIVertex v = UIVertex.simpleVert;
            v.color = col;

            v.position = a - perp; vh.AddVert(v);
            v.position = a + perp; vh.AddVert(v);
            v.position = b + perp; vh.AddVert(v);
            v.position = b - perp; vh.AddVert(v);

            vh.AddTriangle(baseIdx, baseIdx + 1, baseIdx + 2);
            vh.AddTriangle(baseIdx, baseIdx + 2, baseIdx + 3);
        }

        private static void EmitCap(VertexHelper vh, Vector2 center, float radius, Color col)
        {
            int centerIdx = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = center; vh.AddVert(v);
            const int segs = 6;
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                v.position = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                vh.AddVert(v);
            }
            for (int i = 0; i < segs; i++)
            {
                int n0 = centerIdx + 1 + i;
                int n1 = centerIdx + 1 + ((i + 1) % segs);
                vh.AddTriangle(centerIdx, n0, n1);
            }
        }
    }
}
