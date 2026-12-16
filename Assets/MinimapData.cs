using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;

[Serializable]
public sealed class MinimapLine
{
    public List<Vector2> PointsXZ = new();
    public Color Color = Color.white;
    public float WidthPx = 2f;
}

[Serializable]
public sealed class MinimapMarker
{
    public Vector2 PositionXZ;
    public string Glyph = "A";
    public FontAsset? Font;
    public Color Color = Color.white;
    public float SizePx = 18f;
}

public sealed class MinimapModel
{
    public readonly List<MinimapLine> Lines = new();
    public readonly List<MinimapMarker> Markers = new();

    public int LinesVersion { get; private set; }
    public int MarkersVersion { get; private set; }

    public void LinesChanged() => LinesVersion++;
    public void MarkersChanged() => MarkersVersion++;
}
