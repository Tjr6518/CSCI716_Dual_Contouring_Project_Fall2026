///<summary>
/// This is the main dual contouring engine script.
///</summary>

using System;
using System.Collections.Generic;
using UnityEngine;


namespace DualContouring
{
    public class MeshData
    {
        public readonly List<Vector3> Vertices = new();
        public readonly List<int> Triangles = new();
        public readonly List<Vector3> Normals = new();
    
        public void Clear()
        {
            Vertices.Clear();
            Triangles.Clear();
            Normals.Clear();
        }
    }


    public class DualContouringSolver
    {
        private readonly VoxelGrid grid;
        private readonly MeshData _meshData = new();

        private readonly int[] _cellToVertexIndex;
        private readonly int[] _cellStamp;
        private int _currentStamp;

        private readonly int _dimX;
        private readonly int _dimY;
        private readonly int _dimZ;

        // Local 12 edges of a cube cell, indexing 8 corner offsets (0 to 1)
        private static readonly int[] Edges = 
        {
                // Edge start (x,y,z) Edge end (x,y,z)
                0,0,0, 1,0,0, 0,1,0, 1,1,0, 0,0,1, 1,0,1, 0,1,1, 1,1,1, // x-aligned edges
                0,0,0, 0,1,0, 1,0,0, 1,1,0, 0,0,1, 0,1,1, 1,0,1, 1,1,1, // y-aligned edges
                0,0,0, 0,0,1, 1,0,0, 1,0,1, 0,1,0, 0,1,1, 1,1,0, 1,1,1  // z-aligned edges
        };

        public DualContouringSolver(VoxelGrid grid)
        {
            this.grid = grid;
            _dimX = grid.Dimensions.x;
            _dimY = grid.Dimensions.y;
            _dimZ = grid.Dimensions.z;

            int totalCells = _dimX * _dimY * _dimZ;
            _cellToVertexIndex = new int[totalCells];
            _cellStamp = new int[totalCells];
        }

        private int FlattenCellIndex(int x, int y, int z)
        {
            return (x * _dimY + y) * _dimZ + z;
        }

        /// <summary>
        /// Main execution loop. Calculates dual vertices inside voxels and connects them across active edges
        /// </summary>
        /// <returns></returns>
        public MeshData GenerateMesh()
        {
            _meshData.Clear();
            _currentStamp++;

            if (_currentStamp == int.MaxValue)
            {
                Array.Clear(_cellStamp, 0, _cellStamp.Length);
                _currentStamp = 1;
            }

            var (min, max) = grid.GetBounds();

            int maxX = Mathf.Min(max.x, _dimX);
            int maxY = Mathf.Min(max.y, _dimY);
            int maxZ = Mathf.Min(max.z, _dimZ);

            for (int x = min.x; x < maxX; x++)
            {
                for (int y = min.y; y < maxY; y++)
                {
                    for (int z = min.z; z < maxZ; z++)
                    {
                        if (TryCalculateCellVertex(x, y, z, out Vector3 cellVertex, out Vector3 cellNormal))
                        {
                            int newIndex = _meshData.Vertices.Count;
                            _meshData.Vertices.Add(cellVertex);
                            _meshData.Normals.Add(cellNormal);

                            int flatIdx = FlattenCellIndex(x, y, z);
                            _cellToVertexIndex[flatIdx] = newIndex;
                            _cellStamp[flatIdx] = _currentStamp;
                        }
                    }
                }
            }

            if (_meshData.Vertices.Count == 0)
            {
                return _meshData;
            }

            int edgeMaxX = Mathf.Min(max.x, _dimX);
            int edgeMaxY = Mathf.Min(max.y, _dimY);
            int edgeMaxZ = Mathf.Min(max.z, _dimZ);

            for (int x = min.x; x < edgeMaxX; x++)
            {
                for (int y = min.y; y < edgeMaxY; y++)
                {
                    for (int z = min.z; z < edgeMaxZ; z++)
                    {
                        Vector3Int cell = new(x, y, z);

                        BuildEdgeQuad(cell, new Vector3Int(1, 0, 0));
                        BuildEdgeQuad(cell, new Vector3Int(0, 1, 0));
                        BuildEdgeQuad(cell, new Vector3Int(0, 0, 1));
                    }
                }
            }

            return _meshData;
        }


