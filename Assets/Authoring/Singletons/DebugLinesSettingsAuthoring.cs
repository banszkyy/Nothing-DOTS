using System.Diagnostics.CodeAnalysis;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

[AddComponentMenu("Authoring/Debug Lines Settings")]
class DebugLinesSettingsAuthoring : MonoBehaviour
{
    [SerializeField, NotNull] Material[]? Materials = default;

    class Baker : Baker<DebugLinesSettingsAuthoring>
    {
        public override void Bake(DebugLinesSettingsAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            FixedList64Bytes<UnityObjectRef<Material>> materials = new();
            foreach (Material v in authoring.Materials) materials.Add(v);
            AddComponent<DebugLinesSettings>(entity, new()
            {
                Materials = materials,
            });
        }
    }
}
