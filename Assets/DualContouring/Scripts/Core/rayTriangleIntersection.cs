// Downloaded from: https://gist.github.com/unitycoder/110f916cf6af9eb8008c4a49ab45142e
// and modified for use in this project.

// https://forum.unity.com/threads/visual-raycasts-non-physics.843322/#post-5569870
// adaptation of
// https://forum.unity.com/threads/a-solution-for-accurate-raycasting-without-mesh-colliders.134554/
//
// Moller/Trumbore intersection algorithm
// Vec2NaN means new Vector2(float.NaN, float.NaN)
// a.ToPoint(b) means (b - a)
// a.IsCloseToZero() means Mathf.Abs(a) < 1E-6f
// a.IsZeroOrNegative() means a < 0f || a.IsCloseToZero()


using UnityEngine;

namespace DualContouring
{
    public static class RayTriangleIntersectionClass
    {
        static private bool rayTriangleIntersection(
      in Vector3 rayOrigin, in Vector3 rayDirection,
      in Vector3 point, in Vector3 edge1, in Vector3 edge2,
      out float distance, out Vector2 baryCoord,
      bool backfaceCulling = false)
        {

            baryCoord = new Vector2(float.NaN, float.NaN);
            distance = Mathf.Infinity;

            var p = Vector3.Cross(rayDirection, edge2);
            var det = Vector3.Dot(edge1, p);

            if (backfaceCulling)
            {
                if (det < 1E-6f) return false;

                var t = rayOrigin - point;
                var u = Vector3.Dot(t, p);
                if (u < 0f || u > det) return false;

                var q = Vector3.Cross(t, edge1);
                var v = Vector3.Dot(rayDirection, q);
                if (v < 0f || v > det - u) return false;

                var invDet = 1f / det;
                distance = Vector3.Dot(edge2, q) * invDet;
                if (distance <= 1E-6f)
                    return false;
                baryCoord.x = u * invDet;
                baryCoord.y = v * invDet;

            }
            else
            {
                if (Mathf.Abs(det) < 1E-6f) return false;
                var invDet = 1f / det;

                var t = rayOrigin - point;
                var u = Vector3.Dot(t, p) * invDet;
                if (u < 0f || u > 1f) return false;

                var q = Vector3.Cross(t, edge1);
                var v = Vector3.Dot(rayDirection, q) * invDet;
                if (v < 0f || v > 1f - u) return false;

                distance = Vector3.Dot(edge2, q) * invDet;
                if (distance <= 1E-6f)
                    return false;
                baryCoord.x = u;
                baryCoord.y = v;
            }

            return true;
        }

        static public bool RayTriangleIntersection(
          in Vector3 rayOrigin, in Vector3 rayDirection,
          in Vector3 point1, in Vector3 point2, in Vector3 point3,
          out float distance, out Vector2 baryCoord, bool backfaceCulling = false)
        {

            var edge1 = point2 - point1;
            var edge2 = point3 - point1;

            return rayTriangleIntersection(
              rayOrigin, rayDirection,
              point1, edge1, edge2,
              out distance, out baryCoord,
              backfaceCulling
            );
        }

        static public bool RayTriangleIntersection(
          Ray ray,
          in (Vector3 a, Vector3 b, Vector3 c) triangle,
          out float distance, out Vector3 hitPoint,
          bool backfaceCulling = false)
        {

            var edge1 = triangle.b - triangle.a;
            var edge2 = triangle.c - triangle.a;

            bool hit = rayTriangleIntersection(
              ray.origin, ray.direction,
              triangle.a, edge1, edge2,
              out distance, out var bary,
              backfaceCulling
            );

            hitPoint = hit
              ? triangle.a + bary.x * edge1 + bary.y * edge2
              : Vector3.zero;

            return hit;
        }

    }
}