        // [UTILITIES]

        /// <summary>
        /// Checks a single voxel cell (8 corners). 
        /// If any edges exhibit sign changes, calculates the Hermite intersection points 
        ///     and averages them to place the dual vertex.
        /// </summary>
        /// <param name="cell"></param> Voxel cell to sample for edge sign changes
        /// <param name="dualVertex"></param> dual vertex (potentially) placed in the cell
        /// <param name="dualNormal"></param> noraml of the dual vertex
        /// <returns> Boolean value telling whether a dual vertex was generated </returns>
        private bool TryCalculateCellVertex(int cx, int cy, int cz, out Vector3 dualVertex, out Vector3 dualNormal)
        {
            dualVertex = Vector3.zero;
            dualNormal = Vector3.forward;

            int intersectionCount = 0;
            Vector3 sumNormal = Vector3.zero;

            Mat3 ata = new Mat3(0f);
            Vec3 atb = new Vec3(0f);
            Vec4 pointaccum = new Vec4(0f);

            for (int i = 0; i < 12; i++)
            {
                int edgeOffset = i * 6;
                int ax = cx + Edges[edgeOffset];
                int ay = cy + Edges[edgeOffset + 1];
                int az = cz + Edges[edgeOffset + 2];

                int bx = cx + Edges[edgeOffset + 3];
                int by = cy + Edges[edgeOffset + 4];
                int bz = cz + Edges[edgeOffset + 5];
            
                if (ax > _dimX || ay > _dimY || az > _dimZ ||
                    bx > _dimX || by > _dimY || bz > _dimZ)
                {
                    continue;
                }

                float dA = grid.GetDensity(ax, ay, az);
                float dB = grid.GetDensity(bx, by, bz);

                if ((dA < 0f && dB >= 0f) || (dA >= 0f && dB < 0f))
                {
                    Vector3 posA = grid.GetWorldPosition(ax, ay, az);
                    Vector3 posB = grid.GetWorldPosition(bx, by, bz);

                    float t = Mathf.Approximately(dA, dB) ? 0.5f : Mathf.Clamp01(dA / (dA - dB));
                    Vector3 intersection = Vector3.Lerp(posA, posB, t);
                    Vector3 normal = grid.CalculateNormal(intersection);

                    sumNormal += normal;
                    intersectionCount++;

                    Vec3 p = new Vec3(intersection.x, intersection.y, intersection.z);
                    Vec3 n = new Vec3(normal.x, normal.y, normal.z);

                    Qef.Add(n, p, ref ata, ref atb, ref pointaccum);
                }
            }
            
            if (intersectionCount == 0)
            {
                return false;
            }

            Qef.Solve(ata, atb, pointaccum, out Vec3 x);
            Vector3 solvedVertex = new Vector3(x.x, x.y, x.z);

            Vector3 cellMin = grid.GetWorldPosition(cx, cy, cz);
            Vector3 cellMax = grid.GetWorldPosition(cx + 1, cy + 1, cz + 1);

            if (solvedVertex.x < cellMin.x || solvedVertex.x > cellMax.x ||
                solvedVertex.y < cellMin.y || solvedVertex.y > cellMax.y ||
                solvedVertex.z < cellMin.z || solvedVertex.z > cellMax.z)
            {
                float invW = 1.0f / pointaccum.w;
                solvedVertex = new Vector3(pointaccum.x * invW, pointaccum.y * invW, pointaccum.z * invW);
            }

            dualVertex = solvedVertex;
            dualNormal = (sumNormal / intersectionCount).normalized;
            return true;
        }

