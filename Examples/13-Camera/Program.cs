// A large world with three levels: 7 screens to the right, 3 down, and 8 to the right.
//
// Everything has a position in the world. The camera has one, too: the upper left corner of the screen.
//
//   Map      map.ScrollTo(camera.X, camera.Y)
//   Sprites  position on the screen = position in the world - camera
//   Text     has a layer of its own that does not scroll
//
// World.cs has the map and the levels. Camera.cs follows the hero, and slides from one level to the next.
//
// D-pad: walk.  A: linear or following camera.

using Snes;

namespace CameraDemo;

static class Program {
    public static Body Hero;
    static SpriteTiles heroTiles;

    static void Main() => Game.Run(Start, Update);

    static void Start() {
        Screen.Start(Layers.Bg1 | Layers.Bg3 | Layers.Sprites, Color.Rgb(8, 18, 8));
        heroTiles.Load(Assets.Hero);
        Hero.Place(60, 104, width: 16, height: 16);
        World.Load();
        World.Map.Show(Camera.View.X, Camera.View.Y); // draws the whole screen, which only works while it is off
        DrawKind();
    }

    static void Update() {
        if (Pad.Pressed(Key.A)) {
            Camera.Kind = Camera.Kind == CameraKind.Linear ? CameraKind.Follow : CameraKind.Linear;
            DrawKind();
        }

        // First the hero, then the camera, and then everything that depends on the camera.
        if (!Camera.Slides) MoveHero();
        Camera.Update();
        World.Map.ScrollTo(Camera.View.X, Camera.View.Y);
        heroTiles.Draw(Hero.X - Camera.View.X, Hero.Y - Camera.View.Y);
    }

    // Both methods stop at walls.
    static void MoveHero() {
        const short Speed = 3;
        World.Map.MoveX(ref Hero, Pad.Horizontal() * Speed);
        World.Map.MoveY(ref Hero, Pad.Vertical() * Speed);
    }

    static void DrawKind() => Text.Draw(2, 2, Camera.Kind == CameraKind.Linear ? "A: LINEAR CAMERA   " : "A: FOLLOWING CAMERA");
}
