using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Vibrissa;

[WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
partial class CompilerSystemClient : SystemBase
{
    readonly Dictionary<FileId, CompiledSource<CompiledSourceClient>> CompiledSources = new();
    readonly Dictionary<FileId, float> StatusRequestTimestamps = new();
    const float StatusRequestCooldownSec = 2f;

    public IReadOnlyDictionary<FileId, CompiledSource<CompiledSourceClient>> Sources => CompiledSources;

    protected override void OnUpdate()
    {
        EntityCommandBuffer commandBuffer = default;

        foreach ((RefRO<CompilerStatusRpc> command, Entity entity) in
            SystemAPI.Query<RefRO<CompilerStatusRpc>>()
            .WithAll<ReceiveRpcCommandRequest>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
            commandBuffer.DestroyEntity(entity);

            Debug.Log($"{DebugEx.ClientPrefix} Received compilation status `{command.ValueRO.Status}` for \"{command.ValueRO.File}\"");

            CompiledSources.Ensure(command.ValueRO.File, () => new(command.ValueRO.File, command.ValueRO.Version)).AddOrReplace(new CompiledSourceClient(
                command.ValueRO.File,
                command.ValueRO.Version,
                command.ValueRO.Status,
                command.ValueRO.Progress,
                command.ValueRO.IsSuccess,
                new NativeArray<UnitCommandDefinition>(command.ValueRO.UnitCommands, Allocator.Persistent)
            ));
        }

        foreach ((RefRO<CompilerSubstatusRpc> command, Entity entity) in
            SystemAPI.Query<RefRO<CompilerSubstatusRpc>>()
            .WithAll<ReceiveRpcCommandRequest>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
            commandBuffer.DestroyEntity(entity);

            if (!CompiledSources.TryGetValue(command.ValueRO.File, out CompiledSource<CompiledSourceClient>? source))
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received substatus for unknown compiled source \"{command.ValueRO.File}\"@{command.ValueRO.Version}");
                continue;
            }

            CompiledSourceClient? sourceVersion = source.TryGet(command.ValueRO.Version);
            if (sourceVersion is null)
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received substatus for unknown compiled source \"{command.ValueRO.File}\"@{command.ValueRO.Version}");
                continue;
            }

            sourceVersion.SubFiles.TryAdd(command.ValueRO.SubFileName, new ProgressRecord<(int Current, int Total)>(null));
            sourceVersion.SubFiles[command.ValueRO.SubFileName].Report((command.ValueRO.CurrentProgress, command.ValueRO.TotalProgress));
        }

        foreach ((RefRO<UnitCommandDefinitionRpc> command, Entity entity) in
            SystemAPI.Query<RefRO<UnitCommandDefinitionRpc>>()
            .WithAll<ReceiveRpcCommandRequest>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
            commandBuffer.DestroyEntity(entity);

            if (!CompiledSources.TryGetValue(command.ValueRO.File, out var source))
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received unit command for unknown compiled source \"{command.ValueRO.File}\"@{command.ValueRO.Version}");
                continue;
            }

            CompiledSourceClient? sourceVersion = source.TryGet(command.ValueRO.Version);
            if (sourceVersion is null)
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received unit command for unknown compiled source \"{command.ValueRO.File}\"@{command.ValueRO.Version}");
                continue;
            }

            if (!sourceVersion.UnitCommandDefinitions.HasValue)
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received unit command for compiled source \"{command.ValueRO.File}\" but the array is not created");
                continue;
            }

            sourceVersion.UnitCommandDefinitions.Value.AsSpan()[command.ValueRO.Index] = new(
                command.ValueRO.Id,
                command.ValueRO.Label,
                command.ValueRO.Parameters
            );
        }

        foreach ((RefRO<CompilationAnalysticsRpc> command, Entity entity) in
            SystemAPI.Query<RefRO<CompilationAnalysticsRpc>>()
            .WithAll<ReceiveRpcCommandRequest>()
            .WithEntityAccess())
        {
            if (!commandBuffer.IsCreated) commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);
            commandBuffer.DestroyEntity(entity);

            if (!CompiledSources.TryGetValue(command.ValueRO.File, out var source))
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received diagnostics for unknown compiled source \"{command.ValueRO.FileName}\"@{command.ValueRO.Version}");
                continue;
            }

            CompiledSourceClient? sourceVersion = source.TryGet(command.ValueRO.Version);
            if (sourceVersion is null)
            {
                Debug.LogError($"{DebugEx.ClientPrefix} Received diagnostics for unknown compiled source \"{command.ValueRO.FileName}\"@{command.ValueRO.Version}");
                continue;
            }

            IReadOnlyList<CompilationAnalysticsRpc> TakeOrphanSubdiagnostics(uint parent)
            {
                List<CompilationAnalysticsRpc> result = new();
                for (int i = sourceVersion.OrphanDiagnostics.Count - 1; i >= 0; i--)
                {
                    if (sourceVersion.OrphanDiagnostics[i].Parent == parent)
                    {
                        result.Add(sourceVersion.OrphanDiagnostics[i]);
                        sourceVersion.OrphanDiagnostics.RemoveAt(i);
                    }
                }
                return result;
            }

            ClientSimpleDiagnostic ToDiagnostic(CompilationAnalysticsRpc diagnostic)
            {
                return new ClientSimpleDiagnostic(
                    diagnostic.Id,
                    command.ValueRO.Level,
                    command.ValueRO.Message.ToString(),
                    new Position(command.ValueRO.Position, command.ValueRO.AbsolutePosition),
                    command.ValueRO.FileName.ToUri(),
                    TakeOrphanSubdiagnostics(diagnostic.Id).ToImmutableArray(ToDiagnostic)
                );
            }

            if (command.ValueRO.Parent != 0)
            {
                for (int i = 0; i < sourceVersion.ClientDiagnostics.Count; i++)
                {
                    ClientSimpleDiagnostic item = sourceVersion.ClientDiagnostics[i];
                    if (item.Id == command.ValueRO.Parent)
                    {
                        item.SubErrors.Add(ToDiagnostic(command.ValueRO));
                        goto found;
                    }
                }
                sourceVersion.OrphanDiagnostics.Add(command.ValueRO);
            found:;
            }
            else
            {
                sourceVersion.ClientDiagnostics.Add(ToDiagnostic(command.ValueRO));
            }
        }
    }

    public bool TryGetSource(in FileId file, long version, [NotNullWhen(true)] out CompiledSourceClient? source, in WorldUnmanaged world)
    {
        source = null;
        if (CompiledSources.TryGetValue(file, out CompiledSource<CompiledSourceClient>? _source))
        {
            if (version == -1) source = _source.Latest;
            else source = _source.TryGet(version);

            if (source is not null) return true;
        }

        float now = MonoTime.Now;
        if (StatusRequestTimestamps.TryGetValue(file, out float time) && now - time < StatusRequestCooldownSec) return false;
        StatusRequestTimestamps[file] = now;

        NetcodeUtils.CreateRPC(world, new CompilerStatusRequestRpc()
        {
            FileName = file,
            Version = version,
        });

        return false;
    }

    public void OnDisconnect()
    {
        Debug.Log($"{DebugEx.ClientPrefix} Clearing compiled sources");

        CompiledSources.Clear();
        StatusRequestTimestamps.Clear();
    }
}
