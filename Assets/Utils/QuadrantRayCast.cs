#if UNITY_EDITOR && EDITOR_DEBUG
#define _DEBUG_LINES
#endif

using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class QuadrantRayCast
{
    static bool RayCast_(
        in NativeList<QuadrantEntity> entities,
        in Ray ray,
        ComponentLookup<Collider> colliderLookup, ComponentLookup<LocalTransform> transformLookup,
        out Hit hit)
    {
        for (int i = 0; i < entities.Length; i++)
        {
            if ((entities[i].Layer & ray.Layer) == 0u) continue;

            if (!colliderLookup.TryGetRefRO(entities[i].Entity, out RefRO<Collider> collider)) continue;
            if (!transformLookup.TryGetRefRO(entities[i].Entity, out RefRO<LocalTransform> localTransform)) continue;

            if (ray.ExcludeContainingBodies && CollisionSystem.Contains(
                    collider.ValueRO,
                    localTransform.ValueRO.Position,
                    ray.Start))
            { continue; }

            if (!CollisionSystem.Raycast(
                    collider.ValueRO,
                    localTransform.ValueRO.Position,
                    ray,
                    out float distance))
            { continue; }
            if ((distance * distance) >= math.distancesq(ray.End, ray.Start)) continue;

#if DEBUG_LINES
            CollisionSystem.Debug(entities[i].Collider, entities[i].Position, Color.green, 1f, false);
            DebugEx.DrawPoint(ray.GetPoint(distance), 1f, Color.Lerp(Color.green, Color.white, 0.5f), 1f, false);
            DebugEx.DrawLine(ray.Start, ray.End, Color.Lerp(Color.green, Color.white, 0.5f), 1f, false);
#endif
            hit = new(entities[i], distance);
            return true;
        }

        hit = default;
        return false;
    }

    static bool RayCast_(
        in NativeList<QuadrantEntity> entities,
        in Ray ray,
        EntityManager entityManager,
        out Hit hit)
    {
        for (int i = 0; i < entities.Length; i++)
        {
            if ((entities[i].Layer & ray.Layer) == 0u) continue;

            if (!entityManager.TryGetComponentData(entities[i].Entity, out Collider collider)) continue;
            if (!entityManager.TryGetComponentData(entities[i].Entity, out LocalTransform localTransform)) continue;

            if (ray.ExcludeContainingBodies && CollisionSystem.Contains(
                    collider,
                    localTransform.Position,
                    ray.Start))
            { continue; }

            if (!CollisionSystem.Raycast(
                    collider,
                    localTransform.Position,
                    ray,
                    out float distance))
            { continue; }
            if ((distance * distance) >= math.distancesq(ray.End, ray.Start)) continue;

#if DEBUG_LINES
            CollisionSystem.Debug(entities[i].Collider, entities[i].Position, Color.green, 1f, false);
            DebugEx.DrawPoint(ray.GetPoint(distance), 1f, Color.Lerp(Color.green, Color.white, 0.5f), 1f, false);
            DebugEx.DrawLine(ray.Start, ray.End, Color.Lerp(Color.green, Color.white, 0.5f), 1f, false);
#endif
            hit = new(entities[i], distance);
            return true;
        }

        hit = default;
        return false;
    }

    /// <remarks>
    /// Source: javidx9
    /// </remarks>
    public static bool Raycast(
        in NativeParallelHashMap<uint, NativeList<QuadrantEntity>>.ReadOnly map,
        in Ray ray,
        ComponentLookup<Collider> colliderLookup, ComponentLookup<LocalTransform> transformLookup,
        out Hit hit)
    {
        if (ray.Start.Equals(ray.End)) { hit = default; return false; }

        Cell.ToGridF(ray.Start, out float2 _start);
        Cell.ToGridF(ray.End, out float2 _end);
        float2 _dir = math.normalize(_end - _start);

        float2 rayUnitStepSize = new(
            math.sqrt(1f + (_dir.y / _dir.x) * (_dir.y / _dir.x)),
            math.sqrt(1f + (_dir.x / _dir.y) * (_dir.x / _dir.y))
        );

        Cell.ToGrid(ray.Start, out Cell mapCheck);
        float2 rayLength1D;
        Cell step;

        if (_dir.x < 0f)
        {
            step.x = -1;
            rayLength1D.x = (_start.x - mapCheck.x) * rayUnitStepSize.x;
        }
        else
        {
            step.x = 1;
            rayLength1D.x = (mapCheck.x + 1 - _start.x) * rayUnitStepSize.x;
        }

        if (_dir.y < 0f)
        {
            step.y = -1;
            rayLength1D.y = (_start.y - mapCheck.y) * rayUnitStepSize.y;
        }
        else
        {
            step.y = 1;
            rayLength1D.y = (mapCheck.y + 1 - _start.y) * rayUnitStepSize.y;
        }

        float maxDistance = math.distance(_start, _end);
        float distance = 0f;

        while (distance < maxDistance)
        {
            if (map.TryGetValue(mapCheck.key, out NativeList<QuadrantEntity> cell) &&
                RayCast_(cell, ray, colliderLookup, transformLookup, out hit))
            { return true; }

            if (rayLength1D.x < rayLength1D.y)
            {
                mapCheck.x += step.x;
                distance = rayLength1D.x;
                rayLength1D.x += rayUnitStepSize.x;
            }
            else
            {
                mapCheck.y += step.y;
                distance = rayLength1D.y;
                rayLength1D.y += rayUnitStepSize.y;
            }
        }

        hit = default;
        return false;
    }


    /// <remarks>
    /// Source: javidx9
    /// </remarks>
    public static bool Raycast(
        in NativeParallelHashMap<uint, NativeList<QuadrantEntity>>.ReadOnly map,
        in Ray ray,
        EntityManager entityManager,
        out Hit hit)
    {
        if (ray.Start.Equals(ray.End)) { hit = default; return false; }

        Cell.ToGridF(ray.Start, out float2 _start);
        Cell.ToGridF(ray.End, out float2 _end);
        float2 _dir = math.normalize(_end - _start);

        float2 rayUnitStepSize = new(
            math.sqrt(1f + (_dir.y / _dir.x) * (_dir.y / _dir.x)),
            math.sqrt(1f + (_dir.x / _dir.y) * (_dir.x / _dir.y))
        );

        Cell.ToGrid(ray.Start, out Cell mapCheck);
        float2 rayLength1D;
        Cell step;

        if (_dir.x < 0f)
        {
            step.x = -1;
            rayLength1D.x = (_start.x - mapCheck.x) * rayUnitStepSize.x;
        }
        else
        {
            step.x = 1;
            rayLength1D.x = (mapCheck.x + 1 - _start.x) * rayUnitStepSize.x;
        }

        if (_dir.y < 0f)
        {
            step.y = -1;
            rayLength1D.y = (_start.y - mapCheck.y) * rayUnitStepSize.y;
        }
        else
        {
            step.y = 1;
            rayLength1D.y = (mapCheck.y + 1 - _start.y) * rayUnitStepSize.y;
        }

        float maxDistance = math.distance(_start, _end);
        float distance = 0f;

        while (distance < maxDistance)
        {
            if (map.TryGetValue(mapCheck.key, out NativeList<QuadrantEntity> cell) &&
                RayCast_(cell, ray, entityManager, out hit))
            { return true; }

            if (rayLength1D.x < rayLength1D.y)
            {
                mapCheck.x += step.x;
                distance = rayLength1D.x;
                rayLength1D.x += rayUnitStepSize.x;
            }
            else
            {
                mapCheck.y += step.y;
                distance = rayLength1D.y;
                rayLength1D.y += rayUnitStepSize.y;
            }
        }

        hit = default;
        return false;
    }
}
