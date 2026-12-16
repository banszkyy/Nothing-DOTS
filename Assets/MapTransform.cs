using UnityEngine;

public readonly struct MapTransform
{
    public readonly float PxPerMeter;
    public bool IsValid => PxPerMeter > 0f;

    readonly Vector2 _worldMin;
    readonly Vector2 _worldMax;
    readonly Vector2 _offset;

    public MapTransform(Rect worldXZ, Vector2 sizePx)
    {
        _worldMin = worldXZ.min;
        _worldMax = worldXZ.max;
        PxPerMeter = Mathf.Min(sizePx.x / worldXZ.width, sizePx.y / worldXZ.height);
        _offset = (sizePx - (worldXZ.size * PxPerMeter)) * 0.5f;
    }

    public Vector2 ToMap(Vector2 xz) => _offset + new Vector2(
        (xz.x - _worldMin.x) * PxPerMeter,
        (_worldMax.y - xz.y) * PxPerMeter);
}
