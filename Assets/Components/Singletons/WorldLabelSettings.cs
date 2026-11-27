using Unity.Entities;
using UnityEngine;

public struct WorldLabelSettings : IComponentData
{
    public UnityObjectRef<GameObject> Prefab;
}
