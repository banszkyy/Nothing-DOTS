using Unity.Entities;
using UnityEngine;

struct ProcessorScreenOptions : IComponentData
{
    public required UnityObjectRef<GameObject> ScreenPrefab;
}
