using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine.Assertions;

public readonly struct Ray
{
    public readonly float3 Start;
    public readonly float3 End;
    public readonly float3 Direction;
    public readonly uint Layer;
    [MarshalAs(UnmanagedType.U1)]
    public readonly bool ExcludeContainingBodies;

    public Ray(UnityEngine.Ray ray, float distance, uint layer, bool excludeContainingBodies = true)
    {
        Start = ray.origin;
        End = ray.GetPoint(distance);
        Direction = math.normalize(ray.direction);
        Layer = layer;
        ExcludeContainingBodies = excludeContainingBodies;

        Assert.IsFalse(Start.Equals(End), "Ray start and end point is the same");
    }

    public Ray(float3 start, float3 direction, float maxDistance, uint layer, bool excludeContainingBodies = true)
    {
        Start = start;
        End = start + direction * maxDistance;
        Direction = direction;
        Layer = layer;
        ExcludeContainingBodies = excludeContainingBodies;

        Assert.IsFalse(Start.Equals(End), "Ray start and end point is the same");
    }

    public float3 GetPoint(float distance) => Start + (Direction * distance);
}
