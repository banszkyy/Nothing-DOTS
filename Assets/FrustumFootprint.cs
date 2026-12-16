using System.Collections.Generic;
using UnityEngine;

public sealed class FrustumFootprint
{
    readonly Plane[] _planes = new Plane[6];
    List<Vector3> _in = new(12);
    List<Vector3> _out = new(12);

    public void Compute(Camera camera, Rect worldXZ, float groundY, float maxDistance, List<Vector2> result)
    {
        GeometryUtility.CalculateFrustumPlanes(camera, _planes);

        Transform t = camera.transform;
        float far = Mathf.Min(maxDistance, camera.farClipPlane);
        _planes[5] = new Plane(-t.forward, t.position + (t.forward * far));

        _in.Clear();
        _in.Add(new Vector3(worldXZ.xMin, groundY, worldXZ.yMin));
        _in.Add(new Vector3(worldXZ.xMax, groundY, worldXZ.yMin));
        _in.Add(new Vector3(worldXZ.xMax, groundY, worldXZ.yMax));
        _in.Add(new Vector3(worldXZ.xMin, groundY, worldXZ.yMax));

        for (int p = 0; p < _planes.Length && _in.Count > 0; p++)
        {
            Clip(_planes[p]);
        }

        result.Clear();
        if (_in.Count < 3) return;

        foreach (Vector3 v in _in)
        {
            result.Add(new Vector2(v.x, v.z));
        }
    }

    void Clip(Plane plane)
    {
        _out.Clear();
        for (int i = 0; i < _in.Count; i++)
        {
            Vector3 a = _in[i], b = _in[(i + 1) % _in.Count];
            float da = plane.GetDistanceToPoint(a);
            float db = plane.GetDistanceToPoint(b);
            if (da >= 0f) _out.Add(a);
            if ((da >= 0f) != (db >= 0f)) _out.Add(Vector3.Lerp(a, b, da / (da - db)));
        }
        (_in, _out) = (_out, _in);
    }
}
