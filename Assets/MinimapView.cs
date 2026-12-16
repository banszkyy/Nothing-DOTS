using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class MinimapView : VisualElement
{
    public Color ObstacleFill = new Color32(88, 100, 112, 255);
    public Color ObstacleOutline = new Color32(170, 185, 200, 255);
    public float ObstacleOutlinePx = 1f;

    public Color FrustumFill = new(1f, 1f, 1f, 0.12f);
    public Color FrustumOutline = Color.white;
    public float FrustumOutlinePx = 1.5f;

    public Rect WorldXZ;

    readonly MinimapModel _model;
    MapTransform _map;

    readonly List<MapObstacle> _obstacles = new();
    readonly List<Vector2> _frustum = new(12);
    readonly List<Label> _markerPool = new();

    readonly VisualElement _obstacleLayer;
    readonly VisualElement _lineLayer;
    readonly VisualElement _markerLayer;
    readonly VisualElement _frustumLayer;

    int _linesSeen = -1;
    int _markersSeen = -1;

    public MinimapView(Rect worldXZ, MinimapModel model)
    {
        WorldXZ = worldXZ;
        _model = model;
        style.overflow = Overflow.Hidden;

        _obstacleLayer = AddLayer(DrawObstacles);
        _lineLayer = AddLayer(DrawLines);
        _markerLayer = AddLayer(null);
        _frustumLayer = AddLayer(DrawFrustum);

        RegisterCallback<GeometryChangedEvent>(_ => OnResized());
    }

    VisualElement AddLayer(System.Action<MeshGenerationContext>? draw)
    {
        VisualElement layer = new() { pickingMode = PickingMode.Ignore };
        layer.style.position = Position.Absolute;
        layer.style.left = 0;
        layer.style.top = 0;
        layer.style.right = 0;
        layer.style.bottom = 0;
        if (draw != null) layer.generateVisualContent += draw;
        Add(layer);
        return layer;
    }

    public void SetObstacles(IEnumerable<MapObstacle> obstacles)
    {
        _obstacles.Clear();
        _obstacles.AddRange(obstacles);
        _obstacleLayer.MarkDirtyRepaint();
    }

    public void SetFrustum(List<Vector2> polygonXZ)
    {
        if (Same(_frustum, polygonXZ)) return;
        _frustum.Clear();
        _frustum.AddRange(polygonXZ);
        _frustumLayer.MarkDirtyRepaint();
    }

    public void Refresh()
    {
        if (!_map.IsValid) return;

        if (_linesSeen != _model.LinesVersion)
        {
            _linesSeen = _model.LinesVersion;
            _lineLayer.MarkDirtyRepaint();
        }
        if (_markersSeen != _model.MarkersVersion)
        {
            _markersSeen = _model.MarkersVersion;
            SyncMarkers();
        }
    }

    public void WorldSizeChanged()
    {
        _map = new MapTransform(WorldXZ, contentRect.size);
        _obstacleLayer.MarkDirtyRepaint();
        _frustumLayer.MarkDirtyRepaint();
        _linesSeen = _markersSeen = -1;
        Refresh();
    }

    void OnResized()
    {
        WorldSizeChanged();
    }

    void DrawObstacles(MeshGenerationContext mgc)
    {
        if (!_map.IsValid) return;
        Painter2D p = mgc.painter2D;
        p.fillColor = ObstacleFill;
        p.strokeColor = ObstacleOutline;
        p.lineWidth = ObstacleOutlinePx;
        p.lineJoin = LineJoin.Miter;

        foreach (MapObstacle o in _obstacles)
        {
            p.BeginPath();
            if (o.Shape == ObstacleShape.Circle)
            {
                p.Arc(_map.ToMap(o.CenterXZ), o.HalfExtents.x * _map.PxPerMeter, 0f, 360f);
            }
            else
            {
                p.MoveTo(_map.ToMap(o.Corner(0)));
                for (int i = 1; i < 4; i++)
                {
                    p.LineTo(_map.ToMap(o.Corner(i)));
                }
            }
            p.ClosePath();
            p.Fill();
            if (ObstacleOutlinePx > 0f) p.Stroke();
        }
    }

    void DrawLines(MeshGenerationContext mgc)
    {
        if (!_map.IsValid) return;
        Painter2D p = mgc.painter2D;
        p.lineJoin = LineJoin.Round;
        p.lineCap = LineCap.Round;

        foreach (MinimapLine line in _model.Lines)
        {
            if (line.PointsXZ.Count < 2 || line.WidthPx <= 0f) continue;
            p.strokeColor = line.Color;
            p.lineWidth = line.WidthPx;
            p.BeginPath();
            p.MoveTo(_map.ToMap(line.PointsXZ[0]));
            for (int i = 1; i < line.PointsXZ.Count; i++)
            {
                p.LineTo(_map.ToMap(line.PointsXZ[i]));
            }
            p.Stroke();
        }
    }

    void SyncMarkers()
    {
        int count = _model.Markers.Count;
        while (_markerPool.Count < count) _markerPool.Add(CreateMarkerLabel());

        for (int i = 0; i < _markerPool.Count; i++)
        {
            Label label = _markerPool[i];
            if (i >= count)
            {
                label.style.display = DisplayStyle.None;
                continue;
            }

            MinimapMarker m = _model.Markers[i];
            float box = m.SizePx * 2f;
            Vector2 pos = _map.ToMap(m.PositionXZ);

            label.style.display = DisplayStyle.Flex;
            label.text = m.Glyph;
            label.style.color = m.Color;
            label.style.fontSize = m.SizePx;
            label.style.width = box;
            label.style.height = box;
            label.style.unityFontDefinition = m.Font != null
                ? new StyleFontDefinition(FontDefinition.FromSDFFont(m.Font))
                : new StyleFontDefinition(StyleKeyword.Null);
            label.style.translate = new Translate(pos.x - (box * 0.5f), pos.y - (box * 0.5f));
        }
    }

    Label CreateMarkerLabel()
    {
        Label label = new()
        {
            pickingMode = PickingMode.Ignore,
            usageHints = UsageHints.DynamicTransform,
            enableRichText = false,
        };
        label.style.position = Position.Absolute;
        label.style.left = 0;
        label.style.top = 0;
        label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
        label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.whiteSpace = WhiteSpace.NoWrap;
        _markerLayer.Add(label);
        return label;
    }

    void DrawFrustum(MeshGenerationContext mgc)
    {
        if (!_map.IsValid || _frustum.Count < 3) return;
        Painter2D p = mgc.painter2D;
        p.fillColor = FrustumFill;
        p.strokeColor = FrustumOutline;
        p.lineWidth = FrustumOutlinePx;
        p.lineJoin = LineJoin.Round;

        p.BeginPath();
        p.MoveTo(_map.ToMap(_frustum[0]));
        for (int i = 1; i < _frustum.Count; i++)
        {
            p.LineTo(_map.ToMap(_frustum[i]));
        }
        p.ClosePath();
        if (FrustumFill != default) p.Fill();
        if (FrustumOutline != default) p.Stroke();
    }

    static bool Same(List<Vector2> a, List<Vector2> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if ((a[i] - b[i]).sqrMagnitude > 1e-4f) return false;
        }
        return true;
    }
}
