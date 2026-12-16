using UnityEngine;

public enum ObstacleShape
{
    Box,
    Circle,
}

public readonly struct MapObstacle
{
    public readonly ObstacleShape Shape;
    public readonly Vector2 CenterXZ;
    public readonly Vector2 HalfExtents;
    public readonly float YawDegrees;

    MapObstacle(ObstacleShape shape, Vector2 center, Vector2 half, float yaw)
    {
        Shape = shape;
        CenterXZ = center;
        HalfExtents = half;
        YawDegrees = yaw;
    }

    public static MapObstacle Box(Vector2 center, Vector2 size, float yawDegrees) =>
        new(ObstacleShape.Box, center, size * 0.5f, yawDegrees);

    public static MapObstacle Circle(Vector2 center, float radius) =>
        new(ObstacleShape.Circle, center, new Vector2(radius, radius), 0f);

    public Vector2 Corner(int corner)
    {
        float x = (corner is 1 or 2) ? HalfExtents.x : -HalfExtents.x;
        float z = corner >= 2 ? HalfExtents.y : -HalfExtents.y;
        float rad = YawDegrees * Mathf.Deg2Rad;
        float s = Mathf.Sin(rad), c = Mathf.Cos(rad);
        return CenterXZ + new Vector2((x * c) + (z * s), (-x * s) + (z * c));
    }
}
