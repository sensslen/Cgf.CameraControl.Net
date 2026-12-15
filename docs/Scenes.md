# Scenes

A scene stores a framing for several cameras under one name. Recalling it drives every stored
camera to its framing, except a camera that is on program.

## Supported cameras

Only `viscaoverip` cameras can store and recall framings. A scene stores up to three parts per
camera:

| Part | VISCA reads it with | and recalls it with |
| --- | --- | --- |
| Pan/tilt | `8x 09 06 12 FF` | `8x 01 06 02 …` absolute move at the camera's `panTiltSpeedPercent` |
| Zoom | `8x 09 04 47 FF` | `8x 01 04 47 …` direct zoom |
| Focus | `8x 09 04 48 FF` | `8x 01 04 38 03 FF` manual focus, then `8x 01 04 48 …` direct focus |

Cameras differ in which of these they answer. The editor asks each camera when you open a scene and offers
the parts that camera answered, plus any part the edited or starting scene already stores for it.
A camera that answers none is listed with the reason and cannot be included.

## Creating and editing scenes

In [Desk overview](../README.md#editing-the-configuration), choose **New scene** or select a scene.
The **Scenes** menu also opens the editor. Give the scene a unique name. **Start from** copies
another scene's cameras, parts and framings.

![Scene editor with framing controls and per-camera capture settings](images/scene-frame.png)

Choose a camera and drag the pan/tilt pad or the zoom and focus sliders. Dragging outside the
control keeps the camera moving. Release the mouse button to stop.

With the keyboard, Tab to a control and hold an arrow key to move at full speed. Release the
key or move focus away to stop. Selecting another camera stops the previous one.
**Go to stored framing** moves the camera to its saved position.

Moving a control selects that part for capture. To capture a camera already in position, check
**Include** and choose the parts. A check mark in the list shows which cameras will contribute.
Storing focus switches the camera to manual focus on recall.

**Apply scene** updates the draft. **Cancel** or **Escape** leaves the draft untouched.
Neither action moves the cameras back.

| Part | Value when you apply |
| --- | --- |
| Moved or not previously stored | Read from the camera |
| Already stored and untouched | Kept from the existing or starting scene |
| Camera missing or offline | Kept as stored, even if no camera answered |

If a camera fails to report a requested part, the editor names it and keeps the scene open.
Renaming a scene updates its recall functions. **Delete scene…** lists the functions that
will lose their target and asks for confirmation. Those functions stay in the configuration.

Use **Save** in the [configuration editor](../README.md#editing-the-configuration) to write all changes.

## Recalling

In **Desk overview**, choose **Assign to…** beside a scene and pick an interface.
This opens **Functions** and creates a [`scene` function](Configuration/Interfaces.md#functions)
unless one already recalls that scene. Bind it to a keyboard key there or to a gamepad face
button under **Controls**. For example, this binds F5 to the sermon scene.

```json
"functions": { "sermon": { "type": "scene", "name": "sermon" } },
"keys":      { "function": { "F5": "sermon" } }
```

The keyboard panel and the gamepad legend show the function's name like any other function. A
press looks the scene up by name, ignoring case and surrounding spaces, and logs a missing scene.

Every stored camera moves except one that any interface has on program. Each camera moves its
parts one after another: pan/tilt, then zoom, then focus. Moving a stick or key for an axis
cancels that axis's part if it has not started yet. A recall does not resume after a camera
reconnects.

## In the file

```json
"scenes": [
  {
    "name": "sermon",
    "cameras": {
      "1": { "pan": -500, "tilt": 120, "zoom": 4096 },
      "2": { "focus": 512 }
    }
  }
]
```

| Key | Means |
| --- | --- |
| `name` | unique, ignoring case and surrounding spaces |
| `cameras` | camera `instance` to the parts stored for it |
| `pan`, `tilt` | stored together, in the camera's signed position units |
| `zoom`, `focus` | the camera's position units |

A scene with an unknown property, a camera storing nothing, `pan` without `tilt`, or a name another
scene already has is logged and can be neither recalled nor edited. The next save removes it.
