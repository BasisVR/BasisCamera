using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
public partial class BasisHandHeldCamera
{
    public BasisCameraDetachedMarker detachedMarker = BasisCameraDetachedMarker.Puck;
    private readonly BasisCameraWireframeMarker wireframeMarker = new BasisCameraWireframeMarker();
    private GameObject followPipInstance, gizmoGripInstance;
    private AsyncOperationHandle<GameObject> followPipHandle;
    private BasisCameraFollowPuckPickup followPipPickup, gizmoGripPickup;
    private BoxCollider followPipGrabBox;
    private Vector3 followPipPrefabScale = Vector3.one, followPipMeasuredSize;
    private float detachedMarkerScale = 1f, appliedFollowPuckScale = -1f;
    private Renderer[] followPipRenderers;
    private bool markerInTheWay;
    private bool followPipLoading, followPipGrabbed, followPipRemoteHeld, gizmoGripGrabbed, gizmoGripLayered, remoteTookFromHand;
    private Vector3 remoteHeldPosition;
    private Quaternion remoteHeldRotation = Quaternion.identity;
    private ushort remoteHolder;
    private BasisGrabbedCameraSmoothing remoteHoldSmoothing;
    /// <summary>Puck sharing: when set, other players can grab this camera and fly it, also while it is in the hand or has no puck out.</summary>
    public bool puckShared;
    /// <summary>What is announced to other players: a shared camera can always be grabbed.</summary>
    public bool PuckShareLive => puckShared;
    /// <summary>True while another player is holding this camera's puck.</summary>
    public bool IsPuckHeldRemotely => followPipRemoteHeld;
    /// <summary>True while the detached marker is hidden from this player because it is right up against their view.</summary>
    public bool IsMarkerInTheWay => markerInTheWay;
    public float DetachedMarkerScale => detachedMarkerScale;
    public float BaseDetachedMarkerScale => BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
    private Transform FollowGripTransform
    {
        get
        {
            if (followPipGrabbed && followPipInstance != null) return followPipInstance.transform;
            if (gizmoGripGrabbed && gizmoGripInstance != null) return gizmoGripInstance.transform;
            return null;
        }
    }
    public void SetDetachedMarkerScale(float scale)
    {
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) scale = 1f;

        scale = Mathf.Clamp(scale, BasisCameraDetachedMarkers.MinScale, BasisCameraDetachedMarkers.MaxScale);
        if (Mathf.Approximately(scale, detachedMarkerScale)) return;

