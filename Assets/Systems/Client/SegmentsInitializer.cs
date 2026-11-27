using Segments;
using Unity.Entities;

[WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.LocalSimulation)]
partial struct SegmentsInitializer : ISystem
{
    void ISystem.OnCreate(ref SystemState state)
    {
        Core.Initialize();
    }
}
