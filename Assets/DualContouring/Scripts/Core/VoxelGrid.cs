/// <summary>
/// Voxel grid representation. This evaluates SDFs at grid nodes (voxel corners) and stores them in an array of densities.
/// 
/// </summary>

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DualContouring
{
    // Type of CSG operation to perform
    public enum CSGMode { Union, Difference, Intersection}
    public class VoxelGrid
    {
        // Dimensions of the grid (i.e. number of voxels along x, y, and z)
        public Vector3Int Dimensions { get; private set; }

        // Physical size of each voxel cell in Unity units
        public float VoxelScale { get; private set; }
        public Vector3 GridOrigin { get; set; }

        public GameObject CanvasObject;

        public GameObject BrushObject;
        public MeshShape shape;

        public List<Vector3> CanvasMeshVertices;

        public List<Vector3> BrushMeshVertices;

        public BVHTree BrushTree;
        public BVHTree CanvasTree;
        public CSGMode CurrentCSGMode = CSGMode.Union;

        private readonly List<int> _triangleScratchBuffer = new();
        private int[] _triangleArrayBuffer = Array.Empty<int>();

        private MeshFilter _canvasMeshFilter;
        private MeshFilter _brushMeshFilter;

        // 3D array storing density/SDF values
        private readonly float[,,] baseDensities;
        private readonly float[,,] activeDensities;
        public VoxelGrid(Vector3Int dimensions, float voxelScale)
        {
            Dimensions = dimensions;
            VoxelScale = voxelScale;

            // Add +1 to to grid points so an NxNxN voxel volume has (N+1)x(N+1)x(N+1) corner nodes
            baseDensities = new float[dimensions.x + 1, dimensions.y + 1, dimensions.z + 1];
            activeDensities = new float[dimensions.x + 1, dimensions.y + 1, dimensions.z + 1];
        }
        public VoxelGrid(
            Vector3Int dimensions,
            float voxelScale,
            GameObject canvasObject,
            GameObject brushObject,
            MeshShape shape,
            CSGMode current,
            Vector3 gridOrigin = default)
            : this(dimensions, voxelScale)
        {
            GridOrigin = gridOrigin;
            CanvasObject = canvasObject;
            BrushObject = brushObject;
            this.shape = shape;
            CurrentCSGMode = current;
            
            _canvasMeshFilter = canvasObject.GetComponent<MeshFilter>();
            _brushMeshFilter = brushObject.GetComponent<MeshFilter>();
            
            CanvasMeshVertices = new List<Vector3>();
            BrushMeshVertices = new List<Vector3>();

            CanvasTree = BuildOrUpdateTree(null, _canvasMeshFilter.sharedMesh, CanvasMeshVertices);
            if (shape == MeshShape.CustomMesh)
            {
                BrushTree = BuildOrUpdateTree(null, _brushMeshFilter.sharedMesh, BrushMeshVertices);
            }
        }

        private BVHTree BuildOrUpdateTree(BVHTree existingTree, Mesh mesh, List<Vector3> vertexBuffer)
        {
            mesh.GetVertices(vertexBuffer);
            mesh.GetTriangles(_triangleScratchBuffer, 0);

            int indexCount = _triangleScratchBuffer.Count;
            if (_triangleArrayBuffer.Length < indexCount)
                _triangleArrayBuffer = new int[indexCount];

            _triangleScratchBuffer.CopyTo(_triangleArrayBuffer);

            if (existingTree == null)
                return new BVHTree(_triangleArrayBuffer, vertexBuffer, mesh.bounds, indexCount);

            existingTree.Build(_triangleArrayBuffer, vertexBuffer, mesh.bounds, indexCount);
            return existingTree;
        }

        /// <summary>
        /// Helper check for whether a grid node lies on the grid boundary
        /// </summary>
        private static bool IsBoundaryNode(int x, int y, int z, int dimX, int dimY, int dimZ)
        {
            return x == 0 || x == dimX ||
                   y == 0 || y == dimY ||
                   z == 0 || z == dimZ;
        }

        public void InitializeBaseField()
        {
            Transform canvasTr = CanvasObject.transform;
            Matrix4x4 worldToLocal = canvasTr.worldToLocalMatrix;
            float uniformScale = canvasTr.lossyScale.x;

            Vector3 origin = GridOrigin;
            int dimX = Dimensions.x;
            int dimY = Dimensions.y;
            int dimZ = Dimensions.z;
            float scale = VoxelScale;

            Parallel.For(0, dimX + 1, x =>
            {
                for (int y = 0; y <= dimY; y++)
                {
                    for (int z = 0; z <= dimZ; z++)
                    {
                        if (IsBoundaryNode(x, y, z, dimX, dimY, dimZ))
                        {
                            baseDensities[x, y, z] = scale;
                            activeDensities[x, y, z] = scale;
                            continue;
                        }

                        Vector3 worldPos = origin + new Vector3(x, y, z) * scale;
                        float d = MeshSDF.SDF(worldPos, in worldToLocal, uniformScale, CanvasMeshVertices, CanvasTree);
                        baseDensities[x, y, z] = d;
                        activeDensities[x, y, z] = d;
                    }
                }
            });
        }

        public void ApplyBrushCSG()
        {
            Transform brushTr = BrushObject.transform;
            Matrix4x4 rigidWorldToLocal = Matrix4x4.TRS(brushTr.position, brushTr.rotation, Vector3.one).inverse;
            Matrix4x4 fullWorldToLocal = brushTr.worldToLocalMatrix;

            Vector3 halfExtents = brushTr.lossyScale * 0.5f;
            if (shape == MeshShape.Cylinder || shape == MeshShape.Capsule)
            {
                halfExtents.y *= 2f;
            }

            float uniformScale = brushTr.lossyScale.x;
            Vector3 origin = GridOrigin;
            float scale = VoxelScale;
            CSGMode mode = CurrentCSGMode;
            MeshShape activeShape = shape;

            int dimX = Dimensions.x;
            int dimY = Dimensions.y;
            int dimZ = Dimensions.z;

            if (mode == CSGMode.Intersection)
            {
                Parallel.For(0, dimX + 1, x =>
                {
                    for (int y = 0; y < dimY; y++)
                    {
                        for (int z = 0; z < dimZ; z++)
                        {
                            Vector3 worldPos = origin + new Vector3(x, y, z) * scale;
                            float brushDist = EvaluateBrushSDF(worldPos, rigidWorldToLocal, fullWorldToLocal, halfExtents, uniformScale, activeShape);
                            activeDensities[x, y, z] = PrimitiveSDF.Intersection(baseDensities[x, y, z], brushDist);
                        }
                    }
                });
            }
            else
            {
                Array.Copy(baseDensities, activeDensities, baseDensities.Length);
                var (min, max) = GetBrushBounds();
                if (min.x > max.x || min.y > max.y || min.z > max.z)
                    return;

                Parallel.For(min.x, max.x + 1, x =>
                {
                    for (int y = min.y; y <= max.y; y++)
                    {
                        for (int z = min.z; z <= max.z; z++)
                        {
                            Vector3 worldPos = origin + new Vector3(x, y, z) * scale;
                            float brushDist = EvaluateBrushSDF(worldPos, rigidWorldToLocal, fullWorldToLocal, halfExtents, uniformScale, activeShape);

                            float updated = mode == CSGMode.Difference
                            ? PrimitiveSDF.Difference(baseDensities[x, y, z], brushDist)
                            : PrimitiveSDF.Union(baseDensities[x, y, z], brushDist);

                            baseDensities[x, y, z] = updated;
                            activeDensities[x, y, z] = updated;
                        }
                    }
                });
            }


        }

        private float EvaluateBrushSDF(
            Vector3 worldPos, in Matrix4x4 rigidWorldToLocal, in Matrix4x4 fullWorldToLocal, 
            Vector3 halfExtents, float uniformScale, MeshShape activeShape)
        {
            
            Vector3 rigidLocalPos = rigidWorldToLocal.MultiplyPoint3x4(worldPos);
            
            return activeShape switch
            {
                MeshShape.Sphere => PrimitiveSDF.Sphere(
                    rigidLocalPos,
                    Mathf.Min(halfExtents.x, Mathf.Min(halfExtents.y, halfExtents.z))
                    ),

                MeshShape.Cube => PrimitiveSDF.Cube(
                    rigidLocalPos,
                    halfExtents
                    ),

                MeshShape.Cylinder => PrimitiveSDF.Cylinder(
                    rigidLocalPos,
                    Mathf.Min(halfExtents.x, halfExtents.z),
                    halfExtents.y
                    ),

                MeshShape.Torus => PrimitiveSDF.Torus(
                    rigidLocalPos,
                    Mathf.Min(halfExtents.x, halfExtents.z) * 0.7f,
                    Mathf.Min(halfExtents.x, halfExtents.z) * 0.3f
                    ),

                MeshShape.Capsule => PrimitiveSDF.Capsule(
                    rigidLocalPos,
                    Mathf.Min(halfExtents.x, halfExtents.z),
                    Mathf.Max(0f, halfExtents.y - Mathf.Min(halfExtents.x, halfExtents.z))
                    ),

                MeshShape.CustomMesh => MeshSDF.SDF(
                    worldPos,
                    in fullWorldToLocal,
                    uniformScale,
                    BrushMeshVertices,
                    BrushTree
                    ),

                _ => PrimitiveSDF.Cube(rigidLocalPos, halfExtents) // Default to cube SDF
            };
        }

        public float GetDensity(int x, int y, int z) => activeDensities[x, y, z];

        public Vector3 GetWorldPosition(int x, int y, int z) 
        { 
            return GridOrigin + new Vector3(x, y, z) * VoxelScale;
        }

        public float SampleDensityTrilinear(Vector3 worldPos)
        {
            Vector3 gridPos = (worldPos - GridOrigin) / VoxelScale;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(gridPos.x), 0, Dimensions.x - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(gridPos.y), 0, Dimensions.y - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(gridPos.z), 0, Dimensions.z - 1);

            int x1 = x0 + 1;
            int y1 = y0 + 1;
            int z1 = z0 + 1;

            float tx = Mathf.Clamp01(gridPos.x - x0);
            float ty = Mathf.Clamp01(gridPos.y - y0);
            float tz = Mathf.Clamp01(gridPos.z - z0);

            float c00 = Mathf.Lerp(activeDensities[x0, y0, z0], activeDensities[x1, y0, z0], tx);
            float c10 = Mathf.Lerp(activeDensities[x0, y1, z0], activeDensities[x1, y1, z0], tx);
            float c01 = Mathf.Lerp(activeDensities[x0, y0, z1], activeDensities[x1, y0, z1], tx);
            float c11 = Mathf.Lerp(activeDensities[x0, y1, z1], activeDensities[x1, y1, z1], tx);

            float c0 = Mathf.Lerp(c00, c10, ty);
            float c1 = Mathf.Lerp(c01, c11, ty);

            return Mathf.Lerp(c0, c1, tz);
        }

        public Vector3 CalculateNormal(Vector3 worldPos)
        {
            float eps = VoxelScale * 0.5f;

            float dx = SampleDensityTrilinear(worldPos + new Vector3(eps, 0f, 0f)) -
                       SampleDensityTrilinear(worldPos - new Vector3(eps, 0f, 0f));
            float dy = SampleDensityTrilinear(worldPos + new Vector3(0f, eps, 0f)) -
                       SampleDensityTrilinear(worldPos - new Vector3(0f, eps, 0f));
            float dz = SampleDensityTrilinear(worldPos + new Vector3(0f, 0f, eps)) -
                       SampleDensityTrilinear(worldPos - new Vector3(0f, 0f, eps));

            Vector3 normal = new Vector3(dx, dy, dz);
            return normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
        }

        public (Vector3Int gridMin, Vector3Int gridMax) GetBrushBounds()
        {
            Transform brushTr = BrushObject.transform;
            Vector3 halfExtents = brushTr.lossyScale * 0.5f;
            if (shape == MeshShape.Cylinder || shape == MeshShape.Capsule)
            {
                halfExtents.y *= 2f;
            }

            // Compute world-space AABB of the rotated brush shape directly from its transform
            Vector3 right = brushTr.right * halfExtents.x;
            Vector3 up = brushTr.up * halfExtents.y;
            Vector3 forward = brushTr.forward * halfExtents.z;

            Vector3 worldExtents = new Vector3(
                Mathf.Abs(right.x) + Mathf.Abs(up.x) + Mathf.Abs(forward.x),
                Mathf.Abs(right.y) + Mathf.Abs(up.y) + Mathf.Abs(forward.y),
                Mathf.Abs(right.z) + Mathf.Abs(up.z) + Mathf.Abs(forward.z)
                );

            Vector3 center = brushTr.position;
            Vector3 bmin = (center - worldExtents - GridOrigin) / VoxelScale;
            Vector3 bmax = (center + worldExtents - GridOrigin) / VoxelScale;

            if (bmax.x < 1f || bmin.x > Dimensions.x - 1 ||
                bmax.y < 1f || bmin.y > Dimensions.y - 1 ||
                bmax.z < 1f || bmin.z > Dimensions.z - 1)
            {
                return (Vector3Int.one, Vector3Int.zero);
            }

            Vector3Int gridMin = new Vector3Int(
                Mathf.Clamp(Mathf.FloorToInt(bmin.x) - 1, 1, Dimensions.x - 1),
                Mathf.Clamp(Mathf.FloorToInt(bmin.y) - 1, 1, Dimensions.y - 1),
                Mathf.Clamp(Mathf.FloorToInt(bmin.z) - 1, 1, Dimensions.z - 1)
                );

            Vector3Int gridMax = new Vector3Int(
                Mathf.Clamp(Mathf.CeilToInt(bmax.x) + 1, 1, Dimensions.x - 1),
                Mathf.Clamp(Mathf.CeilToInt(bmax.y) + 1, 1, Dimensions.y - 1),
                Mathf.Clamp(Mathf.CeilToInt(bmax.z) + 1, 1, Dimensions.z - 1)
                );

            return (gridMin, gridMax);

        }

        // [UTILITIES]

        public (Vector3Int gridMin, Vector3Int gridMax) GetBounds()
        {
            return (Vector3Int.zero, Dimensions);
        }


        public void SetBrushObject(GameObject newBrushObject, MeshShape newShape)
        {
            BrushObject = newBrushObject;
            shape = newShape;
            _brushMeshFilter = newBrushObject.GetComponent<MeshFilter>();

            if (newShape == MeshShape.CustomMesh)
            {
                BrushTree = BuildOrUpdateTree(BrushTree, _brushMeshFilter.sharedMesh, BrushMeshVertices);
            }
        }

        public float GetHeight(Vector3 worldPoint)
        {
            Vector3 gridPoint = (worldPoint - GridOrigin) / VoxelScale;
            if (gridPoint .x < 0 || gridPoint.x > Dimensions.x || gridPoint.z < 0 || gridPoint.z > Dimensions.z)
            {
                return -1;
            }
            float prev_y = GridOrigin.y + Dimensions.y * VoxelScale;
            Vector3 p = new Vector3(worldPoint.x, prev_y, worldPoint.z);
            float prev_d = SampleDensityTrilinear(p);

            for (int i = Dimensions.y - 1; i >= 0; i--)
            {
                float current_y = GridOrigin.y + i * VoxelScale;
                p.y = current_y;
                float current_d = SampleDensityTrilinear(p);

                if (prev_d > 0 && current_d <= 0)
                {
                    float t = prev_d / (prev_d - current_d);
                    float height = Mathf.Lerp(prev_y, current_y, t);
                    return height;
                }
                else
                {
                    prev_y = current_y;
                    prev_d = current_d;
                }
            }
            return -1;
        }
    }


}