        detachedMarkerScale = scale;
        ApplyFollowPuckScale();
    }
    public void SetPuckShared(bool shared)
    {
        if (puckShared == shared)
        {
            return;
        }
        puckShared = shared;
        if (!shared)
        {
            followPipRemoteHeld = false;
            BasisNetworkPIPCameraDriver.ClearRemotePuckGrab();
        }
    }
    public bool TryGetFollowPipPose(out Vector3 pos, out Quaternion rot)
    {
        Transform grip = FollowGripTransform;
        if (grip != null)
        {
            grip.GetPositionAndRotation(out pos, out rot);
            pos -= FollowPuckOffset(rot);
            return true;
        }
        if (followPipRemoteHeld)
        {
            rot = remoteHeldRotation;
            pos = remoteHeldPosition - FollowPuckOffset(rot);
            return true;
        }
        pos = default;
        rot = Quaternion.identity;
        return false;
    }
    public void SetDetachedMarker(BasisCameraDetachedMarker mode)
    {
        if (detachedMarker == mode) return;
        detachedMarker = mode;
        if (mode != BasisCameraDetachedMarker.Puck) DespawnFollowPip();
        if (mode != BasisCameraDetachedMarker.Gizmo) HideDetachedGizmo();
    }
    internal void GetNetworkedMarkerPose(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (captureCamera == null) return;

        captureCamera.transform.GetPositionAndRotation(out position, out rotation);

        if (followPipRemoteHeld)
        {
            position = remoteHeldPosition;
            rotation = Modifiers.HoldsAim ? rotation : LensAlongMarker(remoteHeldRotation);
            return;
        }

        bool puckOut = detachedMarker == BasisCameraDetachedMarker.Puck && IsDetachedFromHand;
        if (!puckOut && !puckShared) return;

        if (puckOut && followPipInstance != null)
        {
            followPipInstance.transform.GetPositionAndRotation(out position, out Quaternion marker);
            // A held marker leads where the lens looks, unless that stays on the subject.
            if (!followPipGrabbed) rotation = marker;
            else if (!Modifiers.HoldsAim) rotation = LensAlongMarker(marker);
            return;
        }

        position += FollowPuckOffset(rotation);
    }
    internal void SetDetachedMarkerResizeWithGesture(bool enabled)
    {
        if (followPipPickup != null) followPipPickup.enableScaleWithGesture = enabled;
        if (gizmoGripPickup != null) gizmoGripPickup.enableScaleWithGesture = enabled;
    }
    private Vector3 FollowPuckOffset(Quaternion rotation) => rotation * new Vector3(0f, 0f, BasisCameraDetachedMarkers.ParkDistance(detachedMarkerScale) * BaseDetachedMarkerScale);
    /// <summary>Another player's hold: it takes the camera out of the hand until it is let go; the owner's own grip wins.</summary>
    private void UpdateRemotePuckHold()
    {
        if (followPipGrabbed || gizmoGripGrabbed)
        {
            followPipRemoteHeld = false;
            BasisNetworkPIPCameraDriver.ClearRemotePuckGrab();
            return;
        }

        bool wasHeld = followPipRemoteHeld;
        ushort holder = remoteHolder;
        followPipRemoteHeld = puckShared && BasisNetworkPIPCameraDriver.TryGetRemotePuckGrab(out remoteHeldPosition, out remoteHeldRotation, out remoteHolder);
        if (followPipRemoteHeld)
        {
            if (!wasHeld || holder != remoteHolder)
            {
                remoteHoldSmoothing.Restart();
            }
            remoteHoldSmoothing.Ease(ref remoteHeldPosition, ref remoteHeldRotation, BasisGrabbedCameraSmoothing.Seconds, Time.deltaTime);
            remoteTookFromHand |= !IsDetachedFromHand;
            DetachFromHand();
        }
        else if (remoteTookFromHand)
        {
            remoteTookFromHand = false;
            ReturnToHand();
        }
    }
    internal void ReturnToHandAfterRemoteHold() => remoteTookFromHand = true;
    private void UpdateFollowPip()
    {
        UpdateRemotePuckHold();
        bool detached = IsDetachedFromHand;

        if (!detached || detachedMarker != BasisCameraDetachedMarker.Puck) DespawnFollowPip();
        if (!detached || detachedMarker != BasisCameraDetachedMarker.Gizmo) HideDetachedGizmo();

        if (!detached) return;

        switch (detachedMarker)
        {
            case BasisCameraDetachedMarker.Puck:
                UpdateFollowPuck();
                break;
            case BasisCameraDetachedMarker.Gizmo:
                UpdateDetachedGizmo();
                break;
        }
    }
    private void UpdateFollowPuck()
    {
        if (followPipInstance == null)
        {
            SpawnFollowPip();
            return;
        }

        ApplyFollowPuckScale();
        PlaceFollowPuck();

        bool inTheWay = IsInTheWay(BasisCameraDetachedMarkers.DistanceToRenderers(BasisLocalCameraDriver.Position, followPipRenderers), markerInTheWay)
            || (!followPipGrabbed && BasisCameraDetachedMarkers.TryGetReach(followPipRenderers, out Vector3 middle, out float reach) && IsOnTopOfBody(middle, reach));
        if (inTheWay != markerInTheWay)
        {
            markerInTheWay = inTheWay;
            BasisCameraDetachedMarkers.SetRenderersEnabled(followPipRenderers, !inTheWay);
        }
        if (followPipGrabBox != null)
        {
            followPipGrabBox.enabled = followPipGrabbed || (!markerInTheWay && (followPipRemoteHeld || !OverOnPropPanel(followPipGrabBox)));
        }
    }
    private bool IsInTheWay(float distance, bool hidden) => BasisLocalCameraDriver.HasInstance && BasisCameraDetachedMarkers.InTheWay(distance, hidden, BaseDetachedMarkerScale);
    private bool IsOnTopOfBody(Vector3 marker, float radius)
    {
        if (!BasisLocalCameraDriver.HasInstance || cameraHidden || bodyInTheWay || cameraBodyRenderers == null) return false;
        Vector3 view = BasisLocalCameraDriver.Position;
        for (int Index = 0; Index < cameraBodyRenderers.Length; Index++)
        {
            Renderer body = cameraBodyRenderers[Index];
            if (body == null || !body.gameObject.activeInHierarchy) continue;
            if (BasisCameraDetachedMarkers.OnTopOf(view, marker, radius, body.localToWorldMatrix, body.localBounds, markerInTheWay, BaseDetachedMarkerScale)) return true;
        }
        return false;
    }
    private void PlaceFollowPuck()
    {
        if (followPipGrabbed)
        {
            return;
        }

        if (followPipRemoteHeld)
        {
            followPipInstance.transform.SetPositionAndRotation(remoteHeldPosition, remoteHeldRotation);
            return;
        }

        captureCamera.transform.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
        followPipInstance.transform.SetPositionAndRotation(pos + FollowPuckOffset(rot), rot);
    }
    /// <summary>
    /// The puck sits on the lens, so right after the camera leaves the hand its grab box can be over the prop's panel: it stays out of the
    /// pointer's way until it has moved clear, and a press meant for a panel button reaches the button.
    /// </summary>
    private bool OverOnPropPanel(BoxCollider grab)
    {
        return grab != null && onPropUICollider != null && onPropUICollider.enabled
            && BasisCameraDetachedMarkers.WorldBounds(grab).Intersects(onPropUICollider.bounds);
    }
    private void SpawnFollowPip()
    {
        if (followPipLoading || captureCamera == null) return;

        followPipLoading = true;
        followPipHandle = Addressables.LoadAssetAsync<GameObject>(BasisCameraDetachedMarkers.PuckPrefabAddress);
        followPipHandle.Completed += handle =>
        {
            followPipLoading = false;

            if (this == null || detachedMarker != BasisCameraDetachedMarker.Puck || !IsDetachedFromHand || captureCamera == null)
            {
                if (handle.IsValid()) Addressables.Release(handle);
                return;
            }

            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                BasisDebug.LogError("Follow PIP prefab failed to load.", BasisDebug.LogTag.Camera);
                if (handle.IsValid()) Addressables.Release(handle);
                return;
            }

            captureCamera.transform.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
            followPipInstance = Instantiate(handle.Result, pos + FollowPuckOffset(rot), rot);
            followPipInstance.name = "FollowCameraPip";
            followPipPrefabScale = followPipInstance.transform.localScale;
            appliedFollowPuckScale = -1f;
            followPipRenderers = followPipInstance.GetComponentsInChildren<Renderer>(false);
            markerInTheWay = false;
            RegisterSpawnedObject(followPipInstance);

            int overlayUi = BasisCameraCaptureLayers.Marker;
            if (overlayUi >= 0) BasisCameraCaptureLayers.SetLayerRecursively(followPipInstance, overlayUi);

            if (followPipInstance.TryGetComponent(out BasisCameraRemotePip remotePip)) Destroy(remotePip);
            foreach (Collider existing in followPipInstance.GetComponentsInChildren<Collider>(true)) existing.enabled = false;

            MakeFollowPipGrabbable(followPipInstance);
            ApplyFollowPuckScale();
        };
    }
    private void MakeFollowPipGrabbable(GameObject pip)
    {
        followPipGrabBox = pip.AddComponent<BoxCollider>();
        followPipMeasuredSize = Vector3.zero;
        if (BasisCameraDetachedMarkers.TryGetLocalRendererBounds(pip, out Vector3 center, out Vector3 size))
        {
            followPipGrabBox.center = center;
            followPipMeasuredSize = size;
        }
        RefreshFollowPuckGrabBox();

        followPipPickup = CreateGripPickup(pip);
        followPipPickup.OnInteractStartEvent.AddListener(_ => followPipGrabbed = true);
        followPipPickup.OnInteractStartEvent.AddListener(_ => LeaveStanding());
        followPipPickup.OnInteractEndEvent.AddListener(_ => followPipGrabbed = false);
    }
    private BasisCameraFollowPuckPickup CreateGripPickup(GameObject host)
    {
        BasisCameraFollowPuckPickup pickup = host.AddComponent<BasisCameraFollowPuckPickup>();
        pickup.Owner = this;
        pickup.enableScaleWithGesture = ResizeWithGesture;
        pickup.minScalePercent = BasisCameraDetachedMarkers.MinScale * 100f;
        pickup.maxScalePercent = BasisCameraDetachedMarkers.MaxScale * 100f;
        return pickup;
    }
    private void ApplyFollowPuckScale()
    {
        if (followPipInstance == null) return;

        float scale = BaseDetachedMarkerScale * detachedMarkerScale;
        if (Mathf.Approximately(scale, appliedFollowPuckScale)) return;

        appliedFollowPuckScale = scale;
        followPipInstance.transform.localScale = followPipPrefabScale * scale;
        RefreshFollowPuckGrabBox();
    }
    private void RefreshFollowPuckGrabBox()
    {
        if (followPipGrabBox != null) followPipGrabBox.size = BasisCameraDetachedMarkers.GrabBoxSize(followPipMeasuredSize, followPipPrefabScale.x, detachedMarkerScale);
    }
    private void DespawnFollowPip()
    {
        followPipGrabbed = false;
        followPipPickup = null;
        followPipGrabBox = null;
        followPipRenderers = null;
        markerInTheWay = false;
        followPipMeasuredSize = Vector3.zero;
        followPipPrefabScale = Vector3.one;
        appliedFollowPuckScale = -1f;
        if (followPipInstance != null)
        {
            ForgetSpawnedObject(followPipInstance);
            Destroy(followPipInstance);
            followPipInstance = null;
        }
        if (followPipHandle.IsValid()) Addressables.Release(followPipHandle);
    }
    private void UpdateDetachedGizmo()
    {
        if (captureCamera == null)
        {
            HideDetachedGizmo();
            return;
        }

        captureCamera.transform.GetPositionAndRotation(out Vector3 apex, out Quaternion rot);
        float scale = BaseDetachedMarkerScale * detachedMarkerScale, knobSize = BasisCameraWireframeMarker.KnobSize * scale;
        Vector3 knob = apex + FollowPuckOffset(rot);

        markerInTheWay = IsInTheWay(BasisCameraDetachedMarkers.DistanceToBox(BasisLocalCameraDriver.Position, Matrix4x4.TRS(apex, rot, Vector3.one * scale), BasisCameraWireframeMarker.LocalBounds), markerInTheWay)
            || (!gizmoGripGrabbed && IsOnTopOfBody(knob, knobSize * 0.5f));
        UpdateGizmoGrip(knob, rot, knobSize);
        if (markerInTheWay)
        {
            wireframeMarker.Hide();
            return;
        }
        wireframeMarker.Draw(apex, rot, scale, knob, knobSize);
    }
    private void UpdateGizmoGrip(Vector3 position, Quaternion rotation, float knobSize)
    {
        if (gizmoGripInstance == null) SpawnGizmoGrip(position, rotation);

        gizmoGripInstance.transform.localScale = Vector3.one * BasisCameraDetachedMarkers.GripSize(knobSize);

        if (!gizmoGripLayered && gizmoGripInstance.transform.childCount > 0)
        {
            int overlayUi = BasisCameraCaptureLayers.Marker;
            if (overlayUi >= 0) BasisCameraCaptureLayers.SetLayerRecursively(gizmoGripInstance, overlayUi);
            gizmoGripLayered = true;
        }

        if (!gizmoGripGrabbed) gizmoGripInstance.transform.SetPositionAndRotation(position, rotation);
        if (gizmoGripInstance.TryGetComponent(out BoxCollider knobBox))
        {
            knobBox.enabled = gizmoGripGrabbed || (!markerInTheWay && !OverOnPropPanel(knobBox));
        }
    }
    private void SpawnGizmoGrip(Vector3 position, Quaternion rotation)
    {
        gizmoGripInstance = new GameObject("FollowCameraGizmoGrip");
        gizmoGripInstance.transform.SetPositionAndRotation(position, rotation);
        gizmoGripLayered = false;

        int overlayUi = BasisCameraCaptureLayers.Marker;
        if (overlayUi >= 0) gizmoGripInstance.layer = overlayUi;

        RegisterSpawnedObject(gizmoGripInstance);
        gizmoGripInstance.AddComponent<BoxCollider>();

        gizmoGripPickup = CreateGripPickup(gizmoGripInstance);
        gizmoGripPickup.OnInteractStartEvent.AddListener(_ => gizmoGripGrabbed = true);
        gizmoGripPickup.OnInteractStartEvent.AddListener(_ => LeaveStanding());
        gizmoGripPickup.OnInteractEndEvent.AddListener(_ => gizmoGripGrabbed = false);
    }
    private void DespawnGizmoGrip()
    {
        gizmoGripGrabbed = false;
        gizmoGripPickup = null;
        gizmoGripLayered = false;
        if (gizmoGripInstance == null) return;

        ForgetSpawnedObject(gizmoGripInstance);
        Destroy(gizmoGripInstance);
        gizmoGripInstance = null;
    }
    private void HideDetachedGizmo()
    {
        DespawnGizmoGrip();
        wireframeMarker.Hide();
    }
    private void DestroyDetachedGizmo()
    {
        DespawnGizmoGrip();
        wireframeMarker.Destroy();
    }
#if UNITY_INCLUDE_TESTS
    public void GetNetworkedMarkerPoseForTest(out Vector3 position, out Quaternion rotation) => GetNetworkedMarkerPose(out position, out rotation);
#endif
}
