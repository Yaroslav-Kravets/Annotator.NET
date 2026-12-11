# YOLO Image Annotator.NET user manual

Desktop image annotator for YOLO object detection (boxes) and segmentation (polygons).

## Getting started

1. **Open files** — pick one or more images (jpg, png, bmp).
2. **Open folder** — add every image in a single folder (no subfolders).
3. Pick an image from the list on the left. The status bar shows `current / total`.

**Remove image from the list:** **Delete** with the image list focused, or **right-click** an image row and choose **Remove image…**. Both ask **Yes/No** before dropping the image from the project (the file on disk is kept; its annotations are removed from the project).

The **toolbar** under the menu uses **icons**; hover an icon for its action and **keyboard shortcut** (where one exists). Grayed-out icons and menu items are unavailable until their condition is met (for example, nothing to save yet, or no annotation selected).

## Classes (labels)

**Select a class** for new shapes: click it in the **Classes** list on the right. Each class shows a color swatch.

**Edit classes:** click **Edit classes...** under that list, or choose **Classes → Edit classes...**. The dialog can add a class (`class0`, `class1`, … with a default color), rename it, change its color, or remove it. **Remove** is unavailable when only one class remains. Removing a class that any annotation still uses is blocked with a message; otherwise a **Yes/No** confirmation runs. **OK** applies the edits as one undo step. **Cancel** discards them.

**Export classes:** menu **Classes → Export classes…** — any file name ending in `.annotator-classes.json` (available whenever at least one class exists).

**Import classes:** **Classes → Import classes…** — available only while no image has annotations. The app validates the file, then asks **Replace** (replace all existing classes) or **Merge** (update matching ids and add new ids).

## Annotation tools

| Tool | Shortcut | Action |
|------|----------|--------|
| Select | V | Click to select; drag body to move; drag corner handles to resize a box or move polygon vertices (unavailable until an image is loaded) |
| Box | B | Drag a rectangle. The preview is a moving black-and-white dashed line (unavailable until an image is loaded) |
| Polygon | P | Preview the next edge with a moving black-and-white dashed line; click vertices; a polygon needs at least 3 points. When the pointer is near the first point it highlights amber—click to close, **double-click**, or press **Enter**. A double-click does not close the polygon before the third point; **Backspace** removes the last point; **Esc** cancels the whole polygon (unavailable until an image is loaded) |

While a polygon is unfinished, the top menu and the whole toolbar are unavailable until it is finished with **Enter** or cancelled with **Esc**. **Edit classes...** is unavailable for the same reason.

**Right-click** a box or polygon (any tool) to change its class; each entry shows the class color and a check on the annotation’s current class. Choosing a class also selects it in the list on the right for new shapes. After drawing a box or closing a polygon, the same class menu opens automatically (last-selected class checked).

**Delete ann.** (**Delete** key) asks **Yes/No** to remove the selected annotation. The toolbar icon and shortcut are unavailable when no annotation is selected on the current image.

## Project files

**Save project** / **Save project as…** / **Load project** — any name with extension **`.annotator.json`**. **Save project** is unavailable until something in the project has changed since the last successful save or load; **Save project as…** (**Ctrl+Shift+S**) always prompts for a new file path, even when the project has no unsaved changes.

On load, the app validates JSON, version, classes, and annotations. Invalid files are rejected with an error list; your current session is kept.

Warnings (e.g. missing image files on disk) may be shown but loading still succeeds.

## YOLO export and import

**Export YOLO** creates `detect/` and `segment/` folders with standard `data.yaml`, `images/train`, and `labels/train` (all project images; `val` in `data.yaml` points at the same train folder). Choose a new or empty folder — export will not overwrite an existing `detect/` or `segment/` folder. Unavailable until at least one image is in the project (a saved or loaded project with images can still be exported without further edits).

**Import YOLO** reads a `data.yaml` and label files into the project.

## Undo and redo

**Edit → Undo** (**Ctrl+Z**) and **Edit → Redo** (**Ctrl+Y**, or **Ctrl+Shift+Z**) step through project changes: loading and removing images, and annotation changes (create, delete, move, resize, and class). **Edit classes...** is one step on the same stack. The toolbar icons sit next to Load project and stay disabled when there is nothing to undo or redo. Zoom, pan, and the current tool are not recorded. Loading a project starts a fresh history. Importing a YOLO dataset is one undo step: Undo brings back the previous images, annotations, and project file. Saving marks the current step clean, so undoing back to that step disables Save until you edit again. Typing a class name in **Edit classes...** uses the text box undo and does not use these shortcuts until you press **OK**.

## Keyboard shortcuts

- **Ctrl+Z** — Undo
- **Ctrl+Y** / **Ctrl+Shift+Z** — Redo
- **Ctrl+S** — Save project
- **Ctrl+Shift+S** — Save project as…
- **← / →** — Previous / next image (unavailable with fewer than two images)
- **V / B / P** — Select / Box / Polygon
- **Delete** — With the image list focused, remove the selected image from the project; otherwise delete the selected annotation on the canvas
- **Mouse wheel** — Zoom in or out at the pointer (0.25×–32×; 1× fits the window)
- **Ctrl++ / Ctrl+-** — Zoom in or out (toward the selection when one is selected)
- **Ctrl+0** — Reset zoom to fit the window (1×)
- **Zoom slider** — Right side of the status bar; same 0.25×–32× range
- **Scroll bars** — Pan when the image is larger than the view
- **Middle-button drag** — Pan the image while zoomed

## Help

**Help → User manual** opens this document inside the app.
