using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

[BurstCompile]
[WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.LocalSimulation)]
public partial struct BuildingSystemServer : ISystem
{
    public const float MaxWireDistance = 20f;

    // TODO: burst compatibility
    //[BurstCompile]
    void ISystem.OnUpdate(ref SystemState state)
    {
        EntityCommandBuffer commandBuffer = default;

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<PlaceBuildingRequestRpc>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.DestroyEntity(entity);
            NetworkId networkId = request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO;
            NetcodeEndPoint ep = new(networkId, request.ValueRO.SourceConnection);

            Entity requestPlayer = default;

            if (SystemAPI.TryGetComponent(entity, out VirtualRpc virtualRpc))
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<VirtualPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Index != virtualRpc.PlayerIndex) continue;
                    requestPlayer = _entity;
                    break;
                }

                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<Player>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Team != virtualRpc.Team) continue;
                    requestPlayer = _entity;
                    break;
                }
            }
            else
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<RealPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.ConnectionId != networkId.Value) continue;
                    requestPlayer = _entity;
                    break;
                }
            }

            if (requestPlayer == Entity.Null)
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Failed to place building: requested by `{{0}}` but doesn't have a team", networkId));
                continue;
            }

            TryPlaceBuilding(command.ValueRO.BuildingName, command.ValueRO.Position, new(command.ValueRO.Source, ep), commandBuffer, networkId, requestPlayer, ref state);
        }

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<DestroyBuildingRpc>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.DestroyEntity(entity);
            NetworkId networkId = request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO;

            Entity requestPlayer = default;

            if (SystemAPI.TryGetComponent(entity, out VirtualRpc virtualRpc))
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<VirtualPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Index != virtualRpc.PlayerIndex) continue;
                    requestPlayer = _entity;
                    break;
                }
            }
            else
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<RealPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.ConnectionId != networkId.Value) continue;
                    requestPlayer = _entity;
                    break;
                }
            }

            if (requestPlayer == Entity.Null)
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Failed to destroy building: requested by `{{0}}` but doesn't have a team", networkId));
                continue;
            }

            foreach (var (buildingGhost, buildingEntity) in SystemAPI.Query<RefRO<GhostInstance>>().WithAll<Building>().WithEntityAccess())
            {
                if (command.ValueRO.Entity.Equals(buildingGhost.ValueRO)) // FIXME: team check
                {
                    if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
                    commandBuffer.DestroyEntity(buildingEntity);
                }
            }
        }

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<PlaceWireRequestRpc>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.DestroyEntity(entity);
            NetworkId networkId = request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO;

            Entity requestPlayer = default;

            if (SystemAPI.TryGetComponent(entity, out VirtualRpc virtualRpc))
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<VirtualPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Index != virtualRpc.PlayerIndex) continue;
                    requestPlayer = _entity;
                    break;
                }
            }
            else
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<RealPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.ConnectionId != networkId.Value) continue;
                    requestPlayer = _entity;
                    break;
                }
            }

            if (requestPlayer == Entity.Null)
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Failed to place wire: requested by `{{0}}` but doesn't have a team", networkId));
                continue;
            }

            int requestTeam = SystemAPI.GetComponent<Player>(requestPlayer).Team;
            EntityPortIdentifier connectorA = default;
            EntityPortIdentifier connectorB = default;
            float3 positionA = default;
            float3 positionB = default;

            foreach (var (connector, connectorGhost, connectorTransform, connectorTeam, connectorEntity) in
                SystemAPI.Query<RefRO<Connector>, RefRO<GhostInstance>, RefRO<LocalTransform>, RefRO<UnitTeam>>().WithEntityAccess())
            {
                if (command.ValueRO.EntityA.Equals(connectorGhost.ValueRO))
                {
                    if (command.ValueRO.PortA < 0 || command.ValueRO.PortA >= connector.ValueRO.PortPositions.Length)
                    {
                        Debug.LogError($"{DebugEx.ServerPrefix} Failed to place wire: port out of range");
                        goto bad;
                    }

                    if (requestTeam != connectorTeam.ValueRO.Team)
                    {
                        Debug.Log($"{DebugEx.ServerPrefix} Failed to place wire: team doesn't match");
                        goto bad;
                    }

                    connectorA = new EntityPortIdentifier(connectorEntity, command.ValueRO.PortA);
                    positionA = connectorTransform.ValueRO.TransformPoint(connector.ValueRO.PortPositions[command.ValueRO.PortA]);
                    if (!connectorB.Equals(default)) break;
                }

                if (command.ValueRO.EntityB.Equals(connectorGhost.ValueRO))
                {
                    if (command.ValueRO.PortB < 0 || command.ValueRO.PortB >= connector.ValueRO.PortPositions.Length)
                    {
                        Debug.LogError($"{DebugEx.ServerPrefix} Failed to place wire: port out of range");
                        goto bad;
                    }

                    if (requestTeam != connectorTeam.ValueRO.Team)
                    {
                        Debug.Log($"{DebugEx.ServerPrefix} Failed to place wire: team doesn't match");
                        goto bad;
                    }

                    connectorB = new EntityPortIdentifier(connectorEntity, command.ValueRO.PortB);
                    positionB = connectorTransform.ValueRO.TransformPoint(connector.ValueRO.PortPositions[command.ValueRO.PortB]);
                    if (!connectorA.Equals(default)) break;
                }
            }

            goto good;
        bad:
            continue;
        good:

            if (connectorA == default || connectorB == default)
            {
                Debug.LogError($"{DebugEx.ServerPrefix} Failed to place wire: connectors not found");
                continue;
            }

            if (connectorA == connectorB)
            {
                Debug.LogWarning($"{DebugEx.ServerPrefix} Failed to place wire: the ports are the same");
                continue;
            }

            if (math.distancesq(positionA, positionB) > MaxWireDistance * MaxWireDistance)
            {
                Debug.Log($"{DebugEx.ServerPrefix} Failed to place wire: too far away");
                continue;
            }

            DynamicBuffer<BufferedWire> wiresA = SystemAPI.GetBuffer<BufferedWire>(connectorA.Entity);
            DynamicBuffer<BufferedWire> wiresB = SystemAPI.GetBuffer<BufferedWire>(connectorB.Entity);

            bool isRemove = false;
            for (int i = 0; i < wiresA.Length; i++)
            {
                BufferedWire item = wiresA[i];
                if ((item.PortIdentifierA == connectorA && item.PortIdentifierB == connectorB) ||
                    (item.PortIdentifierA == connectorB && item.PortIdentifierB == connectorA))
                {
                    wiresA.RemoveAtSwapBack(i);
                    isRemove = true;
                }
            }

            for (int i = 0; i < wiresB.Length; i++)
            {
                BufferedWire item = wiresB[i];
                if ((item.PortIdentifierA == connectorA && item.PortIdentifierB == connectorB) ||
                    (item.PortIdentifierA == connectorB && item.PortIdentifierB == connectorA))
                {
                    wiresB.RemoveAtSwapBack(i);
                    isRemove = true;
                }
            }

            if (!isRemove)
            {
                BufferedWire wire = new()
                {
                    EntityA = connectorA.Entity,
                    EntityB = connectorB.Entity,
                    PortA = connectorA.Port,
                    PortB = connectorB.Port,
                    GhostA = command.ValueRO.EntityA,
                    GhostB = command.ValueRO.EntityB,
                };

                wiresA.Add(wire);
                wiresB.Add(wire);
            }
        }

        foreach (var (wiresA, ghostA, initializingWires, entityA) in
            SystemAPI.Query<DynamicBuffer<BufferedWire>, RefRO<GhostInstance>, RefRO<InitializingWires>>()
            .WithEntityAccess())
        {
            if (ghostA.ValueRO == default) continue;

            for (int i = 0; i < wiresA.Length; i++)
            {
                var wA = wiresA[i];

                if (wA.EntityA == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                {
                    wA.EntityA = entityA;
                    wA.GhostA = ghostA.ValueRO;
                }
                else
                {
                    var wiresB = SystemAPI.GetBuffer<BufferedWire>(wA.EntityA);
                    for (int j = 0; j < wiresB.Length; j++)
                    {
                        var wB = wiresB[j];

                        if (wB.EntityA == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                        {
                            wB.EntityA = entityA;
                            wB.GhostA = ghostA.ValueRO;
                        }

                        if (wB.EntityB == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                        {
                            wB.EntityB = entityA;
                            wB.GhostB = ghostA.ValueRO;
                        }

                        wiresB.Set(j, wB);
                    }
                }

                if (wA.EntityB == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                {
                    wA.EntityB = entityA;
                    wA.GhostB = ghostA.ValueRO;
                }
                else
                {
                    var wiresB = SystemAPI.GetBuffer<BufferedWire>(wA.EntityB);
                    for (int j = 0; j < wiresB.Length; j++)
                    {
                        var wB = wiresB[j];

                        if (wB.EntityA == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                        {
                            wB.EntityA = entityA;
                            wB.GhostA = ghostA.ValueRO;
                        }

                        if (wB.EntityB == initializingWires.ValueRO.DestroyedPlaceholderEntity)
                        {
                            wB.EntityB = entityA;
                            wB.GhostB = ghostA.ValueRO;
                        }

                        wiresB.Set(j, wB);
                    }
                }

                wiresA.Set(i, wA);
            }

            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.RemoveComponent<InitializingWires>(entityA);
        }

        foreach (var (placeholder, transform, unitTeam, entity) in
            SystemAPI.Query<RefRW<BuildingPlaceholder>, RefRO<LocalTransform>, RefRO<UnitTeam>>()
            .WithEntityAccess())
        {
            if (placeholder.ValueRO.TakenResources < placeholder.ValueRO.RequiredResources) continue;

            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

            Entity newEntity = commandBuffer.Instantiate(placeholder.ValueRO.BuildingPrefab);
            commandBuffer.SetComponent<LocalTransform>(newEntity, LocalTransform.FromPositionRotation(transform.ValueRO.Position, transform.ValueRO.Rotation));
            if (SystemAPI.TryGetComponent(entity, out GhostOwner owner))
            {
                commandBuffer.SetComponent<GhostOwner>(newEntity, new()
                {
                    NetworkId = owner.NetworkId,
                });
            }
            commandBuffer.SetComponent<UnitTeam>(newEntity, new()
            {
                Team = unitTeam.ValueRO.Team,
            });
            if (placeholder.ValueRO.Source.Name != default)
            {
                commandBuffer.AddComponent<ProcessorInitialization>(newEntity, new()
                {
                    SourceFile = placeholder.ValueRO.Source,
                });
            }
            if (SystemAPI.HasBuffer<BufferedWire>(entity))
            {
                commandBuffer.AddComponent<InitializingWires>(newEntity, new()
                {
                    DestroyedPlaceholderEntity = entity,
                });
                DynamicBuffer<BufferedWire> wires = SystemAPI.GetBuffer<BufferedWire>(entity);
                DynamicBuffer<BufferedWire> newWires = commandBuffer.SetBuffer<BufferedWire>(newEntity);
                newWires.Clear();
                newWires.AddRange(wires.AsNativeArray());
            }

            commandBuffer.DestroyEntity(entity);
        }

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<BuildingsRequestRpc>>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            commandBuffer.DestroyEntity(entity);
            NetworkId networkId = request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO;

            Debug.Log(string.Format($"{DebugEx.ServerPrefix} Compiling buildings for client {{0}} ...", networkId));

            Entity requestPlayer = default;

            if (SystemAPI.TryGetComponent(entity, out VirtualRpc virtualRpc))
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<VirtualPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.Index != virtualRpc.PlayerIndex) continue;
                    requestPlayer = _entity;
                    break;
                }
            }
            else
            {
                foreach (var (player, _entity) in
                    SystemAPI.Query<RefRO<RealPlayer>>()
                    .WithEntityAccess())
                {
                    if (player.ValueRO.ConnectionId != networkId.Value) continue;
                    requestPlayer = _entity;
                    break;
                }
            }

            if (requestPlayer == Entity.Null)
            {
                Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Player with network id `{{0}}` doesn't have a team", networkId));
                continue;
            }

            //DynamicBuffer<BufferedAcquiredResearch> acquiredResearches = SystemAPI.GetBuffer<BufferedAcquiredResearch>(requestPlayer);
            DynamicBuffer<BufferedBuilding> buildings = SystemAPI.GetBuffer<BufferedBuilding>(SystemAPI.GetSingletonEntity<BuildingDatabase>());

            foreach (BufferedBuilding building in buildings)
            {
                //if (!building.RequiredResearch.IsEmpty)
                //{
                //    foreach (BufferedAcquiredResearch research in acquiredResearches)
                //    {
                //        if (research.Name != building.RequiredResearch) continue;
                //        goto _;
                //    }
                //}

                NetcodeUtils.CreateRPC(commandBuffer, state.WorldUnmanaged, new BuildingsResponseRpc()
                {
                    Name = building.Name,
                }, request.ValueRO.SourceConnection);

                //_:;
            }
        }
    }

    bool TryPlaceBuilding(FixedString32Bytes buildingName, float3 position, FileId source, EntityCommandBuffer commandBuffer, NetworkId networkId, Entity player, ref SystemState state)
    {
        Player _player = SystemAPI.GetComponent<Player>(player);

        DynamicBuffer<BufferedBuilding> buildings = SystemAPI.GetBuffer<BufferedBuilding>(SystemAPI.GetSingletonEntity<BuildingDatabase>());
        var colliderLookup = SystemAPI.GetComponentLookup<Collider>();
        var transformLookup = SystemAPI.GetComponentLookup<LocalTransform>();

        BufferedBuilding building = default;

        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].Name == buildingName)
            {
                building = buildings[i];
                break;
            }
        }

        if (building.Prefab == Entity.Null)
        {
            Debug.LogError(string.Format($"{DebugEx.ServerPrefix} Building \"{{0}}\" not found in the database", buildingName));
            return false;
        }

        if (SystemAPI.TryGetComponent(building.PlaceholderPrefab, out Collider collider))
        {
            var map = QuadrantSystem.GetMap(state.WorldUnmanaged);

            //TODO: burst compatibility
            if (!TerrainGenerator.Instance.TrySampleFast(new(position.x, position.z), out position.y))
            {
                Debug.LogWarning($"{DebugEx.ServerPrefix} Invalid position (terrain isn't loaded yet)");
                return false;
            }

            bool isValid = !Collision.Intersect(
                map,
                collider,
                position,
                colliderLookup,
                transformLookup,
                out _,
                out _);

            if (!isValid)
            {
                Debug.LogWarning($"{DebugEx.ServerPrefix} Invalid position (something is in the way)");
                return false;
            }
        }

        Entity newEntity;
        if (_player.InCreative)
        {
            newEntity = commandBuffer.Instantiate(building.Prefab);
            commandBuffer.SetComponent<LocalTransform>(newEntity, LocalTransform.FromPosition(position));
            if (source.Name != default)
            {
                commandBuffer.AddComponent<ProcessorInitialization>(newEntity, new()
                {
                    SourceFile = source,
                });
            }
        }
        else
        {
            //if (!building.RequiredResearch.IsEmpty)
            //{
            //    DynamicBuffer<BufferedAcquiredResearch> acquiredResearches = SystemAPI.GetBuffer<BufferedAcquiredResearch>(player);
            //    bool can = false;
            //    foreach (var research in acquiredResearches)
            //    {
            //        if (research.Name != building.RequiredResearch) continue;
            //        can = true;
            //        break;
            //    }
            //
            //    if (!can)
            //    {
            //        Debug.Log(string.Format($"{DebugEx.ServerPrefix} Can't place building \"{{0}}\": not researched", building.Name));
            //        return false;
            //    }
            //}

            if (SystemAPI.HasComponent<Extractor>(building.Prefab))
            {
                foreach (var resource in
                    SystemAPI.Query<RefRO<LocalTransform>>()
                    .WithAll<ResourceNode>())
                {
                    if (math.distancesq(resource.ValueRO.Position, position) < Extractor.ExtractRadius * Extractor.ExtractRadius)
                    {
                        goto ok;
                    }
                }

                Debug.Log(string.Format($"{DebugEx.ServerPrefix} Can't place building \"{{0}}\": needs a resource node in 5 radius", building.Name));
                return false;
            ok:;
            }

            newEntity = commandBuffer.Instantiate(building.PlaceholderPrefab);
            commandBuffer.SetComponent<LocalTransform>(newEntity, LocalTransform.FromPosition(position));
            commandBuffer.SetComponent<BuildingPlaceholder>(newEntity, new()
            {
                BuildingName = building.Name,
                BuildingPrefab = building.Prefab,
                TakenResources = 0,
                RequiredResources = building.RequiredResources,
                RateMultiplier = building.RateMultiplier,
                Source = source,
            });
        }
        commandBuffer.SetComponent<UnitTeam>(newEntity, new()
        {
            Team = _player.Team,
        });
        if (networkId != default)
        {
            commandBuffer.SetComponent<GhostOwner>(newEntity, new()
            {
                NetworkId = networkId.Value,
            });
        }
        if (SystemAPI.TryGetComponent(building.PlaceholderPrefab, out Processor proc))
        {
            DynamicBuffer<ProcessorMemoryBuffer> memory = commandBuffer.SetBuffer<ProcessorMemoryBuffer>(newEntity);
            memory.ResizeUninitialized(proc.MemorySize);
            unsafe
            {
                UnsafeUtility.MemClear(memory.GetUnsafePtr(), memory.Length);
            }
        }

        return true;
    }
}
