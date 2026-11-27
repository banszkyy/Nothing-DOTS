using System.Diagnostics.CodeAnalysis;
using Unity.Entities;
using UnityEngine;

[AddComponentMenu("Authoring/Factory")]
class FactoryAuthoring : MonoBehaviour
{
    [SerializeField] internal float ProductionSpeed = 1f;
    [SerializeField, NotNull] internal Transform? SpawnPoint = null;

    class Baker : Baker<FactoryAuthoring>
    {
        public override void Bake(FactoryAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent<Factory>(entity, new()
            {
                ProductionSpeed = authoring.ProductionSpeed,
                SpawnPoint = authoring.SpawnPoint.localPosition,
            });
            AddComponent<SelectableUnit>(entity);
            AddComponent<EntityWithInfoUI>(entity);
            AddBuffer<BufferedProducingUnit>(entity);
        }
    }
}
