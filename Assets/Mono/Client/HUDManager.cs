using System;
using System.Diagnostics.CodeAnalysis;
using UnityEngine;
using UnityEngine.UIElements;

public class HUDManager : Singleton<HUDManager>
{
    [SerializeField, NotNull] UIDocument? _ui = default;
    internal HUDSchema? ui;

    float _refreshAt;
    float _fpsRefreshAt;
    float _maxDeltaTime;
    float _fps;

    void OnEnable()
    {
        UI.Register(_ui);
        ui = new(_ui.rootVisualElement);
        ConnectionManager.ClientOrDefaultWorld.GetSystem<DebugLabelSystemClient>().IsEnabled = ui.DebugOverlayToggle.value;
        ConnectionManager.ClientOrDefaultWorld.Unmanaged.GetSystem<DebugLinesSystemClient>().IsEnabled = ui.DebugOverlayToggle.value;
        ui.DebugOverlayToggle.RegisterValueChangedCallback(e =>
        {
            if (ConnectionManager.ClientOrDefaultWorld is null) return;
            ConnectionManager.ClientOrDefaultWorld.GetSystem<DebugLabelSystemClient>().IsEnabled = e.newValue;
            ConnectionManager.ClientOrDefaultWorld.Unmanaged.GetSystem<DebugLinesSystemClient>().IsEnabled = e.newValue;
        });
    }

    void Update()
    {
        float now = Time.time;

        _maxDeltaTime = MathF.Max(_maxDeltaTime, Time.deltaTime);
        if (now >= _fpsRefreshAt)
        {
            _fpsRefreshAt = now + 1f;
            _fps = 1f / _maxDeltaTime;
            _maxDeltaTime = 0f;
        }

        if (now >= _refreshAt && ui.IsVisible())
        {
            ui.LabelFps.text = float.IsInfinity(_fps) || float.IsNaN(_fps) ? "N/A" : MathF.Round(_fps).ToString();

            if (PlayerSystemClient.GetInstance(ConnectionManager.ClientOrDefaultWorld.Unmanaged).TryGetLocalPlayer(out Player localPlayer))
            {
                ui.LabelResources.text = (MathF.Floor(localPlayer.Resources * 10f) / 10f).ToString();
                ui.LabelTeam.text = localPlayer.Team.ToString();

                ui.LabelResources.parent.style.display = DisplayStyle.Flex;
                ui.LabelTeam.parent.style.display = DisplayStyle.Flex;
            }
            else
            {
                ui.LabelResources.parent.style.display = DisplayStyle.None;
                ui.LabelTeam.parent.style.display = DisplayStyle.None;
            }

            _refreshAt = now + 0.1f;
        }
    }
}
