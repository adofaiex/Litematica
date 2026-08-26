# Litematica

A projection mod for *A Dance of Fire and Ice* (ADOFAI).

## Features

Work in progress — the mod skeleton is in place (Harmony patch lifecycle,
settings UI, i18n, multi-loader support); gameplay features are being built.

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
