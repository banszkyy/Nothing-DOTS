using Unity.Entities;

public struct EntityInfoUIReference : ICleanupComponentData
{
    public UnityObjectRef<EntityInfoUI> Value;
}
