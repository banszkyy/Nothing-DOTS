using System.Runtime.InteropServices;
using Unity.Mathematics;

using u8 = System.Byte;
using i8 = System.SByte;
using u16 = System.UInt16;
using i16 = System.Int16;
using u32 = System.UInt32;
using i32 = System.Int32;
using f32 = System.Single;

/// <summary>
/// Size: 1
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_LEDS
{
    public i8 CustomLED;
}

/// <summary>
/// Size: 2
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_Vehicle
{
    public i8 InputForward;
    public i8 InputSteer;
}

public enum TurretCommand : byte
{
    None,
    ShootNow,
    ShootOnce,
}

/// <summary>
/// Size: 17
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_CombatTurret
{
    public TurretCommand Command;
    public f32 TurretTargetRotation;
    public f32 TurretTargetAngle;
    public f32 TurretCurrentRotation;
    public f32 TurretCurrentAngle;
}

public enum BuilderTurretCommand : byte
{
    None,
    Build,
    OkResponse,
    DoneResponse,
    FailResponse,
}

/// <summary>
/// Size: 17
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_BuilderTurret
{
    public BuilderTurretCommand Command;
    public f32 TurretTargetRotation;
    public f32 TurretTargetAngle;
    public f32 TurretCurrentRotation;
    public f32 TurretCurrentAngle;
}

/// <summary>
/// Size: 1
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_Extractor
{
    public u8 InputExtract;
}

/// <summary>
/// Size: 5
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_Transporter
{
    public u8 LoadDirection;
    public i32 CurrentLoad;
}

/// <summary>
/// Size: 16
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct RadarResponse
{
    public readonly float3 Point;
    public readonly u8 SpeedSignal;
    public readonly u8 Clutter;
    public readonly u8 Fingerprint;
    public readonly u8 Meta;

    public RadarResponse(float3 point, u8 speedSignal, u8 clutter, u8 fingerprint, u8 meta)
    {
        Point = point;
        SpeedSignal = speedSignal;
        Clutter = clutter;
        Fingerprint = fingerprint;
        Meta = meta;
    }
}

/// <summary>
/// Size: 24
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_GPS
{
    public float3 Position;
    public float3 Forward;
}

/// <summary>
/// Size: 1
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_Facility
{
    public const u8 SignalEnqueueHash = 1;
    public const u8 SignalDequeueHash = 2;
    public const u8 SignalDequeueSuccess = 3;
    public const u8 SignalDequeueFailure = 4;

    public u8 Signal;
    public i32 HashLocation;
}

/// <summary>
/// Size: 1
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_RadioJammer
{
    public u8 Signal;
}

/// <summary>
/// Size: 1
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MappedMemory_RadarJammer
{
    public u8 Signal;
}

[StructLayout(LayoutKind.Explicit)]
public struct MappedMemory
{
    [FieldOffset(0)] public MappedMemory_GPS GPS;
    [FieldOffset(24)] public MappedMemory_Vehicle Vehicle;
    [FieldOffset(26)] public MappedMemory_LEDS Leds;

    const int GenericModulesSize = 27;

    [FieldOffset(GenericModulesSize)] public MappedMemory_CombatTurret CombatTurret;
    [FieldOffset(GenericModulesSize)] public MappedMemory_BuilderTurret BuilderTurret;
    [FieldOffset(GenericModulesSize)] public MappedMemory_Extractor Extractor;
    //[FieldOffset(GenericModulesSize)] public MappedMemory_Transporter Transporter;
    //[FieldOffset(GenericModulesSize)] public MappedMemory_Facility Facility;
    [FieldOffset(GenericModulesSize)] public MappedMemory_RadioJammer RadioJammer;
    [FieldOffset(GenericModulesSize)] public MappedMemory_RadarJammer RadarJammer;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct RadarContactItem
{
    public readonly float3 Point;
    public readonly float radialVel;
    public readonly byte strength;
    public readonly byte emission;

    public RadarContactItem(float3 point, float radialVel, byte strength, byte emission)
    {
        Point = point;
        this.radialVel = radialVel;
        this.strength = strength;
        this.emission = emission;
    }
}
