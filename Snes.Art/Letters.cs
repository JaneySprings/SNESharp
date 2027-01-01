/// <summary>Draws the letters for the font example: a small font of 8x8 pixels, and sprites of 16x16 pixels.</summary>
static class Letters {
    // The characters 32 to 127, 5 columns each. The lowest bit of a byte is the top pixel.
    private const string Columns = """
        0000000000 00005F0000 0007000700 147F147F14 242A7F2A12 2313086462 3649552250 0005030000
        001C224100 0041221C00 14083E0814 08083E0808 0050300000 0808080808 0060600000 2010080402
        3E5149453E 00427F4000 4261514946 2141454B31 1814127F10 2745454539 3C4A494930 0171090503
        3649494936 064949291E 0036360000 0056360000 0814224100 1414141414 0041221408 0201510906
        324979413E 7E1111117E 7F49494936 3E41414122 7F4141221C 7F49494941 7F09090901 3E4149497A
        7F0808087F 00417F4100 2040413F01 7F08142241 7F40404040 7F020C027F 7F0408107F 3E4141413E
        7F09090906 3E4151215E 7F09192946 4649494931 01017F0101 3F4040403F 1F2040201F 3F4038403F
        6314081463 0708700807 6151494543 007F414100 0204081020 0041417F00 0402010204 4040404040
        0001020400 2054545478 7F48444438 3844444420 384444487F 3854545418 087E090102 0C5252523E
        7F08040478 00447D4000 2040443D00 7F10284400 00417F4000 7C04180478 7C08040478 3844444438
        7C14141408 081414187C 7C08040408 4854545420 043F444020 3C4040207C 1C2040201C 3C4030403C
        4428102844 0C5050503C 4464544C44 0008364100 00007F0000 0041360800 1008081008 0000000000
        """;

    private static bool[,] Glyph(string columns) {
        var dots = new bool[5, 7];
        for (var x = 0; x < 5; x++) for (var y = 0; y < 7; y++) dots[x, y] = (Convert.ToInt32(columns.Substring(x * 2, 2), 16) >> y & 1) != 0;
        return dots;
    }

    public static void Save(string folder) {
        var glyphs = Columns.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(Glyph).ToArray();

        // 128x48: 16 characters in a row. Three colours: light upper half, darker lower half, shadow.
        var font = new Canvas(128, 48);
        for (var i = 0; i < 96; i++) Draw(font, glyphs[i], i % 16 * 8 + 1, i / 16 * 8, 1, y => y < 3 ? 0xF8F080 : 0xF89830, 0x702010, outline: false);
        font.Save(Path.Combine(folder, "golden-font.png"));

        // 16x16 sprites for the characters 32 to 95: capital letters and digits, 8 in a row.
        var big = new Canvas(128, 128);
        for (var i = 0; i < 64; i++) Draw(big, glyphs[i], i % 8 * 16 + 3, i / 8 * 16 + 1, 2, y => y < 2 ? 0xF8F8F8 : y < 4 ? 0x90E8F8 : 0x3898F0, 0x102060, outline: true);
        big.Save(Path.Combine(folder, "big-letters.png"));
    }

    private static void Draw(Canvas c, bool[,] glyph, int left, int top, int scale, Func<int, int> color, int dark, bool outline) {
        for (var pass = 0; pass < 2; pass++) for (var x = 0; x < 5; x++) for (var y = 0; y < 7; y++) {
            if (!glyph[x, y]) continue;
            int px = left + x * scale, py = top + y * scale;
            if (pass == 1) c.Rect(px, py, scale, scale, color(y));
            else if (outline) c.Rect(px - 1, py - 1, scale + 2, scale + 2, dark);
            else c.Rect(px + 1, py + 1, scale, scale, dark);
        }
    }
}
