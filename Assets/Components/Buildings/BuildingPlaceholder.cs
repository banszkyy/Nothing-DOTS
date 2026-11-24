using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

public struct BuildingPlaceholder : IComponentData
{
    public FixedString32Bytes BuildingName;
    public Entity BuildingPrefab;
    [GhostField] public uint RequiredResources;
    [GhostField] public uint TakenResources;
    [GhostField(Quantization = 10)] public float TakenResourcesPortion;
    public float RateMultiplier;
    public FileId Source;
    public Entity Player;
}
