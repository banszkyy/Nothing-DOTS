using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

public struct Factory : IComponentData
{
    [GhostField] public BufferedProducingUnit Current;
    [GhostField] public uint TakenResources;
    [GhostField(Quantization = 10)] public float TakenResourcesPortion;
    public float ProductionSpeed;
    public float3 SpawnPoint;
}
