///<summary>
/// Primitive Signed Distance Field (SDF) and Constructive Solid Geometry (CSG) functions for generating/modifying meshes
///</summary>

using UnityEngine;

namespace DualContouring
{
    public enum MeshShape { Cube, Sphere, Cylinder, Torus, Capsule, CustomMesh }
    public static class PrimitiveSDF
    {
        // [PRIMITIVES]

        /// <summary>
        /// Calculate the SDF value of a point relative to a sphere
        /// </summary>
        /// <param name="point"></param> Point to evaluate
        /// <param name="center"></param> Center of the sphere
        /// <param name="radius"></param> Radius of the sphere
        /// <returns>
        /// Negative = inside, Positive = outside, 0 = on surface
        /// </returns>
        public static float Sphere(Vector3 localPoint, float radius)
        {
            return localPoint.magnitude - radius;
        }

        /// <summary>
        /// Calculate the SDF value of a point relative to an axis-aligned bounding box
        /// </summary>
        /// <param name="point"></param> Point to evaluate
        /// <param name="center"></param> Center of the AABB
        /// <param name="halfExtents"></param> Half-width to horizontal and vertical sides of the AABB
        /// <returns>
        /// Negative = inside, Positive = outside, 0 = on surface
        /// </returns>
        public static float Cube(Vector3 localPoint, Vector3 halfExtents)
        {
            Vector3 d = new Vector3(Mathf.Abs(localPoint.x), Mathf.Abs(localPoint.y), Mathf.Abs(localPoint.z)) - halfExtents;

            float outsideDistance = Vector3.Max(d, Vector3.zero).magnitude;
            float insideDistance = Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0.0f);

            return outsideDistance + insideDistance;
        }

        public static float Cylinder(Vector3 localPoint, float radius = 0.5f, float halfHeight = 1.0f)
        {
            float radialDist = Mathf.Sqrt(localPoint.x * localPoint.x + localPoint.z * localPoint.z) - radius;
            float verticalDist = Mathf.Abs(localPoint.y) - halfHeight;

            float outside = Mathf.Sqrt(
                Mathf.Max(radialDist, 0f) * Mathf.Max(radialDist, 0f) +
                Mathf.Max(verticalDist, 0f) * Mathf.Max(verticalDist, 0f));

            float inside = Mathf.Min(Mathf.Max(radialDist, verticalDist), 0f);
            return outside + inside;
        }

        public static float Torus(Vector3 localPoint, float majorRadius = 0.35f, float minorRadius = 0.15f)
        {
            float xzLen = Mathf.Sqrt(localPoint.x * localPoint.x + localPoint.z * localPoint.z) - majorRadius;
            return Mathf.Sqrt(xzLen * xzLen + localPoint.y * localPoint.y) - minorRadius;
        }

        public static float Capsule(Vector3 localPoint, float radius = 0.5f, float halfSegmentHeight = 0.5f)
        {
            float clampedY = Mathf.Clamp(localPoint.y, -halfSegmentHeight, halfSegmentHeight);
            Vector3 closestOnAxis = new Vector3(0f, clampedY, 0f);
            return Vector3.Distance(localPoint, closestOnAxis) - radius;
        }

        // [CSG OPERATIONS]
        /// <summary>
        /// Combines Shape A and Shape B
        /// </summary>
        /// <param name="distanceA"></param> SDF value of Shape A
        /// <param name="distanceB"></param> SDF value of Shape B
        /// <returns></returns>
        public static float Union(float distanceA, float distanceB)
        {
            return Mathf.Min(distanceA, distanceB);
        }

        /// <summary>
        /// Subtracts Shape B from Shape A
        /// </summary>
        /// <param name="distanceA"></param> SDF value of Shape A
        /// <param name="distanceB"></param> SDF value of Shape B
        /// <returns> </returns>
        public static float Difference(float distanceA, float distanceB)
        {
            return Mathf.Max(distanceA, -distanceB);
        }

        /// <summary>
        /// Finds the overlap of Shape A and Shape B
        /// </summary>
        /// <param name="distanceA"></param> SDF value of Shape A
        /// <param name="distanceB"></param> SDF value of Shape B
        /// <returns></returns>
        public static float Intersection(float distanceA, float distanceB)
        {
            return Mathf.Max(distanceA, distanceB);
        }
    }
}
