# Litematica

A projection (blueprint) mod for *A Dance of Fire and Ice* (ADOFAI).

## Features

- **Backpack** — save any selection of tiles (with their events and tile-attached
  decorations) into a reusable projection.
  - Select tiles, then hold **Alt + Right-Click** for ~1s to capture them.
  - A new **Backpack** tab in the level-settings inspector lets you browse, rename,
    delete, and paste saved projections as scrollable cards with live thumbnails.
  - **Paste** arms the projection and shows a live **hologram preview** — the future
    path and translucent tiles render in the world over whichever tile your cursor
    hovers. Click any tile to insert it *after* that tile; the hologram matches the
    exact result. Press Esc to cancel. The whole insertion is a single undoable step.
  - Every blueprint is stored next to its level at `.litematica/<level>.backpack.json`.

## Supported Loaders

UnityModManager, MelonLoader, BepInEx

## Supported Game Version

≥ 3.1.0

## Build

Requires the game path in `.env` (see `.env.example`):

```cmd
dotnet build -c Release
```

Deploy + launch with a specific loader:

```cmd
dotnet build -c Release -p:Loader=UMM
```

Package `out/` into `dist/`:

```cmd
scripts\pack.cmd
```
