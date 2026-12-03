using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using Unity.Burst;

[BurstCompile]
[WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.LocalSimulation)]
partial struct ExtractorProcessorSystemServer : ISystem
{
    Random _random;

    [BurstCompile]
    void ISystem.OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PrefabDatabase>();
        _random = Random.CreateFromIndex(420);
    }

    [BurstCompile]
    void ISystem.OnUpdate(ref SystemState state)
    {
        PausableTime t = SystemAPI.GetSingleton<PausableTime>();
        if (t.IsPaused) return;

        foreach (var (processor, memory, extractor, transform, unitTeam) in
            SystemAPI.Query<RefRW<Processor>, DynamicBuffer<ProcessorMemoryBuffer>, RefRW<Extractor>, RefRO<LocalTransform>, RefRO<UnitTeam>>())
        {
            ref MappedMemory mapped = ref ProcessorSystemServer.MappedMemory(memory);

            if (extractor.ValueRO.ResourceNode == Entity.Null || !SystemAPI.Exists(extractor.ValueRO.ResourceNode))
            {
                extractor.ValueRW.ResourceNode = Entity.Null;

                foreach (var (resourceNodeTransform, resourceNode) in
                    SystemAPI.Query<RefRO<LocalTransform>>()
                        .WithAll<ResourceNode>()
                        .WithEntityAccess())
                {
                    float distanceSq = math.distancesq(resourceNodeTransform.ValueRO.Position, transform.ValueRO.Position);
                    if (distanceSq > Extractor.ExtractRadius * Extractor.ExtractRadius) continue;

                    extractor.ValueRW.ResourceNode = resourceNode;
                    break;
                }
            }

            if (extractor.ValueRO.ResourceNode == Entity.Null)
            {
                continue;
            }

            extractor.ValueRW.ExtractProgress += Extractor.ExtractSpeed * SystemAPI.Time.DeltaTime;

            if (extractor.ValueRO.ExtractProgress < 1f) continue;
            extractor.ValueRW.ExtractProgress--;

            RefRW<Player> player = default;

            foreach (var _player in
                SystemAPI.Query<RefRW<Player>>())
            {
                if (_player.ValueRO.Team != unitTeam.ValueRO.Team) continue;
                player = _player;
                break;
            }

            if (player.IsValid)
            {
                player.ValueRW.Resources++;
            }
            else
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Failed to deposit resource: No player found im team {{0}}", unitTeam.ValueRO.Team));
            }
        }
    }
}
