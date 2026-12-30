using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overdrive.Map
{
    public enum MapLandmarkType
    {
        Stadium = 0,
        Park = 1,
        Port = 2,
        Lake = 3,
        Plaza = 4,
        Hills = 5,
        Sports = 6,
        Island = 7
    }

    [Serializable]
    public struct MapRoadNode
    {
        public float x;
        public float z;
        public float width;
        public int firstEdge;
        public int edgeCount;

        public Vector2 PosXZ => new Vector2(x, z);
    }

    [Serializable]
    public struct MapRoadEdge
    {
        public int to;
        public float length;
        public float cost;
    }

    [Serializable]
    public struct MapLandmark
    {
        public string name;
        public MapLandmarkType type;
        public Vector2 worldXZ;
    }

    /// <summary>
    /// Connected road graph, world bounds, tile layout, and real landmarks for Overdrive's map & A* GPS routing.
    /// Generated from working copy map chunks (stored in gitignored Assets/ScriptableObjects/Map/).
    /// </summary>
    [CreateAssetMenu(fileName = "OpenWorld_RoadGraph", menuName = "Overdrive/Map Road Graph")]
    public class MapRoadGraphSO : ScriptableObject
    {
        [Header("World Bounds Matching Tiled Map Textures")]
        public Vector2 WorldMinXZ = new Vector2(-1120f, -1260f);
        public Vector2 WorldMaxXZ = new Vector2(1680f, 1540f);
        public int TileGridSize = 4;

        [Header("Connected Road Graph")]
        public MapRoadNode[] Nodes = Array.Empty<MapRoadNode>();
        public MapRoadEdge[] Edges = Array.Empty<MapRoadEdge>();

        [Header("Landmarks")]
        public MapLandmark[] Landmarks = Array.Empty<MapLandmark>();

        // Reusable scratch buffers for zero-GC A* pathfinding during gameplay.
        [NonSerialized] private float[] _gScore;
        [NonSerialized] private int[] _cameFrom;
        [NonSerialized] private int[] _stamp;
        [NonSerialized] private int _currentStamp;
        [NonSerialized] private int[] _closedStamp;
        [NonSerialized] private int[] _heapNodes;
        [NonSerialized] private float[] _heapF;
        [NonSerialized] private int _heapCount;

        public Vector2 WorldSize => WorldMaxXZ - WorldMinXZ;

        public Vector2 WorldToUV(Vector2 worldXZ)
        {
            return new Vector2(
                Mathf.InverseLerp(WorldMinXZ.x, WorldMaxXZ.x, worldXZ.x),
                Mathf.InverseLerp(WorldMinXZ.y, WorldMaxXZ.y, worldXZ.y));
        }

        public Vector2 UVToWorld(Vector2 uv)
        {
            return new Vector2(
                Mathf.Lerp(WorldMinXZ.x, WorldMaxXZ.x, uv.x),
                Mathf.Lerp(WorldMinXZ.y, WorldMaxXZ.y, uv.y));
        }

        public bool TryFindNearestRoadPoint(
            Vector2 queryXZ,
            out Vector2 snappedXZ,
            out int edgeA,
            out int edgeB,
            out float distMeters)
        {
            snappedXZ = queryXZ;
            edgeA = -1;
            edgeB = -1;
            distMeters = float.MaxValue;

            if (Nodes == null || Nodes.Length == 0) return false;

            float bestDistSq = float.MaxValue;
            int bestNode = 0;
            for (int i = 0; i < Nodes.Length; i++)
            {
                float dx = Nodes[i].x - queryXZ.x;
                float dz = Nodes[i].z - queryXZ.y;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    bestNode = i;
                }
            }

            // Refine by projecting onto incident edges of nearby nodes (accurate mid-block snapping)
            float searchRadSq = Mathf.Max(bestDistSq * 2.25f, 95f * 95f);
            float bestSegSq = float.MaxValue;
            Vector2 bestPt = new Vector2(Nodes[bestNode].x, Nodes[bestNode].z);
            int bestA = bestNode;
            int bestB = bestNode;

            for (int i = 0; i < Nodes.Length; i++)
            {
                float dx = Nodes[i].x - queryXZ.x;
                float dz = Nodes[i].z - queryXZ.y;
                if (dx * dx + dz * dz > searchRadSq) continue;

                var node = Nodes[i];
                Vector2 a = new Vector2(node.x, node.z);
                for (int e = 0; e < node.edgeCount; e++)
                {
                    int to = Edges[node.firstEdge + e].to;
                    if (to <= i) continue; // check each undirected edge once
                    Vector2 b = new Vector2(Nodes[to].x, Nodes[to].z);
                    Vector2 ab = b - a;
                    float lenSq = ab.sqrMagnitude;
                    float t = lenSq > 1e-4f ? Mathf.Clamp01(Vector2.Dot(queryXZ - a, ab) / lenSq) : 0f;
                    Vector2 proj = a + ab * t;
                    float d2 = (proj - queryXZ).sqrMagnitude;
                    if (d2 < bestSegSq)
                    {
                        bestSegSq = d2;
                        bestPt = proj;
                        bestA = i;
                        bestB = to;
                    }
                }
            }

            if (bestSegSq < float.MaxValue)
            {
                snappedXZ = bestPt;
                edgeA = bestA;
                edgeB = bestB;
                distMeters = Mathf.Sqrt(bestSegSq);
                return true;
            }

            snappedXZ = new Vector2(Nodes[bestNode].x, Nodes[bestNode].z);
            edgeA = bestNode;
            edgeB = bestNode;
            distMeters = Mathf.Sqrt(bestDistSq);
            return true;
        }

        /// <summary>
        /// Computes a road-following route using A* between startXZ and endXZ.
        /// Snaps off-road endpoints to the nearest road segment. Returns true if a valid route was found.
        /// </summary>
        public bool TryComputeRoute(
            Vector2 startXZ,
            Vector2 endXZ,
            List<Vector2> outRouteXZ,
            out Vector2 snappedEndXZ,
            out float endSnapDistMeters,
            out float totalLengthMeters)
        {
            outRouteXZ.Clear();
            snappedEndXZ = endXZ;
            endSnapDistMeters = 0f;
            totalLengthMeters = 0f;

            if (Nodes == null || Nodes.Length == 0 || Edges == null || Edges.Length == 0)
                return false;

            if (!TryFindNearestRoadPoint(startXZ, out var snappedStart, out int sA, out int sB, out _))
                return false;
            if (!TryFindNearestRoadPoint(endXZ, out snappedEndXZ, out int eA, out int eB, out endSnapDistMeters))
                return false;

            // Fast case: start and destination lie on the exact same road edge!
            if ((sA == eA && sB == eB) || (sA == eB && sB == eA))
            {
                outRouteXZ.Add(snappedStart);
                if ((snappedEndXZ - snappedStart).sqrMagnitude > 0.25f)
                    outRouteXZ.Add(snappedEndXZ);
                totalLengthMeters = Vector2.Distance(snappedStart, snappedEndXZ);
                return true;
            }

            // Pick closest endpoint node for A* search
            int startNode = Vector2.SqrMagnitude(Nodes[sA].PosXZ - snappedStart) <= Vector2.SqrMagnitude(Nodes[sB].PosXZ - snappedStart) ? sA : sB;
            int goalNode = Vector2.SqrMagnitude(Nodes[eA].PosXZ - snappedEndXZ) <= Vector2.SqrMagnitude(Nodes[eB].PosXZ - snappedEndXZ) ? eA : eB;

            if (startNode == goalNode)
            {
                outRouteXZ.Add(snappedStart);
                outRouteXZ.Add(Nodes[startNode].PosXZ);
                outRouteXZ.Add(snappedEndXZ);
                totalLengthMeters = ComputePolylineLength(outRouteXZ);
                return true;
            }

            EnsureBuffers(Nodes.Length);
            _currentStamp++;
            if (_currentStamp == int.MaxValue)
            {
                Array.Clear(_stamp, 0, _stamp.Length);
                Array.Clear(_closedStamp, 0, _closedStamp.Length);
                _currentStamp = 1;
            }

            Vector2 goalPos = Nodes[goalNode].PosXZ;
            // Admissible heuristic scale (matches road generator wide-road factor 0.78)
            const float heuristicScale = 0.72f;

            _heapCount = 0;
            _stamp[startNode] = _currentStamp;
            _gScore[startNode] = 0f;
            _cameFrom[startNode] = -1;
            HeapPush(startNode, Vector2.Distance(Nodes[startNode].PosXZ, goalPos) * heuristicScale);

            bool found = false;
            int guard = 0;
            while (_heapCount > 0 && guard++ < Nodes.Length * 4)
            {
                int u = HeapPop();
                if (_closedStamp[u] == _currentStamp) continue;
                _closedStamp[u] = _currentStamp;

                if (u == goalNode)
                {
                    found = true;
                    break;
                }

                float gu = _gScore[u];
                var nodeU = Nodes[u];
                int first = nodeU.firstEdge;
                int count = nodeU.edgeCount;
                for (int i = 0; i < count; i++)
                {
                    var edge = Edges[first + i];
                    int v = edge.to;
                    if (_closedStamp[v] == _currentStamp) continue;

                    float ng = gu + edge.cost;
                    if (_stamp[v] != _currentStamp || ng < _gScore[v])
                    {
                        _stamp[v] = _currentStamp;
                        _gScore[v] = ng;
                        _cameFrom[v] = u;
                        float h = Vector2.Distance(Nodes[v].PosXZ, goalPos) * heuristicScale;
                        HeapPush(v, ng + h);
                    }
                }
            }

            if (!found) return false;

            // Reconstruct node list from goal back to start
            var rev = new List<int>(128);
            int cur = goalNode;
            while (cur != -1)
            {
                rev.Add(cur);
                cur = _cameFrom[cur];
            }
            rev.Reverse();

            // Cleanly splice exact snapped start & end positions without backtracking spikes
            outRouteXZ.Add(snappedStart);
            int firstIdx = 0;
            if (rev.Count >= 2)
            {
                Vector2 segDir = Nodes[rev[1]].PosXZ - Nodes[rev[0]].PosXZ;
                Vector2 toStart = snappedStart - Nodes[rev[0]].PosXZ;
                if (Vector2.Dot(toStart, segDir) > 0f && toStart.sqrMagnitude < segDir.sqrMagnitude)
                    firstIdx = 1;
            }
            int lastIdx = rev.Count - 1;
            if (rev.Count >= 2 && lastIdx > firstIdx)
            {
                Vector2 prevPos = Nodes[rev[lastIdx - 1]].PosXZ;
                Vector2 endPosNode = Nodes[rev[lastIdx]].PosXZ;
                Vector2 segDir = endPosNode - prevPos;
                Vector2 toEnd = snappedEndXZ - prevPos;
                if (Vector2.Dot(toEnd, segDir) > 0f && toEnd.sqrMagnitude < segDir.sqrMagnitude)
                    lastIdx -= 1;
            }

            for (int i = firstIdx; i <= lastIdx; i++)
            {
                Vector2 p = Nodes[rev[i]].PosXZ;
                if (outRouteXZ.Count == 0 || (p - outRouteXZ[outRouteXZ.Count - 1]).sqrMagnitude > 0.25f)
                    outRouteXZ.Add(p);
            }
            if ((snappedEndXZ - outRouteXZ[outRouteXZ.Count - 1]).sqrMagnitude > 0.25f)
                outRouteXZ.Add(snappedEndXZ);

            totalLengthMeters = ComputePolylineLength(outRouteXZ);
            return outRouteXZ.Count >= 2;
        }

        public static float ComputePolylineLength(List<Vector2> pts)
        {
            float sum = 0f;
            for (int i = 0; i < pts.Count - 1; i++)
                sum += Vector2.Distance(pts[i], pts[i + 1]);
            return sum;
        }

        private void EnsureBuffers(int n)
        {
            if (_gScore != null && _gScore.Length >= n) return;
            _gScore = new float[n];
            _cameFrom = new int[n];
            _stamp = new int[n];
            _closedStamp = new int[n];
            int heapCap = Mathf.Max(256, n * 2);
            _heapNodes = new int[heapCap];
            _heapF = new float[heapCap];
            _currentStamp = 0;
        }

        private void HeapPush(int node, float f)
        {
            if (_heapCount >= _heapNodes.Length)
            {
                int newCap = _heapNodes.Length * 2;
                Array.Resize(ref _heapNodes, newCap);
                Array.Resize(ref _heapF, newCap);
            }
            int i = _heapCount++;
            _heapNodes[i] = node;
            _heapF[i] = f;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_heapF[parent] <= _heapF[i]) break;
                SwapHeap(parent, i);
                i = parent;
            }
        }

        private int HeapPop()
        {
            int top = _heapNodes[0];
            _heapCount--;
            if (_heapCount > 0)
            {
                _heapNodes[0] = _heapNodes[_heapCount];
                _heapF[0] = _heapF[_heapCount];
                int i = 0;
                while (true)
                {
                    int left = (i << 1) + 1;
                    int right = left + 1;
                    int smallest = i;
                    if (left < _heapCount && _heapF[left] < _heapF[smallest]) smallest = left;
                    if (right < _heapCount && _heapF[right] < _heapF[smallest]) smallest = right;
                    if (smallest == i) break;
                    SwapHeap(i, smallest);
                    i = smallest;
                }
            }
            return top;
        }

        private void SwapHeap(int a, int b)
        {
            int tn = _heapNodes[a]; _heapNodes[a] = _heapNodes[b]; _heapNodes[b] = tn;
            float tf = _heapF[a]; _heapF[a] = _heapF[b]; _heapF[b] = tf;
        }
    }
}
