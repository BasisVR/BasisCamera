# Basis Handheld Camera

The player-held camera for Basis: viewfinder and photo capture (PNG/EXR/360), per-camera post-processing, live video output (Spout on Windows, Syphon on macOS, v4l2loopback on Linux), and the main-menu camera settings panel.

Part of the Basis Labs preset. Add it to a Basis project with the [Basis Package Manager](https://github.com/BasisVR/BasisPackageManager):

```
basispm add-git BasisVR/BasisCamera
```

## Adding to the camera from another package

Reference the `BasisCamera` assembly and register what you want to add when the game starts. Cameras that are already open pick it up on their next frame, and everything can be removed again by name.

| To add | Write a | Register with |
| --- | --- | --- |
| Behaviour with its own state and saved settings, one instance per camera | `CameraExtension` | `CameraExtensions.Add` |
| A capture mode next to Photo, Video and GIF | `CaptureMode` | `CaptureModes.AddMode` |
| A button beside the modes | `CaptureFeature` | `CaptureModes.Photo.AddFeature`, or `AddFeature` on any other mode |
| A button on the left with a drawer of sliders and buttons | `CameraDrawerPage` | `CameraDrawers.Add` |
| An effect on the picture, with a row, a default and saving | what applies its value | `CameraEffects.AddSlider`, `AddChoice` or `AddSwitch` |
| A look, which is values for several effects at once | `CameraLook` | `CameraLooks.Add` |
| A section or a tab in the camera settings panel | `CameraPanelSection` | `CameraPanelSections.Add` |

```csharp
public static class MyCameraAddOn
{
    [RuntimeInitializeOnLoadMethod]
    private static void Register()
    {
        CameraExtensions.Add("com.example.myaddon", () => new MyExtension());
        CaptureModes.Photo.AddFeature(new MyButton());
    }
}
```

- Modes, buttons, drawers and sections are shared by every camera. Keep state on a `CameraExtension` and read it back with `camera.GetExtension<MyExtension>()`.
- Button text and icons come from `FocusableButtonState`. Set `name` and `sprite` to use your own words and picture.
- An effect shows up on the Effects drawer and in the settings panel. Its `apply` is called when the value changes, and when a camera opens with a value that is not the default. A `CameraLook` sets effects by id: those of other packages and the camera's own, whose ids are in `BasisCameraEffectSliders`.
- The Effects, Colour and Layers drawers are added the same way, so they make a good example. `AddWideButton` is there for choices that have names. `CameraDrawers.Remove("Colour")` takes one off, and adding a page with the same name replaces it.
- `CameraExtension.Screen` offers `ShowMessage` for a line at the top of the screen, `AddOverlay` for guides over the picture that never reach the photo, and `AddControlArea` for parts of it that can be pressed.
- An add-on that throws is logged and taken off, and the camera carries on.

The Interval Photos sample uses all of these except the overlay.

License: see `LICENSE`.
