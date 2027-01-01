struct Slime {
    public Body Body;
    public bool Alive;
    public Countdown Squashed; // shows the flat slime for a moment
}

/// <summary>The enemies. They walk, turn around at walls and edges, and can be jumped on.</summary>
static class Slimes {
    const byte Max = 12;

    public static SpriteSet Sheet;
    static Slime[] all = new Slime[Max];
    static byte count;

    public static void Clear() => count = 0;

    public static void Add(short x, short y) {
        if (count >= Max) return;
        ref Slime slime = ref all[count]; // "ref" works on the array element itself instead of a copy
        slime.Body.Place(x, y, width: 16, height: 16);
        slime.Body.SpeedX = -8;
        slime.Alive = true;
        slime.Squashed.Stop();
        count++;
    }

    public static void Update() {
        int frame = Game.Cycle(2, 16);
        for (byte i = 0; i < count; i++) {
            ref Slime slime = ref all[i];
            int screenX = slime.Body.PixelX - Tilemap.CameraX;
            if (screenX < -32 || screenX > 272) continue; // sleeps while far away

            if (!slime.Alive) {
                if (!slime.Squashed.Running) continue;
                slime.Squashed.Tick();
                Sheet.Draw(screenX, slime.Body.PixelY, 2);
                continue;
            }

            Walk(ref slime.Body);
            if (slime.Body.PixelY > Video.Height) slime.Alive = false; // fell into a hole
            if (!Player.Dead && Physics.Overlap(Player.Body, slime.Body)) Touch(ref slime);
            Sheet.Draw(screenX, slime.Body.PixelY, frame, slime.Body.SpeedX > 0);
        }
    }

    // Landing on top wins, anything else loses.
    static void Touch(ref Slime slime) {
        bool above = Player.Body.PixelY + 8 < slime.Body.PixelY + 4;
        if (Player.Body.SpeedY > 0 && above) {
            slime.Alive = false;
            slime.Squashed.Start(30);
            Player.Bounce();
            Audio.Play(Assets.Hit, 8);
        }
        else Player.Die();
    }

    static void Walk(ref Body body) {
        short speed = body.SpeedX; // Move sets it to 0 at a wall
        body.Fall();
        Physics.Move(ref body);
        if (body.HitWall) body.SpeedX = (short)-speed;
        else if (body.OnGround) {
            // Turns around if there is no floor below the next step.
            short ahead = (short)(body.PixelX + (speed > 0 ? 16 : -1));
            if (Tilemap.FlagsAt(ahead, (short)(body.PixelY + 16)) == TileFlags.None) body.SpeedX = (short)-speed;
        }
    }
}
