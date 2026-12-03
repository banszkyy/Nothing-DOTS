using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class Collision
{
    #region With normals

    static bool Intersect_SphereAABB(
    in float3 center, float radius,
    in float3 boxMin, in float3 boxMax,
    out float3 normal, out float depth)
    {
        normal = default;
        depth = default;

        float3 d = center - math.clamp(center, boxMin, boxMax);
        float reachSq = radius * radius - d.y * d.y;
        if (reachSq <= 0f) return false;

        float reach = math.sqrt(reachSq);
        float distSq = math.lengthsq(d.xz);
        float2 n;

        if (distSq > 1e-12f)
        {
            if (distSq >= reachSq) return false;
            float dist = math.sqrt(distSq);
            n = d.xz / dist;
            depth = reach - dist;
        }
        else
        {
            // center is within the XZ footprint: exit through the nearest side
            float2 toMin = center.xz - boxMin.xz;
            float2 toMax = boxMax.xz - center.xz;
            float2 face = math.min(toMin, toMax);
            float2 side = math.select(new float2(1f), new float2(-1f), toMin < toMax);
            bool useX = face.x < face.y;
            n = useX ? new float2(side.x, 0f) : new float2(0f, side.y);
            depth = math.cmin(face) + reach;
        }

        normal = new float3(n.x, 0f, n.y);
        return true;
    }

    static bool Intersect_SphereSphere(
        in float3 originA, float radiusA,
        in float3 originB, float radiusB,
        out float3 normal, out float depth
    )
    {
        normal = default;
        depth = default;

        float3 d = originA - originB;
        float radii = radiusA + radiusB;
        float reachSq = radii * radii - d.y * d.y;
        if (reachSq <= 0f) return false;

        float distSq = math.lengthsq(d.xz);
        if (distSq >= reachSq) return false;

        float dist = math.sqrt(distSq);
        float2 n = dist > 1e-6f ? d.xz / dist : new float2(1f, 0f);

        normal = new float3(n.x, 0f, n.y);
        depth = math.sqrt(reachSq) - dist;
        return true;
    }

    static bool Intersect_AABBAABB(
    in float3 originA, in AABB a,
    in float3 originB, in AABB b,
    out float3 normal, out float depth)
    {
        normal = default;
        depth = default;

        // distance A must travel along -axis / +axis to separate
        float3 pushNeg = (originA + a.Max) - (originB + b.Min);
        float3 pushPos = (originB + b.Max) - (originA + a.Min);
        float3 overlap = math.min(pushNeg, pushPos);
        if (math.any(overlap <= 0f)) return false;

        float3 side = math.select(new float3(-1f), new float3(1f), pushPos < pushNeg);

        if (overlap.x < overlap.z)
        {
            normal.x = side.x;
            depth = overlap.x;
        }
        else
        {
            normal.z = side.z;
            depth = overlap.z;
        }
        return true;
    }

    public static bool Intersect(
        in Collider a, in float3 positionA,
        in Collider b, in float3 positionB,
        out float3 normal, out float depth
    )
    {
        if (a.Type == ColliderType.Sphere &&
            b.Type == ColliderType.Sphere)
        {
            return Intersect_SphereSphere(
                positionA + a.Sphere.Offset + a.ResolvedOffset, a.Sphere.Radius,
                positionB + b.Sphere.Offset + b.ResolvedOffset, b.Sphere.Radius,
                out normal, out depth
            );
        }
        else if (a.Type == ColliderType.Sphere &&
                 b.Type == ColliderType.AABB)
        {
            float3 boxOrigin = positionB + b.ResolvedOffset;
            return Intersect_SphereAABB(
                positionA + a.Sphere.Offset + a.ResolvedOffset, a.Sphere.Radius,
                boxOrigin + b.AABB.AABB.Min, boxOrigin + b.AABB.AABB.Max,
                out normal, out depth);
        }
        else if (a.Type == ColliderType.AABB &&
                 b.Type == ColliderType.Sphere)
        {
            float3 boxOrigin = positionA + a.ResolvedOffset;
            bool hit = Intersect_SphereAABB(
                positionB + b.Sphere.Offset + b.ResolvedOffset, b.Sphere.Radius,
                boxOrigin + a.AABB.AABB.Min, boxOrigin + a.AABB.AABB.Max,
                out normal, out depth);
            normal = -normal;
            return hit;
        }
        else if (a.Type == ColliderType.AABB &&
                 b.Type == ColliderType.AABB)
        {
            return Intersect_AABBAABB(
                positionA + a.ResolvedOffset, a.AABB.AABB,
                positionB + b.ResolvedOffset, b.AABB.AABB,
                out normal, out depth
            );
        }
        else
        {
            Debug.LogError(string.Format($"{DebugEx.AnyPrefix} Unsupported collision combination: `{{0}}` - `{{1}}`", a.Type, b.Type));
            normal = default;
            depth = default;
            return false;
        }
    }

    public static bool Intersect(
        in NativeParallelHashMap<uint, NativeList<QuadrantEntity>>.ReadOnly quadrantMap,
        in Collider collider, in float3 colliderPosition,
        in ComponentLookup<Collider> colliderLookup,
        in ComponentLookup<LocalTransform> transformLookup,
        out float3 normal, out float depth
    )
    {
        normal = default;
        depth = default;

        if (!quadrantMap.TryGetValue(Cell.ToGrid(colliderPosition).key, out var quadrant)) return false;

        for (int i = 0; i < quadrant.Length; i++)
        {
            if (!colliderLookup.TryGetRefRO(quadrant[i].Entity, out RefRO<Collider> _collider)) continue;
            if (!transformLookup.TryGetRefRO(quadrant[i].Entity, out RefRO<LocalTransform> _transform)) continue;
            if (Intersect(_collider.ValueRO, _transform.ValueRO.Position, collider, colliderPosition, out normal, out depth))
            { return true; }
        }

        return false;
    }

    public static bool Intersect(
        in NativeParallelHashMap<uint, NativeList<QuadrantEntity>>.ReadOnly quadrantMap,
        in Collider collider, in float3 colliderPosition,
        in EntityManager entityManager,
        out float3 normal, out float depth
    )
    {
        normal = default;
        depth = default;

        if (!quadrantMap.TryGetValue(Cell.ToGrid(colliderPosition).key, out var quadrant)) return false;

        for (int i = 0; i < quadrant.Length; i++)
        {
            if (!entityManager.TryGetComponentData(quadrant[i].Entity, out Collider _collider)) continue;
            if (!entityManager.TryGetComponentData(quadrant[i].Entity, out LocalTransform _transform)) continue;
            if (Intersect(_collider, _transform.Position, collider, colliderPosition, out normal, out depth))
            { return true; }
        }

        return false;
    }

    #endregion

    #region  Without normals

    static bool CircleAABBIntersect(
        in float3 sphereOrigin, float sphereRadius,
        in float3 aabbOrigin, in AABB aabb
    ) => math.distancesq(sphereOrigin, math.clamp(sphereOrigin, aabb.Min + aabbOrigin, aabb.Max + aabbOrigin)) < sphereRadius * sphereRadius;

    static bool CircleCircleIntersect(
        in float3 originA, float radiusA,
        in float3 originB, float radiusB
    ) => math.distancesq(originA, originB) <= radiusA + radiusB;

    static bool AABBAABBIntersect(
        in float3 originA, in AABB a,
        in float3 originB, in AABB b
    ) => a.Min.x + originA.x <= b.Max.x + originB.x &&
        a.Max.x + originA.x >= b.Min.x + originB.x &&

        a.Min.y + originA.y <= b.Max.y + originB.y &&
        a.Max.y + originA.y >= b.Min.y + originB.y &&

        a.Min.z + originA.z <= b.Max.z + originB.z &&
        a.Max.z + originA.z >= b.Min.z + originB.z;

    public static bool Intersect(
        in Collider a, in float3 positionA,
        in Cell b
    )
    {
        if (a.Type == ColliderType.Sphere)
        {
            return CircleAABBIntersect(
                positionA + a.Sphere.Offset, a.Sphere.Radius,
                Cell.ToWorld(b), Cell.AABB
            );
        }
        else if (a.Type == ColliderType.AABB)
        {
            return AABBAABBIntersect(
                positionA, a.AABB.AABB,
                Cell.ToWorld(b), Cell.AABB
            );
        }
        else
        {
            Debug.LogError(string.Format($"{DebugEx.AnyPrefix} Unsupported collision combination: `{{0}}` - Cell", a.Type));
            return false;
        }
    }

    public static bool Intersect(
        in Collider a, in float3 positionA,
        in Collider b, in float3 positionB
    )
    {
        if (a.Type == ColliderType.Sphere &&
            b.Type == ColliderType.Sphere)
        {
            return CircleCircleIntersect(
                positionA + a.Sphere.Offset, a.Sphere.Radius,
                positionB + b.Sphere.Offset, b.Sphere.Radius
            );
        }
        else if (a.Type == ColliderType.Sphere &&
                 b.Type == ColliderType.AABB)
        {
            return CircleAABBIntersect(
                positionA + a.Sphere.Offset, a.Sphere.Radius,
                positionB, b.AABB.AABB
            );
        }
        else if (a.Type == ColliderType.AABB &&
                 b.Type == ColliderType.Sphere)
        {
            return CircleAABBIntersect(
                positionB + b.Sphere.Offset, b.Sphere.Radius,
                positionA, a.AABB.AABB
            );
        }
        else if (a.Type == ColliderType.AABB &&
                 b.Type == ColliderType.AABB)
        {
            return AABBAABBIntersect(
                positionA, a.AABB.AABB,
                positionB, b.AABB.AABB
            );
        }
        else
        {
            Debug.LogError(string.Format($"{DebugEx.AnyPrefix} Unsupported collision combination: `{{0}}` - `{{1}}`", a.Type, b.Type));
            return false;
        }
    }

    #endregion

}
