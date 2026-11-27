using Unity.Entities;
using UnityEngine;

public struct WiresSettings : IComponentData
{
    public required UnityObjectRef<Material> Material;
    public required UnityObjectRef<Material> PlaceholderMaterial;
}
