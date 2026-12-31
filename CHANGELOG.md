# Changelog

## [0.0.13] - 2026-12-31

- The box that shows time, format and free disk space while recording has its glass frame and round corners again.

## [0.0.12] - 2026-12-31

- Videos can be recorded in HEVC and AV1 where the graphics card has an encoder for it. Auto picks the best one it is fast enough for.
- Quality has six named levels and keeps the same quality in every picture instead of a fixed bit rate.
- New Video drawer on the camera: resolution, frame rate, quality and format.
- Advanced Settings on the Recording page: codec, rate control, encoder preset, keyframes and frame timing.
- While recording, the camera shows the time, what is recorded and the free disk space, and says when frames are lost.
- A quality you had chosen yourself keeps recording as before until you pick a new level.
- Needs the current Basis developer branch.

## [0.0.11] - 2026-12-31

- Focal length in millimetres next to Field of View, for people who think in lenses.
- New Physical Camera switch: choose the film format, set focus breathing, and see motion blur as a shutter angle.
- Depth of field uses a real lens blur, with the shape and size that focal length and aperture give.
- A slider on the camera can be connected to a thumbstick: middle click or thumbstick click on it, then Connect to Joystick. The same way removes the connection.
- The camera can be held with both hands while it flies. In VR the photo is taken when the trigger is released in flight, so tilting takes no photo.
- Recordings hold an even frame rate and the sound stays in step with the picture.
- Needs the current Basis developer branch.

## [0.0.10] - 2026-12-30

- Presets have their own button at the top of the bar on the left. Save New asks for a name.
- One of your own presets can be removed with a middle click or a thumbstick click, after a question.
- New keep-out zone on the Limits page: a capsule or a sphere around the followed person that the camera stays out of. Off by default.
- New Follow Play Space switch, on by default: the camera comes along when you move with the thumbstick.
- Your own camera puck can be held with both hands.
- The separate Look choice is gone from the Effects page, the looks are among the presets.
- Needs the current Basis developer branch.

## [0.0.8] - 2026-12-30

- Camera presets can be shared with other players.
- More of the camera's settings are kept when it is closed and opened again.
- Depth of field is off by default. Turned on by hand, it starts in the mode that follows the person you press.
- New sliders for flying: glide, turn smoothing, turn speed and fast speed.
- When nobody else is there, the camera follows you.
- The smoothing of the camera behaves the same at every frame rate.

## [0.0.9] - 2026-12-30

- A camera saved while it waited for somebody to follow comes back out and follows, instead of coming back in the hand.
- A mode or preset chosen while the camera waits stays when the last person leaves.

## [0.0.7] - 2026-12-29

- Group mode can look at whoever is talking.
- Focus can follow a person, and pressing an avatar focuses on the avatar itself.
- Photos can be ray traced with more rays than the live view.
- A shared camera can be held with both hands.
- Steadier follow modes, panning per direction and even frame rates for video.
- The camera's shaders are loaded through Addressables.
- Needs the current Basis developer branch.

## [0.0.6] - 2026-12-29

- New picture effects and looks, reworked follow modes and settings panel, more capture options and general updates.

## [0.0.5] - 2026-12-28

- A shared camera can be grabbed by other players at any time, also while it is in your hand or has no puck out. It returns to your hand when they let go, and your own grip always wins.
- Puck sharing moved to the Handling section of the camera settings, where it is always shown.

## [0.0.4] - 2026-12-27

- Update com.basis.camera
