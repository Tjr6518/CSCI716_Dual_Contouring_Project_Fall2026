using System.Collections.Generic;
using UnityEngine;

namespace DualContouring
{
    public static class MeshSDF
    {
        // Pre-normalized arbitrary ray direction for inside/outside parity checks
        private static readonly Vector3 ParityRayDirection = new Vector3(0.371f, 0.529f, 0.763f).normalized;

        public static float SDF(Vector3 point, GameObject canvas, List<Vector3> canvasMeshVertices, BVHTree tree)
        {
            Transform tr = canvas.transform;
            return SDF(point, tr.worldToLocalMatrix, tr.lossyScale.x, canvasMeshVertices, tree);
        }

        public static float SDF(Vector3 worldPoint, in Matrix4x4 worldToLocal, float uniformScale, IReadOnlyList<Vector3> meshVertices, BVHTree tree)
        {
            Vector3 localSpacePoint = worldToLocal.MultiplyPoint3x4(worldPoint);

            float localDistance = tree.ClosestTriangle(localSpacePoint, meshVertices);
            float worldDistance = localDistance * uniformScale;

            int intersections = tree.CountRayIntersections(localSpacePoint, ParityRayDirection, meshVertices);
            return (intersections & 1) == 1 ? -worldDistance : worldDistance;
        }
    }
}