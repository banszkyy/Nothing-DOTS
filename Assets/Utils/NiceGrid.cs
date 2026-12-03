using Unity.Mathematics;

static class NiceGrid
{
    public static float2 Snap(float2 v) => math.round(v);

    public static float2 Snap(float2 v, int size) => math.round(v / size) * size;

    public static float3 Snap(float3 v) => new(math.round(v.x), v.y, math.round(v.z));

    public static float3 Snap(float3 v, int size) => new(math.round(v.x / size) * size, v.y, math.round(v.z / size) * size);
}
