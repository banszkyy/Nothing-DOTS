using Unity.Entities;
using UnityEngine;

public struct DebugLinesSettings : IComponentData
{
    public required UnityObjectRef<Material> M001;
    public required UnityObjectRef<Material> M010;
    public required UnityObjectRef<Material> M011;
    public required UnityObjectRef<Material> M100;
    public required UnityObjectRef<Material> M101;
    public required UnityObjectRef<Material> M110;
    public required UnityObjectRef<Material> M111;
}
