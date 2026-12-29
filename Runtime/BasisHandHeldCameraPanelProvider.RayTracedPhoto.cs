using Basis.Scripts.Rendering;
using UnityEngine;

namespace Basis.BasisUI.HandHeldCamera
{
    /// <summary>Ray Traced Photo Quality, there only while something in the photo is ray traced.</summary>
    public partial class BasisHandHeldCameraPanelProvider
    {
        private PanelDropdown _rayTracedPhotoDropdown;
        private float _nextRayTracedPhotoLook;

        private void BuildRayTracedPhotoRow(RectTransform content)
        {
            _rayTracedPhotoDropdown = BuildKeyedRow(content, "camera.rayTracedPhoto", BasisHandHeldCamera.RayTracedPhotoKeys);
            _rayTracedPhotoDropdown.SetResetDefault(BasisHandHeldCamera.RayTracedPhotoKeys[(int)BasisRayTracedPhotoQuality.Good - 1]);
            _rayTracedPhotoDropdown.OnValueChanged = _ => _activeCamera?.SetRayTracedPhotoQuality(BasisRayTracedPhoto.Sanitize(_rayTracedPhotoDropdown.Index + 1));
        }

        private void SeedRayTracedPhotoRow()
        {
            _rayTracedPhotoDropdown?.SetValueWithoutNotify(BasisHandHeldCamera.RayTracedPhotoKeys[(int)_activeCamera.RayTracedPhotoQuality - 1]);
            ShowRayTracedPhotoRow();
        }

        /// <summary>The graphics settings can change it while the panel is open.</summary>
        private void SyncRayTracedPhotoRow()
        {
            if (Time.unscaledTime >= _nextRayTracedPhotoLook)
            {
                ShowRayTracedPhotoRow();
            }
        }

        private void ShowRayTracedPhotoRow()
        {
            if (_rayTracedPhotoDropdown == null || _activeCamera == null)
            {
                return;
            }
            _nextRayTracedPhotoLook = Time.unscaledTime + 0.5f;
            bool shown = _activeCamera.PhotoIsRayTraced;
            if (_rayTracedPhotoDropdown.gameObject.activeSelf == shown)
            {
                return;
            }
            _rayTracedPhotoDropdown.gameObject.SetActive(shown);
            RefreshSearch();
            ForceLayoutRebuild(_actionGroup);
        }
    }
}
