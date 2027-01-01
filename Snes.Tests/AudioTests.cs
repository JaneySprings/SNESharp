using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Songs from .spc files replace the program on the sound processor, so changing between them is the hard part.</summary>
public class AudioTests {
    // 0: no driver, 1: modules, 2: an .spc song. Each song first writes its volume (register 0x0C) to the sound chip.
    private const string Program = """
        ushort step = 0;
        Audio.Start();
        Game.Run(Start, Update);

        void Start() => Screen.Start(Layers.Bg3);

        void Update() {
            if (Game.Every(60)) {
                step++;
                if (step == 1) Audio.PlayMusic(Assets.CrystalCave);  // with echo
                if (step == 2) Audio.PlayMusic(Assets.PixelParade);  // from song to song
                if (step == 3) Audio.PlayMusic(Assets.Overworld);    // back to a module
                if (step == 4) Audio.PlayMusic(Assets.CrystalCave);
                if (step == 5) Audio.StopMusic();
                Log.Drivers[step] = (byte)(SoundDriver.PlaysModules() ? 1 : 2);
                if (step == 6) Log.Done = Audio.SongCount;
            }
            Audio.Update();
        }

        static class Log {
            public static byte[] Drivers = new byte[64];
            public static ushort Done;
        }
        """;

    [Test]
    public void ChangesBetweenModulesAndSnapshots() => PackageTests.InNewProject(Program, [], game => {
        var assets = Path.Combine(Cli.Root, "Examples/assets");
        var project = Path.Combine(game, "MyGame.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"""
              <ItemGroup>
                <SnesMusic Include="{assets}/*.spc" />
                <SnesMusic Include="{assets}/overworld.it" />
                <SnesSound Include="{assets}/coin.wav" />
              </ItemGroup>
            </Project>
            """));
        Cli.Dotnet(game, "build");
        var console = Cli.Play(game, 900, "Log_Drivers:8,Log_Done:2");
        Assert.That(console["Log_Done"][0], Is.EqualTo(3), "the program stopped while changing songs");
        Assert.That(console["Log_Drivers"], Is.EqualTo(new ushort[] { 0x0200, 0x0102, 0x0102, 0x0101 }));
    });
}
