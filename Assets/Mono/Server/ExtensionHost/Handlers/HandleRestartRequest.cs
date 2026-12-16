using Microsoft.VisualStudio.Shared.VSCodeDebugProtocol;
using Microsoft.VisualStudio.Shared.VSCodeDebugProtocol.Messages;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;

partial class DebugHost
{
    protected override RestartResponse HandleRestartRequest(RestartArguments arguments)
    {
        Log.Trace($"[Handler] Restart");
        EntityManager e = ConnectionManager.ServerOrDefaultWorld.EntityManager;
        if (e.Exists(_entity))
        {
            Processor processor = e.GetComponentData<Processor>(_entity);
            ProcessorSourceSystemServer.DisposeProcessorResources(e.WorldUnmanaged, _entity);
            ProcessorSourceSystemServer.ResetProcessor(ref processor);
            DynamicBuffer<ProcessorMemoryBuffer> mem = e.GetBuffer<ProcessorMemoryBuffer>(_entity);
            unsafe { UnsafeUtility.MemClear(mem.GetUnsafePtr(), mem.Length); }
            processor.Signal = Vibrissa.Runtime.Bytecode.Signal.None;
            processor.DebugContext.Stopped = ProcessorDebugSystemServer.StopReason.No;
            processor.DebugContext.IsStopUnhandled = true;
            e.SetComponentData(_entity, processor);
            return new RestartResponse();
        }
        else
        {
            throw new ProtocolException($"Entity {_entity} got destroyed");
        }
    }
}
