# Noonloaf

**Where the sun lands in your room, and where the cat will be.**

You can visit a flat in July, love the light, move in, and find out in December that the sun never clears the building across the street. Noonloaf shows you both days before you sign.

Set up a room: its size, its windows, which way the building faces, the city, and the furniture. Noonloaf calculates the real position of the sun and casts it through each window onto the floor, minute by minute, for any day of the year. A ginger cat always naps in the warmest patch it can reach. If you know where the cat is, you know where the sun is.

## What you can do

- **Drag the sun.** The light, the shadows and the cat follow.
- **Read the nap forecast.** Every stretch of sun today, how long it lasts, and what it lands on.
- **See the whole year.** One chart holds every hour of every week, January to December. Tap an hour to go there.
- **Ask who gets the sun.** In the opening room, the basil by the desk gets none. One button finds it the sunniest free spot, where it averages 6.4 hours a day over the year.
- **Start from a room like yours.** Four rooms to begin with, including a south-facing one on a narrow street: more than eight hours of sun on the floor in July, none in December.
- **Edit windows.** Width, height, sill, and how tall the buildings across the street are.
- **Send the room as a link.** The whole room is in the link. Nothing is uploaded and there is no account.

It works with a mouse, a finger or the keyboard, on a phone or a wide screen, and it runs offline once loaded.

## How it uses Uno Platform

- One Uno Platform single project, targeting WebAssembly and desktop, on Uno.Sdk 7.0.22 and .NET 10, with the Skia renderer.
- The room is an `SKCanvasElement` that draws with SkiaSharp inside the XAML tree, so it resizes, takes focus and receives pointers like any other control.
- The panel is ordinary WinUI XAML: `x:Bind`, `AdaptiveTrigger` for phone and wide layouts, restyled sliders over live charts, and the Fluent theme with its own accent colour.
- CommunityToolkit.Mvvm (`UnoFeatures: Mvvm`) for the view model.
- The coding agent used the Uno Platform docs MCP to look things up while building: the Skia canvas element, package versions and publishing for the web.

## How accurate it is

The sun's position was compared with NASA JPL Horizons at 591 moments. The largest difference in altitude was 0.014°. The light itself is geometry: window, wall thickness, furniture, skyline. The app assumes a clear sky, a flat horizon and no curtains, and it says so.

## AI tools used

- **Claude Code** with the **Claude Opus 5.6** model: wrote the code, the tests, the drawings (they are code too), the app text and this description, working from a brief.
- **Uno Platform docs MCP** (`uno_platform_docs_search`, `uno_platform_docs_fetch` and the agent rules): used by Claude Code while building.
- **Qwen3-TTS** (open model, run on my own computer): the voice in the video.

There is no AI inside the app. Everything it shows is calculated on your device.

## Credits

Fonts: Gabarito and Figtree, both under the SIL Open Font License. Sun positions for testing: NASA JPL Horizons.
