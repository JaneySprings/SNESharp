# Backgrounds

A background is one large picture: a sky, mountains, a title screen.

```xml
<SnesBackground Include="assets/mountains.png" />
```

```csharp
using Snes;

static class Program {
    static ushort camera;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        // The colour is the sky. You see it where the picture is empty.
        Screen.Start(Layers.Bg2, Color.Rgb(12, 18, 27));
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
    }

    static void Update() {
        camera++;
        Bg.Scroll(Layer.Bg2, camera);
    }
}
```

- `Load` puts the picture on a layer. Call it in `Start`. It stays there until you load another one. You [do not have to unload it](tiles.md#do-i-need-to-unload-tiles).
- `Scroll` moves it. After the right edge, the picture starts again from the left.

## Options

| Option | What it does | Values | If you leave it out |
|---|---|---|---|
| `Include` | The PNG file | | |
| `Colors` | Colours in each small square of the picture. Depends on the video mode | `4`, `16`, `256` | `16` |
| `Palette` | The place for its colours | `0` to `7` | `1` |
| `Priority` | `true`: the picture can be in front of sprites | `true`, `false` | `false` |
| `Name` | The name in C# | | Made from the file name |

## Size

The screen has 256x224 pixels. The picture can have up to 512x512. Width and height must be multiples of 8.

| You want | Good size |
|---|---|
| A picture that does not move | 256x224 |
| A picture that moves left and right without a visible end | 256x256 or 512x256. Left and right edge must fit together |
| A picture that moves up and down | 256x512 |

Two pictures at the same time can have up to 512x256 or 256x512 each. 512x512 works only on BG1, and only if BG2 is empty.

## Two pictures

Most games use two pictures, one behind the other. Give each its own `Palette`, or they use the same place for their colours:

```xml
<SnesBackground Include="assets/mountains.png" Palette="1" />
<SnesBackground Include="assets/forest.png" Palette="2" />
```

```csharp
Screen.Start(Layers.Bg1 | Layers.Bg2 | Layers.Bg3, Color.Rgb(12, 18, 27));
Backgrounds.Load(Layer.Bg1, Assets.Forest);     // in front
Backgrounds.Load(Layer.Bg2, Assets.Mountains);  // behind
```

BG3 is the layer for text.

Let the picture behind move slower. It looks far away:

```csharp
Bg.Scroll(Layer.Bg1, camera);
Bg.Scroll(Layer.Bg2, camera / 4);
```

## In front or behind

A sprite can be in front of a picture or behind it. Two things decide: `Priority` of the picture in the project file, and `priority` of the sprite in `Draw`.

| `hero.Draw(x, y, priority: …)` | Normal picture | Picture with `Priority="true"` |
|---|---|---|
| `3` | Hero in front | Hero in front |
| `2` (normal) | Hero in front | Hero **behind** |
| `1` or `0` | Hero behind | Hero behind |

Example: the hero walks behind the trees, but in front of the mountains.

```xml
<SnesBackground Include="assets/mountains.png" Palette="1" />
<SnesBackground Include="assets/forest.png" Palette="2" Priority="true" />
```

```csharp
hero.Draw(x, y, priority: 2);   // behind the trees
hero.Draw(x, y, priority: 3);   // in front of the trees
```

Use `Priority="true"` for the picture on BG1. On BG2 it has one more effect: the picture is then also in front of a normal picture or map on BG1.

Text is always in front. [`03-Backgrounds`](../Examples/03-Backgrounds/Program.cs) is a complete example.

## Colours

The console does not count the colours of the whole picture. It cuts the picture into squares of 8x8 pixels and looks at each one:

- With `Colors="16"`, each square can have 15 colours.
- The whole picture can have more. The build then uses several palettes, one after the other.

The build tells you how many:

```
Background Forest: 419 tiles, 16 colours, 18 KB of VRAM
```

16 colours are one palette, 32 colours are two. If a picture with `Palette="1"` needs two palettes, it uses 1 and 2. So the next picture starts at `Palette="3"`.

### Which `Colors` value?

The video mode decides how many layers there are, and how many colours they have:

| Mode | Layers | Good for |
|---|---|---|
| 1 | BG1 and BG2 with `16`, BG3 with `4` | Almost all games. `Screen.Start` uses it |
| 0 | Four layers with `4` | Many layers with few colours |
| 3 | BG1 with `256`, BG2 with `16` | Title screens |

So leave `Colors` at `16`, until you use another mode. [`04-VideoModes`](../Examples/04-VideoModes/Program.cs) shows all three.

A picture with 256 colours:

```xml
<SnesBackground Include="assets/title.png" Colors="256" />
```

```csharp
Video.SetMode(BgMode.Mode3);
Video.Show(Layers.Bg1 | Layers.Bg2);
Backgrounds.Load(Layer.Bg1, Assets.Title);      // first the picture,
Text.Start(Layer.Bg2, colors16: true);          // then the text, because both set colours
```

Here `Palette` does nothing: the picture uses the whole colour memory for backgrounds and sprites.

## Keep pictures small

The build saves each 8x8 square only once. A square that appears again costs nothing, also if it is mirrored. So repeat things: the same tree, the same cloud.

| `Colors` | Different squares that fit with `Backgrounds.Load` |
|---|---|
| `16` | 512 for each picture |
| `256` | 512 |

A full screen has 896 squares, so a photo does not fit. For 16 colours, a warning tells you if there are too many. **For 256 colours there is no warning**: look at the number of tiles that the build shows.

If you need another order in video memory, choose the places yourself with `Backgrounds.LoadAt`.
