// A complete small game: title, scrolling level, enemies, coins, lives, music.
// D-pad walks, Y runs, B jumps, Start pauses.
//
//   Program.cs   the scenes: title and level
//   Level.cs     tiles, and loading the level
//   Player.cs    the hero
//   Slimes.cs    the enemies
//   Hud.cs       coins and lives

static class Program {
    static void Main() {
        Audio.Start();
        Game.Run(Title.Start, Title.Update);
    }
}

/// <summary>What the title and the level have in common.</summary>
static class Scenery {
    public static void Load(Layers layers) {
        Screen.Start(layers);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        Player.Sheet.Load(Assets.Hero);
        Effects.Gradient(Color.Rgb(8, 14, 28), Color.Rgb(26, 28, 31)); // the sky
    }
}

static class Title {
    public static void Start() {
        Scenery.Load(Layers.Bg2 | Layers.Bg3 | Layers.Sprites);
        Text.Draw(8, 8, "SLIME MEADOWS");
        Text.Draw(8, 18, "PRESS START");
        Audio.PlayMusic(Assets.Starlight);
    }

    public static void Update() {
        Bg.Scroll(Layer.Bg2, Game.Frame >> 1);
        Player.Sheet.Draw(120, 100, 1 + Game.Cycle(2, 8));
        if (Pad.Pressed(Key.Start)) {
            Audio.Play(Assets.Select);
            Hud.Reset();
            Game.SwitchTo(Play.Start, Play.Update);
        }
        Audio.Update();
    }
}

static class Play {
    static Countdown end; // runs after winning or losing, before the next scene
    static bool won, paused;

    public static void Start() {
        Scenery.Load(Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Sprites);
        Slimes.Sheet.Load(Assets.Creatures);
        Level.Load(); // also places the player and the slimes
        end.Stop();
        won = false;
        paused = false;
        Hud.Draw();
        Audio.PlayMusic(Assets.Overworld);
    }

    public static void Update() {
        if (Pad.Pressed(Key.Start) && !end.Running) {
            paused = !paused;
            Text.Draw(13, 10, paused ? "PAUSED" : "      ");
        }
        if (!paused) {
            if (!won) Player.Update();
            Tilemap.Follow(Player.Body.PixelX + 8);
            Bg.Scroll(Layer.Bg2, Tilemap.CameraX >> 2); // the mountains are far away and move slower
        }
        // Sprites are drawn in every frame, also during the pause.
        Player.Draw();
        if (!paused) Slimes.Update();
        Audio.Update();

        if (!end.Tick()) return;
        if (won || Hud.Lives == 0) Game.SwitchTo(Title.Start, Title.Update);
        else Game.Restart();
    }

    public static void Win() {
        if (won) return;
        won = true;
        end.Start(180);
        Text.Center(10, "WELL DONE!");
        Audio.Play(Assets.Coin);
    }

    public static void Lose() {
        end.Start(90);
        Hud.Lives--;
        Hud.Draw();
        if (Hud.Lives == 0) Text.Center(10, "GAME OVER");
    }
}