        private bool TryGetCellVertexIndex(int x, int y, int z, out int vertexIndex)
        {
            if ((uint)x >= (uint)_dimX || (uint)y >= (uint)_dimY || (uint)z >= (uint)_dimZ)
            {
                vertexIndex = -1;
                return false;
            }

            int flatIdx = FlattenCellIndex(x, y, z);
            if (_cellStamp[flatIdx] == _currentStamp)
            {
                vertexIndex = _cellToVertexIndex[flatIdx];
                return true;
            }

            vertexIndex = -1;
            return false;
        }

        private void BuildEdgeQuad(Vector3Int nodeA, Vector3Int axis)
        {
            // Evaluate density across the edge shared between cell corner nodes
            Vector3Int nodeB = nodeA + axis;

            if (nodeB.x > _dimX || nodeB.y > _dimY || nodeB.z > _dimZ)
            {
                return;
            }

            float dA = grid.GetDensity(nodeA.x, nodeA.y, nodeA.z);
            float dB = grid.GetDensity(nodeB.x, nodeB.y, nodeB.z);

            if ((dA < 0f && dB >= 0f) || (dA >= 0f && dB < 0f))
            {
                Span<Vector3Int> neighborCells = stackalloc Vector3Int[4];
                Get4CellsSharingEdge(nodeA, axis, neighborCells);

                Span<int> vIndices = stackalloc int[4];
                for (int i = 0; i < 4; i++)
                {
                    Vector3Int c = neighborCells[i];
                    if (!TryGetCellVertexIndex(c.x, c.y, c.z, out vIndices[i]))
                        return;
                }

                bool solidToAir = dA < 0f;
                if (solidToAir)
                {
                    _meshData.Triangles.Add(vIndices[0]);
                    _meshData.Triangles.Add(vIndices[1]);
                    _meshData.Triangles.Add(vIndices[2]);

                    _meshData.Triangles.Add(vIndices[0]);
                    _meshData.Triangles.Add(vIndices[2]);
                    _meshData.Triangles.Add(vIndices[3]);
                }
                else
                {
                    _meshData.Triangles.Add(vIndices[0]);
                    _meshData.Triangles.Add(vIndices[2]);
                    _meshData.Triangles.Add(vIndices[1]);

                    _meshData.Triangles.Add(vIndices[0]);
                    _meshData.Triangles.Add(vIndices[3]);
                    _meshData.Triangles.Add(vIndices[2]);

                }
            }
        }


        /// <summary>
        /// Get the indices of the 4 voxel cells surrounding an edge aligned with x, y, or z
        /// </summary>
        /// <param name="c"></param> Start point of the edge
        /// <param name="axis"></param> Offset between cells along the axis
        /// <returns> Indices of the 4 voxel cells surrounding the edge </returns>
        private static void Get4CellsSharingEdge(Vector3Int c, Vector3Int axis, Span<Vector3Int> cells)
        {
            if (axis.x == 1) // x-aligned edge
            {
                cells[0] = new Vector3Int(c.x    , c.y    , c.z    );
                cells[1] = new Vector3Int(c.x    , c.y - 1, c.z    );
                cells[2] = new Vector3Int(c.x    , c.y - 1, c.z - 1);
                cells[3] = new Vector3Int(c.x    , c.y    , c.z - 1);
            }
            else if (axis.y == 1) // y-aligned edge
            {
                cells[0] = new Vector3Int(c.x    , c.y    , c.z    );
                cells[1] = new Vector3Int(c.x    , c.y    , c.z - 1);
                cells[2] = new Vector3Int(c.x - 1, c.y    , c.z - 1);
                cells[3] = new Vector3Int(c.x - 1, c.y    , c.z    );
            }
            else // z-aligned edge
            {
                cells[0] = new Vector3Int(c.x    , c.y    , c.z    );
                cells[1] = new Vector3Int(c.x - 1, c.y    , c.z    );
                cells[2] = new Vector3Int(c.x - 1, c.y - 1, c.z    );
                cells[3] = new Vector3Int(c.x    , c.y - 1, c.z    );
            }
        }
    }
}
