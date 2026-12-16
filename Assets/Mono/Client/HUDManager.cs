using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

public class HUDManager : Singleton<HUDManager>
{
    [SerializeField, NotNull] UIDocument? _ui = null;
    [SerializeField, NotNull] FontAsset? _font = null;
    [SerializeField, NotNull] float maxFrustumDistance = 150f;

    internal HUDSchema? ui;

    float ViewSize = 100f;

    readonly MinimapModel _model = new();
    readonly FrustumFootprint _footprint = new();
    readonly List<Vector2> _polygon = new(12);

    MinimapView? _view;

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

        ui.MinimapContainer.Clear();

        _view = new MinimapView(new(-ViewSize / 2, -ViewSize / 2, ViewSize, ViewSize), _model)
        {
            FrustumOutlinePx = 1f,
            FrustumOutline = default,
            FrustumFill = new Color(0.5f, 0.5f, 0.5f, 0.05f),
        };
        _view.style.width = new Length(100f, LengthUnit.Percent);
        _view.style.height = new Length(100f, LengthUnit.Percent);
        _view.style.backgroundColor = (Color)new Color32(0, 0, 0, 255);
        _view.SetObstacles(new List<MapObstacle>()
        {

        });

        ui.MinimapContainer.Add(_view);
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

        if (!ui.IsVisible()) return;

        if (Input.GetKeyDown(KeyCode.R)) ViewSize = Math.Clamp(ViewSize - 10, 10, 500);
        if (Input.GetKeyDown(KeyCode.F)) ViewSize = Math.Clamp(ViewSize + 10, 10, 500);

        if (now >= _refreshAt)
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

        if (_view == null) return;

        if (ConnectionManager.ClientOrDefaultWorld.Unmanaged.GetSystem<PlayerSystemClient>().TryGetLocalPlayer(out Entity player))
        {
            DynamicBuffer<BufferedLine> lines = ConnectionManager.ClientOrDefaultWorld.EntityManager.GetBuffer<BufferedLine>(player, true);
            DynamicBuffer<BufferedWorldLabel> labels = ConnectionManager.ClientOrDefaultWorld.EntityManager.GetBuffer<BufferedWorldLabel>(player, true);
            bool linesChanged = false;
            bool markersChanged = false;

            if (_model.Lines.Count > lines.Length)
            {
                linesChanged = true;
                _model.Lines.RemoveRange(lines.Length, _model.Lines.Count - lines.Length);
            }

            for (int i = 0; i < lines.Length; i++)
            {
                MinimapLine line;
                if (i >= _model.Lines.Count)
                {
                    _model.Lines.Add(line = new MinimapLine());
                    linesChanged = true;
                }
                else
                {
                    line = _model.Lines[i];
                }

                Color color = lines[i].Color switch
                {
                    0b001 => new Color(0f, 0f, 1f, 1f),
                    0b010 => new Color(0f, 1f, 0f, 1f),
                    0b011 => new Color(0f, 1f, 1f, 1f),
                    0b100 => new Color(1f, 0f, 0f, 1f),
                    0b101 => new Color(1f, 0f, 1f, 1f),
                    0b110 => new Color(1f, 1f, 0f, 1f),
                    0b111 => new Color(1f, 1f, 1f, 1f),
                    _ => new Color(1f, 1f, 1f, 0.1f),
                };

                if (color != line.Color)
                {
                    line.Color = color;
                    linesChanged = true;
                }

                Vector2 p0 = new(lines[i].Position.c0.x, lines[i].Position.c0.z);
                Vector2 p1 = new(lines[i].Position.c1.x, lines[i].Position.c1.z);

                if (line.PointsXZ.Count != 2)
                {
                    line.PointsXZ.Clear();
                    line.PointsXZ.Add(p0);
                    line.PointsXZ.Add(p1);
                    linesChanged = true;
                }
                else
                {
                    if (line.PointsXZ[0] != p0)
                    {
                        line.PointsXZ[0] = p0;
                        linesChanged = true;
                    }

                    if (line.PointsXZ[1] != p1)
                    {
                        line.PointsXZ[1] = p1;
                        linesChanged = true;
                    }
                }
            }

            if (_model.Markers.Count > labels.Length)
            {
                linesChanged = true;
                _model.Markers.RemoveRange(labels.Length, _model.Markers.Count - labels.Length);
            }

            for (int i = 0; i < labels.Length; i++)
            {
                MinimapMarker marker;
                if (i >= _model.Markers.Count)
                {
                    _model.Markers.Add(marker = new MinimapMarker()
                    {
                        SizePx = 11,
                        Font = _font,
                    });
                    markersChanged = true;
                }
                else
                {
                    marker = _model.Markers[i];
                }

                Color color = labels[i].Color switch
                {
                    0b000 => new Color(0.5f, 0.5f, 0.5f, 1f),
                    0b001 => new Color(0f, 0f, 1f, 1f),
                    0b010 => new Color(0f, 1f, 0f, 1f),
                    0b011 => new Color(0f, 1f, 1f, 1f),
                    0b100 => new Color(1f, 0f, 0f, 1f),
                    0b101 => new Color(1f, 0f, 1f, 1f),
                    0b110 => new Color(1f, 1f, 0f, 1f),
                    0b111 => new Color(1f, 1f, 1f, 1f),
                    _ => new Color(1f, 1f, 1f, 0.1f),
                };

                if (color != marker.Color)
                {
                    marker.Color = color;
                    markersChanged = true;
                }

                if (labels[i].Text != marker.Glyph)
                {
                    marker.Glyph = labels[i].Text.ToString();
                    markersChanged = true;
                }

                float2 p = new float2(labels[i].Position.x, labels[i].Position.z);
                if (!p.Equals(marker.PositionXZ))
                {
                    marker.PositionXZ = p;
                    markersChanged = true;
                }
            }

            if (linesChanged) _model.LinesChanged();
            if (markersChanged) _model.MarkersChanged();
        }

        Rect newRect = new(Camera.main.transform.position.x - (ViewSize / 2), Camera.main.transform.position.z - (ViewSize / 2), ViewSize, ViewSize);
        if (newRect != _view.WorldXZ)
        {
            _view.WorldXZ = newRect;
            _view.WorldSizeChanged();
        }
    }

    void LateUpdate()
    {
        if (_view == null) return;

        _footprint.Compute(MainCamera.Camera, _view.WorldXZ, 0f, maxFrustumDistance, _polygon);
        _view.SetFrustum(_polygon);
        _view.Refresh();
    }
}
