# Noonloaf: code snippets for Step 1

Noonloaf is a new Uno Platform app started on December 26, 2026. You describe a room (its size, which way it faces, its windows, its city), and the app works out where the sun will land on the floor at any minute of any day, and where the cat will be asleep.

## 1. The project uses Uno.Sdk (src/Noonloaf/Noonloaf.csproj)

One project, two targets: WebAssembly and desktop.

```xml
<Project Sdk="Uno.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net10.0-browserwasm;net10.0-desktop</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <UnoSingleProject>true</UnoSingleProject>
    <!-- Skia: SKCanvasElement for the room. Mvvm: CommunityToolkit.Mvvm for the view model. -->
    <UnoFeatures>
      Skia;
      Mvvm;
    </UnoFeatures>
  </PropertyGroup>
</Project>
```

`global.json` pins the version: `"msbuild-sdks": { "Uno.Sdk": "7.0.22" }`

## 2. The page is WinUI XAML with x:Bind (src/Noonloaf/MainPage.xaml)

The room canvas is a XAML element. The clock, the cat's plan and the sun report are bound to the same view model.

```xml
<Grid x:Name="StageHands" Background="Transparent">
  <v:RoomCanvas x:Name="Stage" AutomationProperties.AutomationId="RoomCanvas"
                AutomationProperties.Name="The room. Left and right arrows change the time, up and down change the date, space plays the day." />
  <StackPanel x:Name="Header" Margin="16,12,16,0" VerticalAlignment="Top" HorizontalAlignment="Left" IsHitTestVisible="False" Spacing="2" MaxWidth="620">
    <TextBlock x:Name="ClockText" Text="{x:Bind Vm.Clock, Mode=OneWay}" FontFamily="{StaticResource DisplayFont}" FontSize="32"
               Foreground="{x:Bind SkyInk, Mode=OneWay}" />
    <TextBlock x:Name="CatText" Text="{x:Bind Vm.CatLine, Mode=OneWay}" FontFamily="{StaticResource StrongFont}" FontSize="16"
               TextWrapping="Wrap" AutomationProperties.LiveSetting="Polite" />
  </StackPanel>
</Grid>
```

## 3. The room is drawn on Uno's SKCanvasElement (src/Noonloaf/Views/RoomCanvas.cs)

Still parts are recorded once as Skia pictures. Only the cat is redrawn every frame, so the browser stays quick.

```csharp
public sealed partial class RoomCanvas : SKCanvasElement
{
    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        // ...
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, w, h));
        canvas.DrawPicture(_behind);   // sky, floor, far walls, furniture behind the cat
        DrawCat(canvas, painter);
        canvas.DrawPicture(_front);    // light shafts, near furniture, near walls
        canvas.Restore();
    }
}
```

## 4. Light through a real window has a real wall around it (src/Noonloaf.Core/Light.cs)

The inner face of the wall cuts the beam, and rooftops across the street hide a low sun.

```csharp
public static (double U0, double Z0, double U1, double Z1)? ClearOpening(Room room, RoomWindow window, SunPosition sun)
{
    if (sun.AltitudeDeg <= 0 || sun.AltitudeDeg < window.SkylineDeg) return null;
    var s = room.ToSun(sun);
    var facing = Vec3.Dot(s, Room.Outward(window.Wall));
    if (facing < 0.01) return null;

    // Walking from the outer face to the inner one, light drifts sideways by -s.along/facing and down by s.Z/facing.
    var along = AlongWall(window.Wall, s);
    var du = -along / facing * Room.WallThickness;
    var dz = -s.Z / facing * Room.WallThickness;
    // ...
}
```

The sun position code was compared with 591 positions from NASA JPL Horizons. The largest difference was 0.014 degrees.

## Tools

Claude Code (Claude Opus 5.6) with the Uno Platform docs MCP server.
