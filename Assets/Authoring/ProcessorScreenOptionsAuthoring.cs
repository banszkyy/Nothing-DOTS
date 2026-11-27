using System.Diagnostics.CodeAnalysis;
using Unity.Entities;
using UnityEngine;

[AddComponentMenu("Authoring/Processor Screen Options")]
class ProcessorScreenOptionsAuthoring : MonoBehaviour
{
    [SerializeField, NotNull] GameObject? ScreenPrefab = default;

    class Baker : Baker<ProcessorScreenOptionsAuthoring>
    {
        public override void Bake(ProcessorScreenOptionsAuthoring authoring)
        {
            if (authoring.ScreenPrefab == null)
            {
                Debug.LogError("ProcessorScreenOptionsAuthoring.ScreenPrefab is null", authoring);
            }

            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent<ProcessorScreenOptions>(entity, new()
            {
                ScreenPrefab = authoring.ScreenPrefab!,
            });
        }
    }
}
