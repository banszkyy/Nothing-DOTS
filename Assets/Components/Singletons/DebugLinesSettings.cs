using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public struct DebugLinesSettings : IComponentData
{
    public required FixedList64Bytes<UnityObjectRef<Material>> Materials;
}
