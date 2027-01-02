// A complete small game: title, two levels that scroll in all directions, slopes, lifts, doors, enemies, coins, music.
// D-pad walks, Y runs, B jumps, Up opens doors, Start pauses.
//
// The rules of the game are all here. The engine only has the parts that they are made of, so everything can be changed.
//
//   Program.cs      the scenes: title and play
//   Level.cs        what the tiles mean, and loading a level
//   Camera.cs       which part of the level is visible
//   Player.cs       the hero
//   Enemy.cs        one enemy of any kind
//   Enemies.cs      all enemies: one array that the kinds of enemies share
//   Slimes.cs       the behaviour of one kind
//   Bats.cs         the behaviour of another kind
//   Lifts.cs        platforms that move
//   Doors.cs        doors, and what happens behind them
//   Transitions.cs  the circle between two scenes
//   Hud.cs          coins, lives, and the text of signs

using Snes;

namespace Platformer;

static class Program {
    static void Main() {
        Audio.Start();
        Game.Leave = Transitions.Close;
        Game.Enter = Transitions.Open;
        Game.Run(Title.Start, Title.Update);
    }
}

/// <summary>What the title and the level have in common.</summary>
static class Scenery {
    public static void Load(Layers layers) {
        Screen.Start(layers);
        Backgrounds.Load(Layer.Bg2, Assets.Mountains);
        Player.Tiles.Load(Assets.Hero);
    }

    /// <summary>The colours behind everything. A cave is dark and has no mountains.</summary>
    public static void Sky(bool cave) {
        if (cave) Effects.Gradient(Color.Rgb(2, 2, 5), Color.Rgb(7, 7, 12));
        else Effects.Gradient(Color.Rgb(8, 14, 28), Color.Rgb(26, 28, 31));
        Video.Show(cave ? Layers.Bg1 | Layers.Bg3 | Layers.Sprites : Layers.Bg1 | Layers.Bg2 | Layers.Bg3 | Layers.Sprites);
    }
}

static class Title {
    public static void Start() {
        Scenery.Load(Layers.Bg2 | Layers.Bg3 | Layers.Sprites);
        Effects.Gradient(Color.Rgb(8, 14, 28), Color.Rgb(26, 28, 31)); // the sky
        // The hero is here without a level. The circle of the transition needs his position.
        Player.Place(120, 100);
        Camera.X = 0;
        Camera.Y = 0;
        Text.Draw(8, 8, "SLIME MEADOWS");
        Text.Draw(8, 18, "PRESS START");
        Audio.PlayMusic(Assets.Starlight);
    }

    public static void Update() {
        Bg.Scroll(Layer.Bg2, Game.Frame >> 1);
        Player.Tiles.Draw(Player.Body.X - 2, Player.Body.Y, 1 + Game.Cycle(2, 8));
        if (Pad.Pressed(Key.Start)) {
            Audio.Play(Assets.Select);
            Hud.Reset();
            Level.Number = 1;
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
        Hud.Load();
        Enemies.LoadTiles();
        Lifts.Tiles.Load(Assets.Lift);
        Level.Load(); // also places the player, the enemies, the lifts and the doors
        Camera.Jump();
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
            Lifts.Update(); // after the hero, whom they carry
            Enemies.Update();
            Camera.Update();
        }
        Draw();
        Audio.Update();

        if (!end.Tick()) return;
        if (won && Level.Number < Level.Count) {
            Level.Number++;
            Game.Restart(); // the same scene, which now loads the next level
        }
        else if (won || Hud.Lives == 0) Game.SwitchTo(Title.Start, Title.Update);
        else Game.Restart();
    }

    /// <summary>Sprites are drawn in every frame, also during the pause.</summary>
    public static void Draw() {
        Player.Draw();
        Enemies.Draw();
        Lifts.Draw();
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
