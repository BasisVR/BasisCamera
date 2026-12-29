using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>What the focus needs to know about a person: where the face is, how deep the body is, and which part was pressed.</summary>
public static partial class BasisCameraSubjectPicker
{
    /// <summary>What clothes and hair add around a body, as a share of the hips to neck length, and how far a face lies in front of the middle of its head.</summary>
    private const float ClothesShare = 0.12f, FaceShare = 0.75f;
    [NoAutoStaticsCleanup]
    private static readonly HumanBodyBones[] BodyParts =
    {
        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
    };
    private const int FirstArm = 11;

    /// <summary>Everybody a ray may touch, by where their body is and by the bounds of what is drawn.</summary>
    public static void CollectAlongRay(Ray ray, float maxDistance, float padding, List<IBasisPlayer> into)
    {
        into.Clear();
        Vector3 origin = ray.origin, direction = ray.direction.normalized;
        EnsureCandidates();
        for (int Index = 0; Index < candidates.Count; Index++)
        {
            IBasisPlayer player = candidates[Index];
            BasisAvatar avatar = player.IsDestroyed ? null : player.BasisAvatar;
            if (avatar == null || !avatar.gameObject.activeInHierarchy)
            {
                continue;
            }
            bool near = TryReadTorso(avatar, out Vector3 hips, out _, out float torso) && RaySphereOverlaps(origin, direction, hips, torso * SubjectReachRatio + padding, maxDistance);
            if (near || TryResolveHitBounds(avatar, origin, direction, out float entry, out _) && entry <= maxDistance)
            {
                into.Add(player);
            }
        }
    }

    /// <summary>The eyes while they look towards the lens, else the side of the head that is seen.</summary>
    public static bool TryGetFace(BasisAvatar avatar, Vector3 eye, out Vector3 face)
    {
        face = default;
        if (!TryReadTorso(avatar, out _, out Vector3 neck, out float torso))
        {
            return false;
        }
        Transform head = Bone(avatar, HumanBodyBones.Head);
        if (head == null)
        {
            return false;
        }
        Vector3 at = head.position;
        float span = Mathf.Max(Vector3.Distance(at, neck), torso * 0.18f) * HeadSpanRatio;
        Vector3 middle = at + HeadAxis(at, neck) * (span * 0.5f), toLens = (eye - middle).normalized;
        Transform left = Bone(avatar, HumanBodyBones.LeftEye), right = Bone(avatar, HumanBodyBones.RightEye);
        if (left != null && right != null)
        {
            Vector3 eyes = (left.position + right.position) * 0.5f;
            if (Vector3.Dot(eyes - at, toLens) > 0f)
            {
                face = eyes;
                return true;
            }
        }
        face = middle + toLens * (span * HeadRadiusRatio * FaceShare);
        return true;
    }

    /// <summary>The middle of the body, for whoever has no face in the picture.</summary>
    public static bool TryGetBody(IBasisPlayer player, out Vector3 body)
    {
        if (TryReadTorso(player.BasisAvatar, out Vector3 hips, out Vector3 neck, out _))
        {
            body = Vector3.Lerp(hips, neck, 0.6f);
            return true;
        }
        bool found = TryGetPlayerBounds(player, out Bounds bounds);
        body = bounds.center;
        return found;
    }

    /// <summary>The nearest and the farthest depth of a body along <paramref name="forward"/>, seen from <paramref name="eye"/>.</summary>
    /// <param name="skipArms">For whoever holds the camera: their arms reach up to the lens.</param>
    public static bool TryMeasureDepth(IBasisPlayer player, Vector3 eye, Vector3 forward, bool skipArms, out float near, out float far)
    {
        near = float.PositiveInfinity;
        far = float.NegativeInfinity;
        BasisAvatar avatar = player.BasisAvatar;
        if (!TryReadTorso(avatar, out Vector3 hips, out Vector3 neck, out float torso))
        {
            if (!TryGetPlayerBounds(player, out Bounds bounds))
            {
                return false;
            }
            float middle = Vector3.Dot(bounds.center - eye, forward), reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)));
            near = middle - reach;
            far = middle + reach;
            return true;
        }
        float clothes = torso * ClothesShare, body = torso * TorsoRadiusRatio;
        int parts = skipArms ? FirstArm : BodyParts.Length;
        for (int Index = 0; Index < parts; Index++)
        {
            Transform bone = Bone(avatar, BodyParts[Index]);
            if (bone == null)
            {
                continue;
            }
            Vector3 at = bone.position;
            float thick = Index < 4 ? body : torso * LimbRadiusRatio;
            if (BodyParts[Index] == HumanBodyBones.Head)
            {
                float span = Mathf.Max(Vector3.Distance(at, neck), torso * 0.18f) * HeadSpanRatio;
                at += HeadAxis(at, neck) * (span * 0.5f);
                thick = span * HeadRadiusRatio;
            }
            float depth = Vector3.Dot(at - eye, forward);
            near = Mathf.Min(near, depth - thick - clothes);
            far = Mathf.Max(far, depth + thick + clothes);
        }
        return far > near;
    }

    /// <summary>The part of a body next to a point on it.</summary>
    public static Transform NearestPart(IBasisPlayer player, Vector3 point)
    {
        BasisAvatar avatar = player.BasisAvatar;
        Transform nearest = null;
        float best = float.PositiveInfinity;
        for (int Index = 0; HasSkeleton(avatar) && Index < BodyParts.Length; Index++)
        {
            Transform bone = Bone(avatar, BodyParts[Index]);
            float distance = bone != null ? (bone.position - point).sqrMagnitude : float.PositiveInfinity;
            if (distance < best)
            {
                best = distance;
                nearest = bone;
            }
        }
        return nearest != null ? nearest : avatar != null ? avatar.transform : null;
    }
}
