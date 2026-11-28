# YOLO Image Annotator.NET user manual

Desktop image annotator for YOLO object detection (boxes) and segmentation (polygons).

## Getting started

1. **Open files** — pick one or more images (jpg, png, bmp).
2. **Open folder** — add every image in a single folder (no subfolders).
3. Pick an image from the list on the left. The status bar shows `current / total`.

The **toolbar** under the menu uses **icons**; hover an icon for its action and **keyboard shortcut** (where one exists).

## Classes (labels)

**Select a class** for new shapes: use the **class dropdown** on the toolbar (or the list on the right).

**Add a class:** click the **+** icon on the toolbar (tooltip: Add class). A new id and name (`class0`, `class1`, …) are created and selected.

**Rename a class:** select it, edit **Class name** on the right, click **Apply name**.

**Delete a class:** select it, click **Delete class**. Blocked with a message if any annotation still uses that class; otherwise a **Yes/No** confirmation runs before removal.

**Save classes:** menu **Classes → Save classes…** — any file name ending in `.annotator-classes.json`.

**Load classes:** **Classes → Load classes…** — the app validates the file, then asks **Replace** (all classes) or **Merge** (same ids updated, new ids added). Replace is blocked if any annotation still uses a class id that would disappear.

## Annotation tools

| Tool | Shortcut | Action |
|------|----------|--------|
| Select | V | Click to select; drag body to move; drag corner handles to resize a box or move polygon vertices |
| Box | B | Drag a rectangle |
| Polygon | P | Preview next edge with a dashed line; click vertices; when the pointer is near the first point it highlights amber—click to close, **double-click**, or press **Enter**; **Esc** cancels |

**Right-click** a box or polygon (any tool) to change its class; the menu shows a check on the annotation’s current class. Choosing a class also updates the toolbar class for new shapes. After drawing a box or closing a polygon, the same class menu opens automatically (last-selected class checked).

**Delete ann.** (**Delete** key) asks **Yes/No** to remove the selected annotation; if none is selected, an error message is shown.

## Project files

**Save project** / **Load project** — any name with extension **`.annotator.json`**.

On load, the app validates JSON, version, classes, and annotations. Invalid files are rejected with an error list; your current session is kept.

Warnings (e.g. missing image files on disk) may be shown but loading still succeeds.

## YOLO export and import

**Export YOLO** creates `detect/` and `segment/` folders with standard `data.yaml`, `images/train`, and `labels/train` (all project images; `val` in `data.yaml` points at the same train folder).

**Import YOLO** reads a `data.yaml` and label files into the project.

## Keyboard shortcuts

- **Ctrl+S** — Save project
- **← / →** — Previous / next image
- **V / B / P** — Select / Box / Polygon
- **Delete** — Delete selected annotation
- **Mouse wheel** — Zoom in or out at the pointer (0.25×–32×; 1× fits the window)
- **Ctrl++ / Ctrl+-** — Zoom in or out (toward the selection when one is selected)
- **Ctrl+0** — Reset zoom to fit the window (1×)
- **Zoom slider** — Right side of the status bar; same 0.25×–32× range
- **Scroll bars** — Pan when the image is larger than the view
- **Middle-button drag** — Pan the image while zoomed

## Help

**Help → User manual** opens this document inside the app.
