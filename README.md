# Noonloaf

Where the sun lands in your room, and where the cat will be.

Set up a room (size, windows, which way it faces, the city, the furniture) and Noonloaf works out where the sun falls on the floor at any minute of any day of the year. A cat naps in the warmest patch it can reach, so the forecast is easy to read.

New project, started on 26 December 2026 for UNO TANK. Built with [Uno Platform](https://platform.uno): one project for the browser (WebAssembly) and the desktop.

## Run it

You need the .NET 10 SDK. For the browser, also install the `wasm-tools` workload.

```
cd src/Noonloaf
dotnet run -f net10.0-desktop
```

Browser build, as static files:

```
dotnet publish -f net10.0-browserwasm -c Release -o publish -p:WasmShellWebAppBasePath=./
```

Then serve `publish/wwwroot` with any static web server.

Tests:

```
cd tests/Noonloaf.Core.Tests
dotnet test
```

## Where things are

| Folder | What it does |
|---|---|
| `src/Noonloaf.Core` | Sun position, light through windows, the cat's day, plant advice, room links. No UI. |
| `src/Noonloaf/Drawing` | The room, the light and the cat, drawn with SkiaSharp. |
| `src/Noonloaf/Views` | `RoomCanvas` (an `SKCanvasElement` you can drag things in) and the charts. |
| `src/Noonloaf/ViewModels` | Room state, undo, time, and the year of light. |
| `src/Noonloaf/MainPage.xaml` | The page, for wide and narrow screens. |
| `tests/Noonloaf.Core.Tests` | Tests, including 591 sun positions from NASA JPL Horizons. |

## What it assumes

A clear sky, a flat horizon apart from the skyline you set, and no curtains. The largest difference from JPL Horizons in the test data is 0.014° in altitude.

## Built with

Claude Code (Claude Opus 5.6), connected to the Uno Platform docs MCP. There is no AI and no network call inside the app.

## Licences

Code: MIT (see `LICENSE`). Fonts: Gabarito and Figtree, SIL Open Font License 1.1 (see `licenses`).
