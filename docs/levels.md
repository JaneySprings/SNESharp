# Large levels

Levels in Mario or Mega Man are much larger than the screen. This page shows how to make one. The complete example is [`13-Camera`](../Examples/13-Camera/Program.cs).

## One map for the whole world

The example has three levels. Each digit is one screen:

```
1111111 2            1  a long way to the right
        2            2  a way down
        2 33333333   3  another long way to the right
```

All three are in **one** `Tilemap`. Make the map as large as the whole drawing: 16 screens wide and 3 screens high. The empty places stay empty.

One screen has 16x14 tiles, so the map needs 16 x 16 = 256 columns and 3 x 14 = 42 rows:

```csharp
const ushort Columns = 256;
const byte Rows = 42;
static byte[] cells = new byte[Columns * Rows];

map.Start(Layer.Bg1, Assets.Tiles, cells, Columns, Rows);
```

The number of columns must be 16, 32, 64, 128, 256 or 512. If you need 200, take 256 and leave the rest empty.

### How much memory is that?

Each tile of the map needs 1 byte of RAM. Empty tiles count too.

| Map | Screens | RAM |
|---|---|---|
| 128 x 14 | 8 x 1 | 1.8 KB |
| 512 x 14 | 32 x 1 | 7 KB |
| 256 x 42 | 16 x 3 | 10.5 KB |
| 512 x 42 | 32 x 3 | 21 KB |
| 512 x 64 | 32 x 4.5 | 32 KB, the largest possible map |

There are about 108 KB for all variables of the game. Other worlds of your game can use the same array, because you play only one at a time.

Is your world larger? Cut it into two scenes, and change the scene at a door or a pipe.

### Where do the tiles come from?

The example builds its walls and plants in code, because that is short. See `Build` in [`World.cs`](../Examples/13-Camera/World.cs).

For a real game, draw the level in a text file. Each letter is one tile:

```
            m b                    /%%%%%%%%%\
         ,;######:.            X   /%%%%%%%%%%%\
       ,;%%%%%%%%%%:. ooo     XX  /%%%%%%%%%%%%%#####
```

[`10-Platformer`](../Examples/10-Platformer/Level.cs) does this: `#` is grass, `%` is soil, `o` is a coin.

## The camera

A camera is only a position: the place in the world that is in the upper left corner of the screen. The engine has no camera. You calculate this position, and give it to the map in every frame:

```csharp
map.ScrollTo(cameraX, cameraY);
```

`ScrollTo` does the rest. Video memory has no space for the whole world, so `ScrollTo` copies only the tiles that come into view.

Sprites have a position in the world too. Subtract the camera to draw them:

```csharp
hero.Draw(heroX - cameraX, heroY - cameraY);
```

Use this order in each frame: first move the hero, then the camera, then draw.

When a scene starts, call `map.Show(cameraX, cameraY)` once. It draws the full screen.

## The camera stays in the level

In level 1, the camera must move only left and right. In level 2, it must move only up and down. And it must never show the empty places of the map.

One rule is enough for all of this: **the camera does not leave the level of the hero.** The example measures levels in screens:

```csharp
Levels[0].Set(x: 0, y: 0, width: 7, height: 1);
Levels[1].Set(x: 7, y: 0, width: 1, height: 3);
Levels[2].Set(x: 8, y: 2, width: 8, height: 1);
```

The camera wants to show the hero in the middle. `Math.Clamp` stops it at the edges of the level:

```csharp
targetX = (short)Math.Clamp(heroX - Video.Width / 2, level.Left, level.Right - Video.Width);
targetY = (short)Math.Clamp(heroY - Video.Height / 2, level.Top, level.Bottom - Video.Height);
```

If the level is as high as the screen, only one value is possible for `targetY`. So the camera moves only left and right, without any extra code.

### From one level to the next

When the hero enters another level, the camera gets new edges. It then slides to its new place, and the game waits. You know this from Mega Man. See `Slide` in [`Camera.cs`](../Examples/13-Camera/Camera.cs).

One thing is important there: move the hero a few pixels into the new level. If not, one small step back starts the slide again.

### Mario or Mega Man?

You choose with the size of the levels:

| Levels | The camera |
|---|---|
| One large level | Follows the hero all the time, like in Mario |
| Many levels with the size of one screen | Stands still, and slides from screen to screen, like in old Mega Man games |
| Both, like in the example | Follows in long parts, and slides between them |

## Two ways to follow

Press A in the example to see the difference:

- **Linear:** the camera moves with the same speed until the hero is in the middle. Simple and exact.
- **Following:** the camera starts slowly, gets faster, and slows down at the end. It looks softer.

The camera must be at least as fast as the hero, also when the hero falls. If not, the hero leaves the screen. Up to 32 pixels per frame are possible.
