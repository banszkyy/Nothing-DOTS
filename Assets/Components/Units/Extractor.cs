using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

public struct Extractor : IComponentData
{
    public const float ExtractRadius = 1f;
    public const float PopulateRadius = 3f;
    public const float ExtractSpeed = 1f;

    [GhostField(Quantization = 100)] public float ExtractProgress;
    public float3 ExtractPoint;
    public Entity ResourceNode;
}
