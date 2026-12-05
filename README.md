# YOLO Image Annotator.NET

**Work in progress — not finished yet.**

Desktop image annotator for YOLO training: bounding boxes and segmentation polygons on large image sets.

## Working in a project

All work happens in an open **project** in the app: image paths, class labels, and annotations are kept in memory until you save.

1. Open images (folder or files) and annotate.
2. **Save project** regularly to any `your-name.annotator.json` file so nothing is lost.
3. **Load project** to continue later on the same machine; missing image files are reported as warnings but annotations are kept.
4. Optionally **Export classes** / **Import classes** (`.annotator-classes.json`) to reuse the same label set across projects.
5. **Export YOLO** when the set is ready for training.

If you have unsaved changes, closing the app or loading another project prompts you to save, discard, or cancel.

## Features

- Open a folder or multi-select image files
- **Classes**: color legend on the right; add, rename, recolor, and delete in **Edit classes...**; export/import any `*.annotator-classes.json`
- **Projects**: save/load any `*.annotator.json` with validation on load
- Export / import Ultralytics YOLO datasets
- **Help → User manual** (F1) and [docs/USER_MANUAL.md](docs/USER_MANUAL.md)

## Build and run

```bash
dotnet build
dotnet run --project Annotator.NET
```

## CI and AI guidelines

On pushes to `master`, pull requests, and manual workflow dispatches, GitHub Actions runs `scripts/validate-rules.sh`, then `dotnet build` / `dotnet test` (Release, warnings as errors). See [AGENTS.md](AGENTS.md) and `.cursor/rules/` for assistant conventions.

## Tests

```bash
dotnet test
```

## License

[CC BY-NC-SA 4.0](LICENSE)
