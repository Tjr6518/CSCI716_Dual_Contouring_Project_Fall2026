using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace DualContouring
{
    public struct BVHNode
    {
        public Bounds bounds;
        public int leftChild;
        public int rightChild;
        public int firstTri;
        public int triCount;
        public readonly bool IsLeaf 
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => triCount > 0;
        }
    }

    public class BVHTree
    {
        private const int MaxTrianglesPerLeaf = 5;
        private const int TraversalStackSize = 128;

        public BVHNode[] nodes;
        public int nodeCount;
        public int[] indices;


        public BVHTree(int[] sourceTriangles, IReadOnlyList<Vector3> vertices, Bounds rootBounds, int indexCount = -1)
        {
            Build(sourceTriangles, vertices, rootBounds, indexCount);
        }

        public void Build(int[] sourceTriangles, IReadOnlyList<Vector3> vertices, Bounds rootBounds, int indexCount = -1)
        {
            int activeLength = indexCount >= 0 ? indexCount : sourceTriangles.Length;
            int totalTriangles = activeLength / 3;
            int maxNodes = Mathf.Max(1, 2 * totalTriangles);

            if (indices == null || indices.Length < activeLength)
            {
                indices = new int[activeLength];
            }

            if (nodes == null || nodes.Length < maxNodes)
            {
                nodes = new BVHNode[maxNodes];
            }

            Array.Copy(sourceTriangles, indices, activeLength);
            nodeCount = 0;

            if (totalTriangles == 0)
            {
                return;
            }

            ConstructRecursive(0, totalTriangles, vertices, rootBounds);
        }

        private int ConstructRecursive(int firstTri, int triCount, IReadOnlyList<Vector3> vertices, Bounds bounds)
        {
            int nodeIdx = nodeCount++;
            nodes[nodeIdx].bounds = bounds;

            if (triCount <= MaxTrianglesPerLeaf)
            {
                nodes[nodeIdx].leftChild = -1;
                nodes[nodeIdx].rightChild = -1;
                nodes[nodeIdx].firstTri = firstTri;
                nodes[nodeIdx].triCount = triCount;
                return nodeIdx;
            }

            // Determine split plane along axis
            int axis;
            float splitPos;
            if (bounds.extents.x >= bounds.extents.y && bounds.extents.x >= bounds.extents.z)
            {
                axis = 0;
                splitPos = bounds.center.x;
            }
            else if (bounds.extents.y >= bounds.extents.z)
            {
                axis = 1;
                splitPos = bounds.center.y;
            }
            else
            {
                axis = 2;
                splitPos = bounds.center.z;
            }

            int leftCount = PartitionInPlace(
                firstTri,
                triCount,
                axis,
                splitPos,
                vertices,
                out Bounds leftBounds,
                out Bounds rightBounds
                );

            int rightCount = triCount - leftCount;

            if (leftCount == 0 || rightCount == 0)
            {
                leftCount = triCount >> 1;
                rightCount = triCount - leftCount;
                leftBounds = ComputeTightBounds(firstTri, leftCount, vertices);
                rightBounds = ComputeTightBounds(firstTri + leftCount, rightCount, vertices);
            }

            nodes[nodeIdx].firstTri = 0;
            nodes[nodeIdx].triCount = 0;
            nodes[nodeIdx].leftChild = ConstructRecursive(firstTri, leftCount, vertices, leftBounds);
            nodes[nodeIdx].rightChild = ConstructRecursive(firstTri + leftCount, rightCount, vertices, rightBounds);

            return nodeIdx;
        }
        
        private int PartitionInPlace(int firstTri, int triCount, int axis, float splitPos, IReadOnlyList<Vector3> vertices, out Bounds leftBounds, out Bounds rightBounds)
        {
            int i = firstTri;
            int j = firstTri + triCount - 1;

            Vector3 leftMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 leftMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            Vector3 rightMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 rightMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            while (i <= j)
            {
                int baseIdx = i * 3;
                Vector3 v1 = vertices[indices[baseIdx]];
                Vector3 v2 = vertices[indices[baseIdx + 1]];
                Vector3 v3 = vertices[indices[baseIdx + 2]];

                float centroidAxis = (v1[axis] + v2[axis] + v3[axis]) * (1.0f / 3.0f);

                if (centroidAxis < splitPos)
                {
                    leftMin = Vector3.Min(leftMin, Vector3.Min(v1, Vector3.Min(v2, v3)));
                    leftMax = Vector3.Max(leftMax, Vector3.Max(v1, Vector3.Max(v2, v3)));
                    i++;
                }
                else
                {
                    rightMin = Vector3.Min(rightMin, Vector3.Min(v1, Vector3.Min(v2, v3)));
                    rightMax = Vector3.Max(rightMax, Vector3.Max(v1, Vector3.Max(v2, v3)));
                    SwapTriangles(i, j);
                    j--;

                }
            }

            int leftCount = i - firstTri;

            leftBounds = default;
            if (leftCount > 0)
                leftBounds.SetMinMax(leftMin, leftMax);

            rightBounds = default;
            if (triCount - leftCount > 0)
                rightBounds.SetMinMax(rightMin, rightMax);

            return leftCount;
        }

        private Bounds ComputeTightBounds(int firstTri, int triCount, IReadOnlyList<Vector3> vertices)
        {
            Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            int endTri = firstTri + triCount;
            for (int t = firstTri; t < endTri; t++)
            {
                int baseIdx = t * 3;
                Vector3 v1 = vertices[indices[baseIdx]];
                Vector3 v2 = vertices[indices[baseIdx + 1]];
                Vector3 v3 = vertices[indices[baseIdx + 2]];

                min = Vector3.Min(min, Vector3.Min(v1, Vector3.Min(v2, v3)));
                max = Vector3.Max(max, Vector3.Max(v1, Vector3.Max(v2, v3)));
            }

            Bounds b = default;
            b.SetMinMax(min, max);
            return b;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SwapTriangles(int triA, int triB)
        {
            if (triA == triB)
                return;

            int idxA = triA * 3;
            int idxB = triB * 3;

            (indices[idxA], indices[idxB]) = (indices[idxB], indices[idxA]);
            (indices[idxA + 1], indices[idxB + 1]) = (indices[idxB + 1], indices[idxA + 1]);
            (indices[idxA + 2], indices[idxB + 2]) = (indices[idxB + 2], indices[idxA + 2]);

        }

        public float ClosestTriangle(Vector3 point, IReadOnlyList<Vector3> vertices)
        {
            if (nodeCount == 0)
                return float.PositiveInfinity;

            Span<int> stack = stackalloc int[TraversalStackSize];
            int stackPtr = 0;
            stack[stackPtr++] = 0;

            float bestSqrDist = float.PositiveInfinity;

            while (stackPtr > 0)
            {
                int nodeIdx = stack[--stackPtr];
                ref readonly BVHNode node = ref nodes[nodeIdx];

                if (node.IsLeaf)
                {
                    int endTri = node.firstTri + node.triCount;
                    for (int t = node.firstTri; t < endTri; t++)
                    {
                        int baseIdx = t * 3;
                        Vector3 p = ClosestPointOnTriangle(point, vertices[indices[baseIdx]], vertices[indices[baseIdx + 1]], vertices[indices[baseIdx + 2]]);

                        float sqrDist = (p - point).sqrMagnitude;
                        if (sqrDist < bestSqrDist)
                            bestSqrDist = sqrDist;
                    }
                }
                else
                {
                    int leftIdx = node.leftChild;
                    int rightIdx = node.rightChild;

                    float leftDist = (nodes[leftIdx].bounds.ClosestPoint(point) - point).sqrMagnitude;
                    float rightDist = (nodes[rightIdx].bounds.ClosestPoint(point) - point).sqrMagnitude;
                
                    if (leftDist <= rightDist)
                    {
                        if (rightDist < bestSqrDist && stackPtr < TraversalStackSize)
                            stack[stackPtr++] = rightIdx;
                        if (leftDist < bestSqrDist && stackPtr < TraversalStackSize)
                            stack[stackPtr++] = leftIdx;
                    }
                    else
                    {
                        if (leftDist < bestSqrDist && stackPtr < TraversalStackSize)
                            stack[stackPtr++] = leftIdx;
                        if (rightDist < bestSqrDist && stackPtr < TraversalStackSize)
                            stack[stackPtr++] = rightIdx;
                    }
                }
            }

            return Mathf.Sqrt(bestSqrDist);
        }

        public static Vector3 ClosestPointOnTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 ap = point - a;

            float dot1 = Vector3.Dot(ab, ap);
            float dot2 = Vector3.Dot(ac, ap);
            if (dot1 <= 0.0f && dot2 <= 0.0f)
                return a;

            Vector3 bp = point - b;
            float dot3 = Vector3.Dot(ab, bp);
            float dot4 = Vector3.Dot(ac, bp);
            if (dot3 >= 0.0f && dot4 <= dot3)
                return b;

            Vector3 cp = point - c;
            float dot5 = Vector3.Dot(ab, cp);
            float dot6 = Vector3.Dot(ac, cp);
            if (dot6 >= 0.0f && dot5 <= dot6)
                return c;

            float vc = dot1 * dot4 - dot3 * dot2;
            if (vc <= 0.0f && dot1 >= 0.0f && dot3 <= 0.0f)
            {
                float v1 = dot1 / (dot1 - dot3);
                return a + v1 * ab;
            }
            
            float vb = dot5 * dot2 - dot1 * dot6;
            if (vb <= 0.0f && dot2 >= 0.0f && dot6 <= 0.0f)
            {
                float v2 = dot2 / (dot2 - dot6);
                return a + v2 * ac;
            }
            
            float va = dot3 * dot6 - dot5 * dot4;
            if (va <= 0.0f && (dot4 - dot3) >= 0.0f && (dot5 - dot6) >= 0.0f)
            {
                float v3 = (dot4 - dot3) / ((dot4 - dot3) + (dot5 - dot6));
                return b + v3 * (c - b);
            }

            float denom = 1.0f / (va + vb + vc);
            float v4 = vb * denom;
            float w = vc * denom;
            return a + v4 * ab + w * ac;
        }

        public int CountRayIntersections(Vector3 origin, Vector3 direction, IReadOnlyList<Vector3> vertices)
        {
            if (nodeCount == 0)
                return 0;

            Ray ray = new Ray(origin, direction);

            Span<int> stack = stackalloc int[TraversalStackSize];
            int stackPtr = 0;
            stack[stackPtr++] = 0;

            const int MaxHits = 64;
            Span<float> hitDistances = stackalloc float[MaxHits];
            int hitCount = 0;

            while (stackPtr > 0)
            {
                int nodeIdx = stack[--stackPtr];
                ref readonly BVHNode node = ref nodes[nodeIdx];

                if (!node.bounds.IntersectRay(ray))
                    continue;

                if (node.IsLeaf)
                {
                    int endTri = node.firstTri + node.triCount;
                    for (int t = node.firstTri; t < endTri; t++)
                    {
                        int baseIdx = t * 3;
                        if (RayTriangleIntersectionClass.RayTriangleIntersection(
                            ray.origin,
                            ray.direction,
                            vertices[indices[baseIdx]],
                            vertices[indices[baseIdx + 1]],
                            vertices[indices[baseIdx + 2]],
                            out float dist,
                            out _
                            ))
                        {
                            if (hitCount < MaxHits)
                            {
                                int insertPos = hitCount;
                                while (insertPos > 0 && hitDistances[insertPos - 1] > dist)
                                {
                                    hitDistances[insertPos] = hitDistances[insertPos - 1];
                                    insertPos--;
                                }
                                hitDistances[insertPos] = dist;
                                hitCount++;
                            }
                        }
                    }
                }
                else
                {
                    if (stackPtr + 2 <= TraversalStackSize)
                    {
                        stack[stackPtr++] = node.leftChild;
                        stack[stackPtr++] = node.rightChild;
                    }
                }
            }

            int unique = 0;
            float prev = float.NegativeInfinity;
            const float epsilon = 0.00001f;

            for (int i = 0; i < hitCount; i++)
            {
                if (hitDistances[i] > prev + epsilon)
                {
                    unique++;
                    prev = hitDistances[i];
                }
            }

            return unique;
        }
    }
}
