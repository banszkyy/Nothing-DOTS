using Unity.Entities;
using UnityEngine;

public struct UIPrefabs : IComponentData
{
    public UnityObjectRef<GameObject> EntityInfo;
}
