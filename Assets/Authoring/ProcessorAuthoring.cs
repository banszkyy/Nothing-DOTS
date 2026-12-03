using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using UnityEngine;

[AddComponentMenu("Authoring/Processor")]
class ProcessorAuthoring : MonoBehaviour
{
    [Header("Options")]
    [SerializeField, Min(0)] internal int CyclesPerTick;
    [SerializeField, Min(0)] internal int MemorySize;
    [SerializeField, Min(0)] internal float EmissionPower;

    [Header("LEDs")]
    [SerializeField] GameObject? StatusLED = default;
    [SerializeField] GameObject? NetworkReceiveLED = default;
    [SerializeField] GameObject? NetworkSendLED = default;
    [SerializeField] GameObject? CustomLED = default;

#if UNITY_EDITOR
    [Header("Initialization")]
    [SerializeField] string? Script = default;
#endif

    class Baker : Baker<ProcessorAuthoring>
    {
        public override void Bake(ProcessorAuthoring authoring)
        {
            if (authoring.CyclesPerTick == 0) Debug.LogWarning($"{DebugEx.BakingPrefix} {nameof(CyclesPerTick)} is `0` on `{authoring.gameObject}`", authoring);
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent<Processor>(entity, new()
            {
                CyclesPerTick = authoring.CyclesPerTick,
                EmissionPower = authoring.EmissionPower,
                MemorySize = authoring.MemorySize,

                StatusLED = new(authoring.StatusLED != null ? GetEntity(authoring.StatusLED, TransformUsageFlags.Dynamic) : Entity.Null),
                NetworkReceiveLED = new(authoring.NetworkReceiveLED != null ? GetEntity(authoring.NetworkReceiveLED, TransformUsageFlags.Dynamic) : Entity.Null),
                NetworkSendLED = new(authoring.NetworkSendLED != null ? GetEntity(authoring.NetworkSendLED, TransformUsageFlags.Dynamic) : Entity.Null),
                CustomLED = new(authoring.CustomLED != null ? GetEntity(authoring.CustomLED, TransformUsageFlags.Dynamic) : Entity.Null),
#if UNITY_EDITOR
                SourceFile = authoring.Script is not null ? new FileId(authoring.Script, NetcodeEndPoint.Server) : default,
#endif
            });
            AddBuffer<BufferedLogPiece>(entity);
            AddComponent<LogPieces>(entity);
            DynamicBuffer<ProcessorMemoryBuffer> memory = AddBuffer<ProcessorMemoryBuffer>(entity);
            memory.ResizeUninitialized(authoring.MemorySize);
            unsafe
            {
                UnsafeUtility.MemClear(memory.GetUnsafePtr(), memory.Length);
            }
        }
    }
}
