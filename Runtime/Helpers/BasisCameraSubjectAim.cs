using Basis.Cinematics;
using UnityEngine;

public static class BasisCameraSubjectAim
{
    public const float MinimumRadius = 0.05f;

    public static Vector3 LookPoint(BasisCameraAimPoint aim, Vector3 normalPoint, Vector3 headPoint, Vector3? bodyPart, float aimHeightOffset)
    {
        Vector3 point;
        switch (aim)
        {
            case BasisCameraAimPoint.Normal:
                point = normalPoint;
                break;
            case BasisCameraAimPoint.Head:
                point = headPoint;
                break;
            default:
                point = bodyPart ?? normalPoint;
                break;
        }
        return point + Vector3.up * aimHeightOffset;
    }

    public static bool IsBodyPart(BasisCameraAimPoint aim) => aim != BasisCameraAimPoint.Normal && aim != BasisCameraAimPoint.Head;

    public static float FramingRadius(float framingRadius) => Mathf.Max(MinimumRadius, framingRadius);
}
