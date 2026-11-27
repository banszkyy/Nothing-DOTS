using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

[BurstCompile]
[WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.LocalSimulation)]
public partial struct FactorySystemServer : ISystem
{
    void ISystem.OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<UnitDatabase>();
    }

    [BurstCompile]
    void ISystem.OnUpdate(ref SystemState state)
    {
        EntityCommandBuffer commandBuffer = default;

        Entity unitDatabase = SystemAPI.GetSingletonEntity<UnitDatabase>();
        DynamicBuffer<BufferedUnit> units = SystemAPI.GetBuffer<BufferedUnit>(unitDatabase);

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<FactoryQueueUnitRequestRpc>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.DestroyEntity(entity);
            NetworkId networkId = request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO;
            NetcodeEndPoint ep = new(networkId, request.ValueRO.SourceConnection);

            Entity requestPlayerE = default;
            Player requestPlayer = default;

            if (SystemAPI.TryGetComponent(entity, out VirtualRpc virtualRpc))
            {
                foreach (var (player, _player, _entity) in
                    SystemAPI.Query<RefRO<Player>, RefRO<VirtualPlayer>>()
                    .WithEntityAccess())
                {
                    if (_player.ValueRO.Index != virtualRpc.PlayerIndex) continue;
                    requestPlayerE = _entity;
                    requestPlayer = player.ValueRO;
                    break;
                }

                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<Player>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Team != virtualRpc.Team) continue;
                    requestPlayerE = _entity;
                    requestPlayer = player.ValueRO;
                    break;
                }
            }
            else
            {
                foreach (var (player, _player, _entity) in
                    SystemAPI.Query<RefRO<Player>, RefRO<RealPlayer>>()
                    .WithEntityAccess())
                {
                    if (_player.ValueRO.ConnectionId != networkId.Value) continue;
                    requestPlayerE = _entity;
                    requestPlayer = player.ValueRO;
                    break;
                }
            }

            if (requestPlayerE == Entity.Null)
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Failed to queue unit: requested by {{0}} but doesn't have a team", networkId));
                continue;
            }

            //DynamicBuffer<BufferedAcquiredResearch> acquiredResearches = SystemAPI.GetBuffer<BufferedAcquiredResearch>(requestPlayerE);

            foreach (var (ghostInstance, ghostEntity) in
                SystemAPI.Query<RefRO<GhostInstance>>()
                .WithAll<Factory>()
                .WithEntityAccess())
            {
                if (!command.ValueRO.Entity.Equals(ghostInstance.ValueRO)) continue;

                BufferedUnit unit = default;
                for (int i = 0; i < units.Length; i++)
                {
                    if (units[i].Name != command.ValueRO.Unit) continue;
                    unit = units[i];
                    break;
                }

                if (unit.Prefab == Entity.Null)
                {
                    Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Unit \"{{0}}\" not found in the database", command.ValueRO.Unit));
                    break;
                }

                //if (!unit.RequiredResearch.IsEmpty)
                //{
                //    bool can = false;
                //    foreach (var research in acquiredResearches)
                //    {
                //        if (research.Name != unit.RequiredResearch) continue;
                //        can = true;
                //        break;
                //    }
                //
                //    if (!can)
                //    {
                //        Debug.Log(string.Format($"{DebugEx.ServerPrefix} Can't queue unit \"{{0}}\": not researched", unit.Name));
                //        break;
                //    }
                //}

                SystemAPI.GetBuffer<BufferedProducingUnit>(ghostEntity).Add(new BufferedProducingUnit()
                {
                    Name = unit.Name,
                    Prefab = unit.Prefab,
                    Source = new(command.ValueRO.Source, ep),
                    RequiredResources = unit.RequiredResources,
                    RateMultiplier = unit.RateMultiplier,
                });

                break;
            }
        }

        PausableTime t = SystemAPI.GetSingleton<PausableTime>();
        if (t.IsPaused) return;

        foreach (var (factory, transform, unitTeam, unitQueue) in
                SystemAPI.Query<RefRW<Factory>, RefRO<LocalTransform>, RefRO<UnitTeam>, DynamicBuffer<BufferedProducingUnit>>())
        {
            if (factory.ValueRO.Current.Name == default)
            {
                if (unitQueue.Length > 0)
                {
                    BufferedProducingUnit unit = unitQueue[0];
                    unitQueue.RemoveAt(0);
                    factory.ValueRW.Current = unit;
                    factory.ValueRW.TakenResources = 0;
                    factory.ValueRW.TakenResourcesPortion = 0f;
                }

                continue;
            }

            RefRW<Player> player = default;

            foreach (var _player in SystemAPI.Query<RefRW<Player>>())
            {
                if (_player.ValueRO.Team != unitTeam.ValueRO.Team) continue;
                player = _player;
                break;
            }

            if (!player.IsValid)
            {
                Debug.LogError("Invalid factory team");
                continue;
            }

            float resourcesPortionUsed = math.min(factory.ValueRO.Current.RequiredResources - (factory.ValueRO.TakenResources + factory.ValueRO.TakenResourcesPortion), factory.ValueRO.ProductionSpeed * factory.ValueRO.Current.RateMultiplier * SystemAPI.Time.DeltaTime);
            resourcesPortionUsed = math.min(resourcesPortionUsed, player.ValueRO.Resources);
            factory.ValueRW.TakenResourcesPortion += resourcesPortionUsed;

            if (factory.ValueRO.TakenResourcesPortion is >= 1 or <= -1)
            {
                uint resourcesUsed = (uint)factory.ValueRO.TakenResourcesPortion;
                player.ValueRW.Resources -= resourcesUsed;
                factory.ValueRW.TakenResourcesPortion -= resourcesUsed;
                factory.ValueRW.TakenResources += resourcesUsed;
            }

            if (factory.ValueRO.TakenResources < factory.ValueRO.Current.RequiredResources)
            { continue; }

            BufferedProducingUnit finishedUnit = factory.ValueRO.Current;

            factory.ValueRW.Current = default;
            factory.ValueRW.TakenResources = default;
            factory.ValueRW.TakenResourcesPortion = default;

            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            Entity newUnit = commandBuffer.Instantiate(finishedUnit.Prefab);
            commandBuffer.SetComponent(newUnit, LocalTransform.FromPosition(transform.ValueRO.TransformPoint(factory.ValueRO.SpawnPoint)));
            commandBuffer.SetComponent<UnitTeam>(newUnit, new()
            {
                Team = unitTeam.ValueRO.Team
            });
            if (finishedUnit.Source.Name != default)
            {
                commandBuffer.AddComponent<ProcessorInitialization>(newUnit, new()
                {
                    SourceFile = finishedUnit.Source,
                });
            }
            if (SystemAPI.TryGetComponent(finishedUnit.Prefab, out Processor proc))
            {
                DynamicBuffer<ProcessorMemoryBuffer> memory = commandBuffer.SetBuffer<ProcessorMemoryBuffer>(newUnit);
                memory.ResizeUninitialized(proc.MemorySize);
                unsafe
                {
                    UnsafeUtility.MemClear(memory.GetUnsafePtr(), memory.Length);
                }
            }
        }
    }
}
