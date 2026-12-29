using Basis.Cinematics;
using UnityEngine;

public static class BasisCameraSubjectAim
{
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

    /// <summary>
    /// Your eyes as they are in this frame, with the body they belong to. In first person the camera driver still
    /// holds the head as the last frame drew it, which is behind by however long that frame took.
    /// </summary>
    public static Pose EyesNow(bool thirdPerson, bool eyeTracked, Pose eye, Pose cameraDriverHead) => eyeTracked && !thirdPerson ? eye : cameraDriverHead;

    /// <summary>From the bone to the outside of the body there, in metres on an avatar of usual size, facing forward.</summary>
    public static Vector3 FromBone(BasisCameraAimPoint aim)
    {
        switch (aim)
        {
            case BasisCameraAimPoint.Chest: return new Vector3(0f, 0.05f, 0.12f);
            case BasisCameraAimPoint.LowerBack: return new Vector3(0f, -0.05f, -0.12f);
            default: return Vector3.zero;
        }
    }

    public static bool IsBodyPart(BasisCameraAimPoint aim) => aim != BasisCameraAimPoint.Normal && aim != BasisCameraAimPoint.Head;
}
