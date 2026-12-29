/// <summary>How long the timer counts, and when the controls on the camera's screen fade and its drawers close.</summary>
public partial class BasisHandHeldCamera
{
    /// <summary>For the next countdown. One that runs keeps the length it began with.</summary>
    public int PhotoCountdownSeconds { get; private set; } = BasisCameraTimes.DefaultCountdown;
    /// <summary>What the countdown that runs began with.</summary>
    public int CountdownLength { get; private set; } = BasisCameraTimes.DefaultCountdown;
    public int ButtonFadeAfter { get; private set; } = BasisCameraTimes.DefaultFadeAfter;
    public int ButtonFadeTo { get; private set; } = BasisCameraTimes.DefaultFadeTo;
    public int DrawerCloseAfter { get; private set; } = BasisCameraTimes.DefaultCloseAfter;

    public void SetPhotoCountdown(int seconds) => PhotoCountdownSeconds = BasisCameraTimes.SanitizeCountdown(seconds);
    public void SetButtonFadeAfter(int seconds) => ButtonFadeAfter = BasisCameraTimes.SanitizeFadeAfter(seconds);
    public void SetButtonFadeTo(int percent) => ButtonFadeTo = BasisCameraTimes.SanitizeFadeTo(percent);
    public void SetDrawerCloseAfter(int seconds) => DrawerCloseAfter = BasisCameraTimes.SanitizeCloseAfter(seconds);
}
