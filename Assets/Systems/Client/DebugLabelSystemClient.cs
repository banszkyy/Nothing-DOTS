using System.Collections.Generic;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

[WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.LocalSimulation)]
public partial class DebugLabelSystemClient : SystemBase
{
    public const float Lifetime = 0.5f;
    public bool IsEnabled;

    Transform? _canvas;
    readonly List<WorldLabel> _instances = new();

    protected override void OnUpdate()
    {
        if (_canvas == null)
        {
            if (_canvas == null)
            {
                foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                {
                    if (canvas.name != "UICanvas") continue;
                    _canvas = canvas.transform;
                    break;
                }
            }
        }

        if (!SystemAPI.TryGetSingleton(out WorldLabelSettings config)) return;

        EntityCommandBuffer commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(World.Unmanaged);

        foreach (var (request, command, entity) in
            SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<DebugLabelRpc>>()
            .WithEntityAccess())
        {
            NetcodeEndPoint ep = new(request.ValueRO.SourceConnection == default ? default : SystemAPI.GetComponentRO<NetworkId>(request.ValueRO.SourceConnection).ValueRO, request.ValueRO.SourceConnection);
            commandBuffer.DestroyEntity(entity);

            foreach (var (_, playerR, labels) in
                SystemAPI.Query<RefRO<Player>, RefRO<RealPlayer>, DynamicBuffer<BufferedWorldLabel>>())
            {
                if (playerR.ValueRO.ConnectionId != ep.ConnectionId.Value) continue;
                labels.Add(new BufferedWorldLabel()
                {
                    Position = command.ValueRO.Position,
                    Color = command.ValueRO.Color,
                    Text = command.ValueRO.Text,
                    Age = 0f,
                });
            }
        }

        PausableTime t = SystemAPI.GetSingleton<PausableTime>();

        foreach (var labels in
            SystemAPI.Query<DynamicBuffer<BufferedWorldLabel>>())
        {
            if (!t.IsPaused)
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    if ((labels.RefOf(i).Age += SystemAPI.Time.DeltaTime) >= Lifetime) labels.RemoveAtSwapBack(i--);
                }
            }

            for (int i = IsEnabled ? System.Math.Min(labels.Length, _instances.Count) - 1 : -1; i >= 0; i--)
            {
                RefreshLabel(in labels.RefOf(i), _instances[i]);
            }

            for (int i = labels.Length; i < _instances.Count; i++)
            {
                if (!_instances[i].gameObject.activeSelf) continue;
                _instances[i].gameObject.SetActive(false);
            }

            for (int i = _instances.Count; i < labels.Length; i++)
            {
                GameObject o = Object.Instantiate(config.Prefab.Value, Vector3.zero, Quaternion.identity, _canvas);
                var v = o.GetComponent<WorldLabel>();
                _instances.Add(v);
                RefreshLabel(in labels.RefOf(i), v);
            }
        }
    }

    static Color FromHex(string hex) => new(System.Convert.ToInt32(hex[1..3], 16) / 255f, System.Convert.ToInt32(hex[3..5], 16) / 255f, System.Convert.ToInt32(hex[5..7], 16) / 255f);
    static readonly Color c000 = FromHex("#8e8e8e");
    static readonly Color c001 = FromHex("#0A2FE5");
    static readonly Color c010 = FromHex("#1FEE1A");
    static readonly Color c011 = FromHex("#1AECEC");
    static readonly Color c100 = FromHex("#E92319");
    static readonly Color c101 = FromHex("#E011F1");
    static readonly Color c110 = FromHex("#FFDF17");
    static readonly Color c111 = FromHex("#FFFFFF");

    static void RefreshLabel(in BufferedWorldLabel label, WorldLabel value)
    {
        Vector3 screenPoint = MainCamera.Camera.WorldToScreenPoint(label.Position);
        bool isVisible = screenPoint.z > 0f;

        if (value.gameObject.activeSelf != isVisible)
        {
            value.gameObject.SetActive(isVisible);
        }
        if (!isVisible) return;

        Color color = label.Color switch
        {
            0b_000 => c000,
            0b_001 => c001,
            0b_010 => c010,
            0b_011 => c011,
            0b_100 => c100,
            0b_101 => c101,
            0b_110 => c110,
            0b_111 => c111,
            _ => new Color(1.0f, 1.0f, 1.0f),
        };

        if (value.TextMeshPro.text != label.Text) value.TextMeshPro.text = label.Text.ToString();
        if (value.TextMeshPro.color != color) value.TextMeshPro.color = color;

        screenPoint.z = 0f;
        value.GetComponent<RectTransform>().anchoredPosition = screenPoint;
    }

    public void OnDisconnect()
    {
        Debug.Log($"{DebugEx.ClientPrefix} Destroying debug labels");

        foreach (WorldLabel item in _instances)
        {
            Object.Destroy(item.gameObject);
        }
        _instances.Clear();
    }
}
