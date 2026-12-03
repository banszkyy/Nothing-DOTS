using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

[BurstCompile]
[WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
public partial struct PlayerPositionSystemClient : ISystem
{
    float3 SyncedPosition;
    public float3 CurrentPosition;

    [BurstCompile]
    void ISystem.OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<NetworkId>();
    }

    [BurstCompile]
    void ISystem.OnUpdate(ref SystemState state)
    {
        if (CurrentPosition.Equals(SyncedPosition)) return;

        if (state.WorldUnmanaged.GetSystem<PlayerSystemClient>().TryGetLocalPlayer(state.WorldUnmanaged, out RealPlayer e) && e.ConnectionState == PlayerConnectionState.Connected)
        {
            EntityCommandBuffer commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            NetcodeUtils.CreateRPC(commandBuffer, state.WorldUnmanaged, new PlayerPositionSyncRpc()
            {
                Position = CurrentPosition,
            });
            SyncedPosition = CurrentPosition;
        }
    }

    public static ref PlayerPositionSystemClient GetInstance(in WorldUnmanaged world) => ref world.GetSystem<PlayerPositionSystemClient>();

    public void OnDisconnect()
    {
        SyncedPosition = default;
    }
}
