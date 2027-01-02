using Snes;

namespace Platformer;

/// <summary>A circle that closes around the hero, and opens again.</summary>
/// <remarks>
/// A transition is a method that takes some frames. Program.Main gives these two to Game.Leave and Game.Enter, and a door
/// calls them directly. Without them, the game would fade.
/// </remarks>
static class Transitions {
    const byte Largest = 150, Step = 6;

    public static void Close() {
        for (byte radius = Largest; radius > Step; radius -= Step) {
            Circle(radius);
            if (radius == Largest) Window.BlackOutside();
        }
    }

    public static void Open() {
        Circle(Step); // the screen is still off
        Window.BlackOutside();
        Video.ScreenOn();
        for (byte radius = Step; radius < Largest; radius += Step) Circle(radius);
        Effects.StopSpotlight();
    }

    static void Circle(byte radius) {
        // The middle of the hero on the screen
        Effects.Spotlight(Player.Body.CenterX - Camera.X, Player.Body.CenterY - Camera.Y, radius);
        Game.Hold(); // one frame, with the sprites as they are
        Audio.Update();
    }
}
