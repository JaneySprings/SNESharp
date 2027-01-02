// D-pad walks, Start begins and ends the game. Collect the coins.
//
// A scene is a pair of methods: Start loads it while the screen is off, Update runs 60 times per second.

using Snes;

namespace GameNamespace;

static class Program {
    static void Main() {
        Audio.Start();
        Game.Run(Title.Start, Title.Update);
    }
}

static class Title {
    public static void Start() {
        Screen.Start(Layers.Bg3, Color.Rgb(4, 8, 14)); // BG3 is the text layer; colours go from 0 to 31
        Text.Center(10, "MY GAME");
        Text.Center(16, "PRESS START");
        Audio.PlayMusic(Assets.Overworld);
    }

    public static void Update() {
        if (Pad.Pressed(Key.Start)) {
            Random.Shuffle(); // nobody presses the button in exactly the same frame twice
            Game.SwitchTo(Play.Start, Play.Update);
        }
        Audio.Update();
    }
}

static class Play {
    static SpriteTiles items;
    static Body coin;
    static ushort score;

    public static void Start() {
        Screen.Start(Layers.Bg3 | Layers.Sprites, Color.Rgb(6, 14, 8));
        items.Load(Assets.Items);
        Player.Load();
        // Static fields keep their values when a scene starts again, so set all of them here.
        score = 0;
        PlaceCoin();
        DrawScore();
    }

    public static void Update() {
        Player.Update();
        if (Player.Body.Overlaps(coin)) {
            score++;
            Audio.Play(Assets.Coin);
            PlaceCoin();
            DrawScore();
        }

        // Sprites have to be drawn in every frame. Text stays until it is changed.
        Player.Draw();
        items.Draw(coin.X, coin.Y, Game.Cycle(4, 8)); // tiles 0 to 3 are the spinning coin

        if (Pad.Pressed(Key.Start)) Game.SwitchTo(Title.Start, Title.Update);
        Audio.Update();
    }

    static void PlaceCoin() => coin.Place(Random.Range(16, Video.Width - 32), Random.Range(32, Video.Height - 32), width: 16, height: 16);

    static void DrawScore() => Text.Draw(2, 2, $"COINS {score}");
}
