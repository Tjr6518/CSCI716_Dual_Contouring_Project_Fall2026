using DualContouring;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public class DCRTGenerator : MonoBehaviour
{
    private sealed class MeshSnapshot
    {
        public Vector3[] vertices;
        public int[] triangles;
        public Vector3[] normals;
    }

    [SerializeField] private GameObject canvas;

    [Header("Grid Settings")]
    public Vector3Int gridSize = new Vector3Int(32, 32, 32);
    public float voxelScale = 1f;

    [Header("Sculpting Brush")]
    public MeshShape brushShape = MeshShape.Cube;
    public Vector3 brushCenter = new Vector3(16f, 19f, 16f);
    public Vector3 brushHalfExtents = new Vector3(4f, 4f, 4f);
    public bool showBrushPreview = true;

    [Header("CSG Operation Mode")]
    public CSGMode csgMode = CSGMode.Union;

    [Header("Dual Contouring Visualization")]
    public bool visualizeDualVertices;
    [Range(0.05f, 0.5f)] public float vertexMarkerScale = 0.18f;
    public Material vertexMarkerMaterial;

    public bool visualizeWireframe;
    public Material wireframeMaterial;
    public bool showQuadDiagonals = true;
    private Mesh wireframeMesh;
    private readonly List<int> wireframeIndices = new();
    private readonly HashSet<long> uniqueEdges = new();


    private const int MaxInstancesPerBatch = 1023;

    private VoxelGrid grid;
    private DualContouringSolver solver;
    private MeshFilter canvasMeshFilter;
    private MeshCollider canvasMeshCollider;
    private MeshRenderer canvasMeshRenderer;
    private Mesh generatedMesh;
    private Mesh initialCanvasMesh;
    private GameObject brush;
    private MeshFilter brushMeshFilter;
    private MeshRenderer brushMeshRenderer;
    private Mesh cubePreviewMesh;
    private Mesh spherePreviewMesh;
    private Mesh cylinderPreviewMesh;
    private Mesh capsulePreviewMesh;
    private readonly Matrix4x4[] vertexMatrices = new Matrix4x4[MaxInstancesPerBatch];
    private Vector3[] cachedWorldVertices = Array.Empty<Vector3>();
    private int cachedVertexCount;

    private MeshSnapshot brushUndoSnapshot;

    private LinkedList<MeshSnapshot> snapshots;

    private readonly int MAXSIZE = 50;
    private MeshShape initialBrushShape;
    private Vector3 initialBrushCenter;
    private Vector3 initialBrushHalfExtents;
    private CSGMode initialCsgMode;
    private bool changed = true;
    private bool applyBrushOnUpdate = true;
    private bool brushOperationPending;
    private bool initialized;
    private Vector3Int lastGridSize;
    private float lastVoxelScale;
    private MeshShape lastBrushShape;
    private Vector3 lastBrushCenter;
    private Vector3 lastBrushHalfExtents;
    private CSGMode lastCsgMode;
    private bool lastShowQuadDiagonals;

    public GameObject CanvasObject => canvas;

    public void ConfigureCanvas(GameObject canvasObject)
    {
        canvas = canvasObject;
    }

    public bool IsGeneratedMeshCollider(Collider candidate)
    {
        return candidate != null && canvasMeshCollider != null &&
            candidate == canvasMeshCollider;
    }

    public bool ApplyShape(
        Vector3 worldPosition,
        Quaternion rotation,
        float size,
        MeshShape shape,
        CSGMode operation)
    {
        if (!initialized || changed || brushOperationPending)
        {
            Debug.LogWarning("Wait for mesh generation to finish before applying a brush.");
            return false;
        }

        if (brushUndoSnapshot is not null)
        {
            snapshots.AddLast(brushUndoSnapshot);
        }
        if (snapshots.Count > MAXSIZE)
        {
            snapshots.RemoveFirst();
        }
        brushUndoSnapshot = CaptureMesh(canvasMeshFilter.sharedMesh);

        brushShape = shape;
        csgMode = operation;
        brush.transform.SetPositionAndRotation(worldPosition, rotation);
        brush.transform.localScale = Vector3.one * size;
        brushCenter = brush.transform.localPosition;
        brushHalfExtents = Vector3.one * (size * 0.5f);
        lastBrushCenter = brushCenter;
        lastBrushHalfExtents = brushHalfExtents;
        brush.transform.hasChanged = false;
        applyBrushOnUpdate = true;
        brushOperationPending = true;
        changed = true;
        return true;
    }

    /// <summary>
    /// Undo the last brush CSG operation
    /// </summary>
    public bool UndoLastBrush()
    {
        //TODO: This does not yet properly undo the last CSG op

        if (brushUndoSnapshot == null || !initialized || changed || brushOperationPending)
        {
            Debug.LogWarning("There is no completed brush operation available to undo.");
            return false;
        }

        RestoreCanvasMesh(brushUndoSnapshot);
        if (snapshots.Count <= 0)
        {
            brushUndoSnapshot = null;
        }
        else
        {
            brushUndoSnapshot = snapshots.Last.Value;
            snapshots.RemoveLast();
        }
        brush.transform.SetParent(transform, false);
        brush.transform.localPosition = brushCenter;
        brush.transform.localScale = brushHalfExtents * 2f;
        brush.transform.hasChanged = false;
        SetBrushPreviewMesh(brushShape);
        InitializeGrid();
        grid.InitializeBaseField();
        applyBrushOnUpdate = false;
        changed = true;
        return true;
    }

    /// <summary>
    /// Reset the canvas mesh to it's initial state
    /// </summary>
    public bool ResetMesh()
    {
        if (!initialized || changed || brushOperationPending)
        {
            Debug.LogWarning("Wait for mesh generation to finish before resetting the mesh.");
            return false;
        }

        if (brushUndoSnapshot is not null)
        {
            snapshots.AddLast(brushUndoSnapshot);
        }
        if (snapshots.Count > MAXSIZE)
        {
            snapshots.RemoveFirst();
        }
        brushUndoSnapshot = CaptureMesh(canvasMeshFilter.sharedMesh);

        canvasMeshFilter.sharedMesh = initialCanvasMesh;
        canvasMeshCollider.sharedMesh = initialCanvasMesh;
        brushShape = initialBrushShape;
        csgMode = initialCsgMode;
        brushCenter = initialBrushCenter;
        brushHalfExtents = initialBrushHalfExtents;
        brush.transform.SetParent(transform, false);
        brush.transform.localPosition = brushCenter;
        brush.transform.localRotation = Quaternion.identity;
        brush.transform.localScale = brushHalfExtents * 2f;
        brush.transform.hasChanged = false;
        SetBrushPreviewMesh(brushShape);

        Mesh oldGeneratedMesh = generatedMesh;
        
        generatedMesh = CreateOutputMesh();
        InitializeGrid();
        grid.InitializeBaseField();
        applyBrushOnUpdate = false;
        changed = true;
        if (oldGeneratedMesh != null)
        {
            Destroy(oldGeneratedMesh);
        }

        return true;
    }

    private void Start()
    {
        if (canvas == null)
        {
            Debug.LogError("DCRTGenerator requires a canvas mesh object.");
            enabled = false;
            return;
        }

        snapshots = new LinkedList<MeshSnapshot>();

        // Initialize the canvas mesh that is to be sculpted
        canvasMeshFilter = canvas.GetComponent<MeshFilter>();
        canvasMeshRenderer = canvas.GetComponent<MeshRenderer>();
        if (canvasMeshFilter == null || canvasMeshRenderer == null ||
            canvasMeshFilter.sharedMesh == null)
        {
            Debug.LogError("The canvas object requires a MeshFilter, MeshRenderer, and mesh.");
            enabled = false;
            return;
        }

        initialCanvasMesh = Instantiate(canvasMeshFilter.sharedMesh);
        initialCanvasMesh.name = "Initial Canvas Mesh";
        canvasMeshCollider = canvas.GetComponent<MeshCollider>();
        if (canvasMeshCollider == null)
        {
            canvasMeshCollider = canvas.AddComponent<MeshCollider>();
        }

        foreach (Collider sourceCollider in canvas.GetComponents<Collider>())
        {
            if (sourceCollider != canvasMeshCollider)
            {
                sourceCollider.enabled = false;
            }
        }

        canvasMeshCollider.sharedMesh = canvasMeshFilter.sharedMesh;

        // Pre-cache Unity's primitive meshes for quick swapping the brush preview mesh.
        CacheBuiltinPreviewMeshes();

        // Initialize the brush GameObject
        brush = new GameObject("SculptingBrush");
        brush.transform.SetParent(transform, false);
        brushMeshFilter = brush.AddComponent<MeshFilter>();
        brushMeshRenderer = brush.AddComponent<MeshRenderer>();
        brushMeshRenderer.sharedMaterial = canvasMeshRenderer.sharedMaterial;
        brushMeshRenderer.enabled = showBrushPreview;
        SetBrushPreviewMesh(brushShape);
        SyncBrushTransform();
        generatedMesh = CreateOutputMesh();
        
        // Set initial state for the application
        lastBrushShape = brushShape;
        initialBrushShape = brushShape;
        
        lastBrushCenter = brushCenter;
        initialBrushCenter = brushCenter;
        
        lastBrushHalfExtents = brushHalfExtents;
        initialBrushHalfExtents = brushHalfExtents;
        
        lastCsgMode = csgMode;
        initialCsgMode = csgMode;
        
        lastShowQuadDiagonals = showQuadDiagonals;

        // Initialize the voxel grid and generate the base SDF values
        InitializeGrid();
        grid.InitializeBaseField();

        // Set flags for update loop to trigger on first frame
        initialized = true;
        changed = true;
    }

    /// <summary>
    /// Per-frame update loop.
    /// This acts like a state machine that performs several different operations based on a series of boolean flags.
    /// Changing a setting updates the mesh in real-time 
    /// </summary>
    private void Update()
    {
        // Initialization failed or was not run
        if (!initialized)
        {
            return;
        }

        // Render brush preview mesh if toggled
        brushMeshRenderer.enabled = showBrushPreview;

        // Check for changes in voxel grid settings
        if (gridSize != lastGridSize || !Mathf.Approximately(voxelScale, lastVoxelScale))
        {
            InitializeGrid();
            grid.InitializeBaseField();
            changed = true;
        }

        if (grid.GridOrigin != transform.position)
        {
            grid.GridOrigin = transform.position;
            grid.InitializeBaseField();
            changed = true;
        }


        // Check for changes in brush settings
        if (lastBrushShape != brushShape)
        {
            SetBrushPreviewMesh(brushShape);
            SyncBrushTransform();
            grid.SetBrushObject(brush, brushShape);
            lastBrushShape = brushShape;
            changed = true;
        }

        if (lastBrushCenter != brushCenter || lastBrushHalfExtents != brushHalfExtents)
        {
            SyncBrushTransform();
            lastBrushCenter = brushCenter;
            lastBrushHalfExtents = brushHalfExtents;
            changed = true;
        }
        else if (brush.transform.hasChanged)
        {
            brushCenter = brush.transform.localPosition;
            Vector3 currentScale = brush.transform.localScale;
            if (brushShape == MeshShape.Cylinder || brushShape == MeshShape.Capsule)
            {
                currentScale.y *= 2f;
            }

            brushHalfExtents = currentScale * 0.5f;
            lastBrushCenter = brushCenter;
            lastBrushHalfExtents = brushHalfExtents;
            brush.transform.hasChanged = false;
            changed = true;
            applyBrushOnUpdate = true;
        }

        // Check for change in CSG mode
        if (lastCsgMode != csgMode)
        {
            grid.CurrentCSGMode = csgMode;
            lastCsgMode = csgMode;
            changed = true;
        }

        // Check for changes to the generated mesh and apply the brush CSG operation if so
        if (changed)
        {
            changed = false;
            if (applyBrushOnUpdate)
            {
                grid.ApplyBrushCSG();
            }

            applyBrushOnUpdate = true;
            GenerateOutputMesh();
            brushOperationPending = false;
        }

        // Check if rendering the vertex visualization
        if (visualizeDualVertices && cachedVertexCount > 0 && vertexMarkerMaterial != null)
        {
            DrawDualVertexMarkers();
        }

        // Check if visualizing the generated mesh's wireframe
        if (lastShowQuadDiagonals != showQuadDiagonals)
        {
            lastShowQuadDiagonals = showQuadDiagonals;
            RebuildWireframeMesh();
        }

        if (visualizeWireframe && wireframeMesh != null && wireframeMesh.vertexCount > 0 && wireframeMaterial != null)
        {
            Graphics.DrawMesh(wireframeMesh, canvas.transform.localToWorldMatrix, wireframeMaterial, canvas.layer);
        }
    }

    /// <summary>
    /// Run the contouring algorithm to generate a mesh.
    /// This samples the voxel grid points using signed distance functions (SDFs).
    /// Generated mesh vertices are cached for visualization.
    /// 
    /// </summary>
    private void GenerateOutputMesh()
    {
        MeshData meshData = solver.GenerateMesh();
        cachedVertexCount = meshData.Vertices.Count;
        generatedMesh.Clear();

        if (cachedVertexCount > 0)
        {
            if (cachedWorldVertices.Length < cachedVertexCount)
            {
                cachedWorldVertices = new Vector3[cachedVertexCount];
            }

            Transform canvasTransform = canvas.transform;
            for (int i = 0; i < cachedVertexCount; i++)
            {
                Vector3 worldVertex = meshData.Vertices[i];
                cachedWorldVertices[i] = worldVertex;
                meshData.Vertices[i] = canvasTransform.InverseTransformPoint(worldVertex);
            }

            generatedMesh.SetVertices(meshData.Vertices);
            generatedMesh.SetTriangles(meshData.Triangles, 0);
            generatedMesh.SetNormals(meshData.Normals);
            generatedMesh.RecalculateBounds();
        }

        canvasMeshCollider.sharedMesh = null;
        canvasMeshFilter.sharedMesh = generatedMesh;
        canvasMeshCollider.sharedMesh = generatedMesh;

        RebuildWireframeMesh();
    }

    /// <summary>
    /// Initialize the output mesh container.
    /// </summary>
    private Mesh CreateOutputMesh()
    {
        Mesh mesh = new Mesh { name = "DualContouredMesh", indexFormat = IndexFormat.UInt32 };
        mesh.MarkDynamic();
        return mesh;
    }

    private MeshSnapshot CaptureMesh(Mesh mesh)
    {
        return new MeshSnapshot
        {
            vertices = mesh.vertices,
            triangles = mesh.triangles,
            normals = mesh.normals
        };
    }


    private void RestoreCanvasMesh(MeshSnapshot snapshot)
    {
        Mesh previousMesh = generatedMesh;
        generatedMesh = CreateOutputMesh();
        generatedMesh.SetVertices(snapshot.vertices);
        generatedMesh.SetTriangles(snapshot.triangles, 0);
        if (snapshot.normals.Length == snapshot.vertices.Length)
        {
            generatedMesh.SetNormals(snapshot.normals);
        }
        else if (snapshot.vertices.Length > 0)
        {
            generatedMesh.RecalculateNormals();
        }

        generatedMesh.RecalculateBounds();
        canvasMeshCollider.sharedMesh = null;
        canvasMeshFilter.sharedMesh = generatedMesh;
        canvasMeshCollider.sharedMesh = generatedMesh;
        if (previousMesh != null)
        {
            Destroy(previousMesh);
        }

        RebuildWireframeMesh();
    }

    /// <summary>
    /// Initialize the voxel grid and dual contouring solver objects.
    /// </summary>
    private void InitializeGrid()
    {
        grid = new VoxelGrid(
            gridSize,
            voxelScale,
            canvas,
            brush,
            brushShape,
            csgMode,
            transform.position);
        solver = new DualContouringSolver(grid);
        lastGridSize = gridSize;
        lastVoxelScale = voxelScale;
        lastCsgMode = csgMode;
    }

    /// <summary>
    /// Cache Unity's built-in primitive meshes for easy access
    /// </summary>
    private void CacheBuiltinPreviewMeshes()
    {
        cubePreviewMesh = ExtractBuiltinMesh(PrimitiveType.Cube);
        spherePreviewMesh = ExtractBuiltinMesh(PrimitiveType.Sphere);
        cylinderPreviewMesh = ExtractBuiltinMesh(PrimitiveType.Cylinder);
        capsulePreviewMesh = ExtractBuiltinMesh(PrimitiveType.Capsule);
    }

    /// <summary>
    /// Generate a copy of a built-in Unity primitive mesh for pre-cacheing.
    /// </summary>
    private static Mesh ExtractBuiltinMesh(PrimitiveType type)
    {
        GameObject temporary = GameObject.CreatePrimitive(type);
        Mesh mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
        Destroy(temporary);
        return mesh;
    }

    /// <summary>
    /// Set the preview mesh for the brush
    /// </summary>
    private void SetBrushPreviewMesh(MeshShape shape)
    {
        if (brushMeshFilter == null)
        {
            return;
        }

        brushMeshFilter.sharedMesh = shape switch
        {
            MeshShape.Sphere => spherePreviewMesh,
            MeshShape.Cylinder => cylinderPreviewMesh,
            MeshShape.Capsule => capsulePreviewMesh,
            _ => cubePreviewMesh
        };
    }

    /// <summary>
    /// Sync the transform of the preview brush mesh to the SDF
    /// </summary>
    private void SyncBrushTransform()
    {
        brush.transform.localPosition = brushCenter;
        brush.transform.localScale = brushHalfExtents * 2f;
        brush.transform.hasChanged = false;
    }

    /// <summary>
    /// Draw markers on vertices generated by the dual contouring algorithm
    /// </summary>
    private void DrawDualVertexMarkers()
    {
        Vector3 markerScale = Vector3.one * (voxelScale * vertexMarkerScale);
        int offset = 0;
        while (offset < cachedVertexCount)
        {
            int batchCount = Mathf.Min(MaxInstancesPerBatch, cachedVertexCount - offset);
            for (int i = 0; i < batchCount; i++)
            {
                vertexMatrices[i] = Matrix4x4.TRS(
                    cachedWorldVertices[offset + i],
                    Quaternion.identity,
                    markerScale);
            }

            Graphics.DrawMeshInstanced(
                spherePreviewMesh,
                0,
                vertexMarkerMaterial,
                vertexMatrices,
                batchCount);
            offset += batchCount;
        }
    }

    /// <summary>
    /// Return the world coordinates of a surface.
    /// This is used to place characters on the mesh surface.
    /// </summary>
    public float GetHeight(Vector3 worldPoint)
    {
        return grid.GetHeight(worldPoint);
    }

    /// <summary>
    /// Construct a wireframe mesh for overlaying on the canvas.
    /// This shows generated vertex connectivity for visualizing the dual contouring algorithm.
    /// </summary>
    private void RebuildWireframeMesh()
    {
        if (wireframeMesh == null)
        {
            wireframeMesh = new Mesh { name = "DualContouringWireframe", indexFormat = IndexFormat.UInt32 };
            wireframeMesh.MarkDynamic();
        }

        wireframeMesh.Clear();

        if (generatedMesh == null || generatedMesh.vertexCount == 0)
        {
            return;
        }

        Vector3[] vertices = generatedMesh.vertices;
        int[] triangles = generatedMesh.triangles;

        wireframeIndices.Clear();
        uniqueEdges.Clear();

        for (int i = 0; i + 5 < triangles.Length; i += 6)
        {
            // Every 6 indices represents a single quad (2 triangles)
            int a0 = triangles[i];
            int b0 = triangles[i + 1];
            int c0 = triangles[i + 2];

            int a1 = triangles[i + 3];
            int b1 = triangles[i + 4];
            int c1 = triangles[i + 5];

            // Draw quad with diagonals
            if (showQuadDiagonals)
            {
                TryAddEdge(a0, b0);
                TryAddEdge(b0, c0);
                TryAddEdge(c0, a0);

                TryAddEdge(a1, b1);
                TryAddEdge(b1, c1);
                TryAddEdge(c1, a1);
            }

            // Draw quad without diagonal
            else
            {
                // Generate the diagonal edge's ID
                // The diagonal edge will be shared between the two constituent triangles
                long diagKey = FindSharedEdgeKey(a0, b0, c0, a1, b1, c1);

                // Only add edges that are not diagonal
                TryAddEdgeIfNotDiagonal(a0, b0, diagKey);
                TryAddEdgeIfNotDiagonal(b0, c0, diagKey);
                TryAddEdgeIfNotDiagonal(c0, a0, diagKey);

                TryAddEdgeIfNotDiagonal(a1, b1, diagKey);
                TryAddEdgeIfNotDiagonal(b1, c1, diagKey);
                TryAddEdgeIfNotDiagonal(c1, a1, diagKey);
            }
        }

        // Set mesh data for wireframe
        wireframeMesh.SetVertices(vertices);
        wireframeMesh.SetIndices(wireframeIndices, MeshTopology.Lines, 0);

    }

    /// <summary>
    /// Generate the unique edge ID for keying into the set of edges
    /// </summary>
    private static long MakeEdgeKey(int index0, int index1)
    {
        // Sort the indices so they always identify the edge uniquely
        int min = Mathf.Min(index0, index1);
        int max = Mathf.Max(index0, index1);

        // Pack both indices into a 64 bit key with min in the upper 32, and max in the lower.
        // This key uniquely identifies the edge
        return ((long)min << 32) | (uint)max;
    }

    /// <summary>
    /// Get the edge ID of the shared edge between two triangles
    /// </summary>
    private static long FindSharedEdgeKey(int a0, int b0, int c0, int a1, int b1, int c1)
    {

        // Generate edge IDs for each of the 6 quad edges (two should ID the diagonal)
        long e0 = MakeEdgeKey(a0, b0);
        long e1 = MakeEdgeKey(b0, c0);
        long e2 = MakeEdgeKey(c0, a0);

        long f0 = MakeEdgeKey(a1, b1);
        long f1 = MakeEdgeKey(b1, c1);
        long f2 = MakeEdgeKey(c1, a1);

        if (e0 == f0 || e0 == f1 || e0 == f2)
        {
            return e0;
        }
        
        if (e1 == f0 || e1 == f1 || e1 == f2)
        {
            return e1;
        }
        
        if (e2 == f0 || e2 == f1 || e2 == f2)
        {
            return e2;
        }

        // Return a garbage value if no two keys are the same
        return -1;
    }

    /// <summary>
    /// Attempt to add an undirected edge to the set of unique edges.
    /// Since unidrected edges are non-unique for a given pair of vertices, we need a way to uniquely identify edges.
    /// For example, passing (index0, index1) will produce the same edge ID as passing (index1, index0).
    /// </summary>
    private void TryAddEdge(int index0, int index1)
    {
        long key = MakeEdgeKey(index0, index1);

        // If the key doesn't exist in the edge set yet, add it. Otherwise skip.
        if (uniqueEdges.Add(key))
        {
            wireframeIndices.Add(index0);
            wireframeIndices.Add(index1);
        }
    }

    /// <summary>
    /// Add edge to the wireframe if it's not a diagonal
    /// </summary>
    private void TryAddEdgeIfNotDiagonal(int index0, int index1, long diagonalKey)
    {
        long key = MakeEdgeKey(index0, index1);

        if (key != diagonalKey && uniqueEdges.Add(key))
        {
            wireframeIndices.Add(index0);
            wireframeIndices.Add(index1);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.5f, 0.5f, 0.5f, 0.3f);
        Vector3 origin = transform.position;

        for (int y = 0; y <= gridSize.y; y++)
        {
            for (int z = 0; z <= gridSize.z; z++)
            {
                Gizmos.DrawLine(
                    origin + new Vector3(0, y, z) * voxelScale,
                    origin + new Vector3(gridSize.x, y, z) * voxelScale);
            }
        }

        for (int x = 0; x <= gridSize.x; x++)
        {
            for (int z = 0; z <= gridSize.z; z++)
            {
                Gizmos.DrawLine(
                    origin + new Vector3(x, 0, z) * voxelScale,
                    origin + new Vector3(x, gridSize.y, z) * voxelScale);
            }
        }

        for (int x = 0; x <= gridSize.x; x++)
        {
            for (int y = 0; y <= gridSize.y; y++)
            {
                Gizmos.DrawLine(
                    origin + new Vector3(x, y, 0) * voxelScale,
                    origin + new Vector3(x, y, gridSize.z) * voxelScale);
            }
        }
    }

    private void OnDestroy()
    {
        if (wireframeMesh != null)
        {
            Destroy(wireframeMesh);
        }
    }

    public void SetMeshColor(Color color)
    {
        canvas.GetComponent<MeshRenderer>().material.color = color;
    }
}
