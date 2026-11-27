using Unity.Burst;
using Unity.Mathematics;
using Unity.NetCode;

[BurstCompile]
public struct StartkitCreatedNotificationRpc : IRpcCommand
{
    public required float3 Position;
}
