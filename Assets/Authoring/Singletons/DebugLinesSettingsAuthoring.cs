using System.Diagnostics.CodeAnalysis;
using Unity.Entities;
using UnityEngine;

[AddComponentMenu("Authoring/Debug Lines Settings")]
class DebugLinesSettingsAuthoring : MonoBehaviour
{
    [SerializeField, NotNull] Material? M001 = default;
    [SerializeField, NotNull] Material? M010 = default;
    [SerializeField, NotNull] Material? M011 = default;
    [SerializeField, NotNull] Material? M100 = default;
    [SerializeField, NotNull] Material? M101 = default;
    [SerializeField, NotNull] Material? M110 = default;
    [SerializeField, NotNull] Material? M111 = default;

    class Baker : Baker<DebugLinesSettingsAuthoring>
    {
        public override void Bake(DebugLinesSettingsAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent<DebugLinesSettings>(entity, new()
            {
                M001 = authoring.M001,
                M010 = authoring.M010,
                M011 = authoring.M011,
                M100 = authoring.M100,
                M101 = authoring.M101,
                M110 = authoring.M110,
                M111 = authoring.M111,
            });
        }
    }
}
