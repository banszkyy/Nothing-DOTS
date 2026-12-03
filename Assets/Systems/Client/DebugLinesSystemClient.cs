using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

[WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.LocalSimulation)]
partial struct DebugLinesSystemClient : ISystem
{
    public const float Lifetime = 0.5f;
    public bool IsEnabled;

    NativeArray<Entity>.ReadOnly Batches;

    void ISystem.OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DebugLinesSettings>();
    }

    void ISystem.OnUpdate(ref SystemState state)
    {
        if (!Batches.IsCreated)
        {
            DebugLinesSettings settings = SystemAPI.GetSingleton<DebugLinesSettings>();
            Batches = CreateBatches(state.EntityManager, settings);
        }

        EntityCommandBuffer commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<DebugLineRpc>>()
            .WithEntityAccess())
        {
            NetcodeEndPoint ep = new(request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO, request.ValueRO.SourceConnection);
            commandBuffer.DestroyEntity(entity);

            foreach (var (player, lines) in
                SystemAPI.Query<RefRO<RealPlayer>, DynamicBuffer<BufferedLine>>())
            {
                if (player.ValueRO.ConnectionId != ep.ConnectionId.Value) continue;
                lines.Add(new BufferedLine()
                {
                    Position = command.ValueRO.Position,
                    Color = command.ValueRO.Color,
                    Age = 0f,
                });
            }
        }

        PausableTime t = SystemAPI.GetSingleton<PausableTime>();
        if (t.IsPaused) return;

        NativeArray<Segments.Segment> batches = new(Batches.Length, Allocator.Temp);

        for (int i = 0; i < Batches.Length; i++)
        {
            batches[i] = Segments.Core.GetSegment(state.EntityManager, Batches[i]);
        }

        foreach (var lines in
            SystemAPI.Query<DynamicBuffer<BufferedLine>>())
        {
            for (int i = 0; i < batches.Length; i++)
            {
                batches[i].Buffer.Clear();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                if ((lines.RefOf(i).Age += SystemAPI.Time.DeltaTime) >= Lifetime) lines.RemoveAtSwapBack(i--);
                else if (IsEnabled) batches[lines[i].Color - 1].Buffer.Add(lines[i].Position);
            }

            for (int i = 0; i < batches.Length; i++)
            {
                Segments.Core.SetSegmentChanged(state.EntityManager, Batches[i]);
            }
        }

        batches.Dispose();
    }

    static NativeArray<Entity>.ReadOnly CreateBatches(EntityManager entityManager, DebugLinesSettings settings)
    {
        NativeArray<Entity> _batches = new(7, Allocator.Persistent);
        Segments.Core.Create(entityManager, out _batches.RefOf(0), settings.M001.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(1), settings.M010.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(2), settings.M011.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(3), settings.M100.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(4), settings.M101.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(5), settings.M110.Value);
        Segments.Core.Create(entityManager, out _batches.RefOf(6), settings.M111.Value);
        return _batches.AsReadOnly();
    }

    public void OnDisconnect()
    {
        Debug.Log($"{DebugEx.ClientPrefix} Clearing debug lines");

        NativeArray<Segments.Segment> batches = new(Batches.Length, Allocator.Temp);

        for (int i = 0; i < Batches.Length; i++)
        {
            batches[i] = Segments.Core.GetSegment(ConnectionManager.ClientOrDefaultWorld.EntityManager, Batches[i]);
        }

        for (int i = 0; i < batches.Length; i++)
        {
            batches[i].Buffer.Clear();
        }

        for (int i = 0; i < batches.Length; i++)
        {
            Segments.Core.SetSegmentChanged(ConnectionManager.ClientOrDefaultWorld.EntityManager, Batches[i]);
        }

        batches.Dispose();
    }
}
