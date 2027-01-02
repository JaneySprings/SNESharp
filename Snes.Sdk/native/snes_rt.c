#include "snes_rt.h"

void (*rt_user_vblank)(void);
u8 rt_hdma_mask;

static void rt_upload_text(void) { if (vblank_flag) consoleVblank(); }

/* Runs at the start of every vertical blank, also in the middle of other code. vblank_flag is set while the game waits for
   it. Otherwise the game may be preparing an upload, and uploading text would change the registers under it: the text goes
   to the wrong place, for example over all colours. The text stays marked as changed and appears with the next wait. */
static void rt_nmi(void) {
    rt_upload_text();
    if (rt_user_vblank) rt_user_vblank();
}

void rt_start(void) {
    rt_clear_ram();
    nmiSet(rt_nmi);
}

void rt_on_vblank(void (*handler)(void)) {
    nmiSet(rt_upload_text); /* the pointer is written in two halves, and must not be called in between */
    rt_user_vblank = handler;
    nmiSet(rt_nmi);
}

void rt_main_screen(u8 layers) { videoMode = layers; REG_TM = layers; }
void rt_sub_screen(u8 layers) { videoModeSub = layers; REG_TS = layers; }

void rt_set_color(u8 index, u16 color) {
    REG_CGADD = index;
    *CGRAM_PALETTE = color & 0xFF;
    *CGRAM_PALETTE = color >> 8;
}

u16 rt_get_color(u8 index) {
    u16 color;
    REG_CGADD = index;
    color = *(vuint8 *)0x213B;
    return color | ((*(vuint8 *)0x213B & 0x7F) << 8);
}

void rt_vram_write(u16 address, u16 value) {
    REG_VMAIN = 0x80;
    REG_VMADDLH = address;
    REG_VMDATALH = value;
}

void rt_fixed_color(u8 r, u8 g, u8 b) {
    REG_COLDATA = 0x20 | r;
    REG_COLDATA = 0x40 | g;
    REG_COLDATA = 0x80 | b;
}

void rt_window_range(u8 left, u8 right) { REG_WH0 = left; REG_WH1 = right; }

/* The register for colour math also has the bits that make a part of the picture black. */
static u8 rt_color_select, rt_black;

void rt_color_math(u8 select, u8 mode) {
    rt_color_select = select;
    REG_CGWSEL = select | rt_black;
    REG_CGADSUB = mode;
}

static void rt_set_black(u8 bits) {
    rt_black = bits;
    REG_CGWSEL = rt_color_select | bits;
}

void rt_window_mask(u8 layers, u8 select) {
    REG_W12SEL = select;
    REG_W34SEL = select;
    REG_WOBJSEL = select & 0x0F;
    REG_TMW = layers;
    rt_set_black(0);
}

void rt_window_black(void) {
    REG_TMW = 0;
    REG_WOBJSEL = 0x20; /* window 1 is the colour window */
    rt_set_black(0x40); /* black outside of it */
}

/* The register for the mode also has the tile sizes of the layers. */
static u8 rt_bg_mode;

void rt_set_mode(u8 mode, u8 options) {
    rt_bg_mode = mode | options;
    setMode(mode, options);
}

void rt_large_tiles(u8 layer, u8 large) {
    u8 mode;
    mode = rt_bg_mode & ~(0x10 << layer);
    if (large) mode = mode | (0x10 << layer);
    if (mode == rt_bg_mode) return;
    rt_bg_mode = mode;
    REG_BGMODE = mode;
}

void rt_mode7_load(void *image) {
    rt_mode7_image *m;
    m = (rt_mode7_image *)image;
    bgInitMapTileSet7(m->tiles, m->map, m->palette, m->tilesSize, 0);
}

/* After rt_defer, changes of HDMA, scrolling and Mode 7 wait for rt_apply. Scroll positions are written in two halves: a
   line that is drawn between them shows the wrong part of the picture. */
static u8 rt_deferred;
static void (*rt_mode7_changed)(void); /* a pointer, so that games without Mode 7 do not contain its code */
static u8 rt_mode7_turned, rt_mode7_moved, rt_mode7_angle;
static u16 rt_mode7_x, rt_mode7_y;

static void rt_mode7_apply(void) {
    u16 x, y, h, v;
    rt_mode7_changed = 0;
    if (rt_mode7_turned) {
        rt_mode7_turned = 0;
        setMode7Rot(rt_mode7_angle);
    }
    if (!rt_mode7_moved) return;
    rt_mode7_moved = 0;
    x = rt_mode7_x;
    y = rt_mode7_y;
    h = x - 128;
    v = y - 112;
    REG_M7X = x & 0xFF; REG_M7X = x >> 8;
    REG_M7Y = y & 0xFF; REG_M7Y = y >> 8;
    REG_M7HOFS = h & 0xFF; REG_M7HOFS = h >> 8;
    REG_M7VOFS = v & 0xFF; REG_M7VOFS = v >> 8;
}

void rt_mode7_transform(u8 angle, u16 scale) {
    m7sx = scale;
    m7sy = scale;
    rt_mode7_angle = angle;
    rt_mode7_turned = 1;
    rt_mode7_changed = rt_mode7_apply;
    if (!rt_deferred) rt_mode7_apply();
}

void rt_mode7_look_at(u16 x, u16 y) {
    rt_mode7_x = x;
    rt_mode7_y = y;
    rt_mode7_moved = 1;
    rt_mode7_changed = rt_mode7_apply;
    if (!rt_deferred) rt_mode7_apply();
}

static u8 rt_scroll_changed[4];
static u16 rt_scroll_x[4], rt_scroll_y[4];

void rt_scroll(u8 layer, u16 x, u16 y) {
    if (!rt_deferred) {
        bgSetScroll(layer, x, y);
        return;
    }
    rt_scroll_x[layer] = x;
    rt_scroll_y[layer] = y;
    rt_scroll_changed[layer] = 1;
}

void rt_hdma_start(u8 channel, u8 mode, u8 reg, u8 *table) {
    u8 *ch;
    dmaMemory mem;
    ch = (u8 *)(0x4300 + (channel << 4));
    mem.mem.p = table;
    ch[0] = mode;
    ch[1] = reg;
    ch[2] = mem.mem.c.addr & 0xFF;
    ch[3] = mem.mem.c.addr >> 8;
    ch[4] = mem.mem.c.bank;
    rt_hdma_mask = rt_hdma_mask | (1 << channel);
    if (!rt_deferred) REG_HDMAEN = rt_hdma_mask;
}

void rt_hdma_stop(u8 channel) {
    rt_hdma_mask = rt_hdma_mask & ~(1 << channel);
    if (!rt_deferred) REG_HDMAEN = rt_hdma_mask;
}

void rt_defer(void) { rt_deferred = 1; }

void rt_apply(void) {
    u8 i;
    REG_HDMAEN = rt_hdma_mask;
    for (i = 0; i < 4; i++) {
        if (rt_scroll_changed[i]) {
            rt_scroll_changed[i] = 0;
            bgSetScroll(i, rt_scroll_x[i], rt_scroll_y[i]);
        }
    }
    if (rt_mode7_changed) rt_mode7_changed(); /* after the layers: Mode 7 shares the registers of BG1 */
}

void rt_hdma_stop_all(void) { rt_hdma_mask = 0; REG_HDMAEN = 0; }

void rt_text_clear(void) {
    u16 i;
    u16 *map;
    map = (u16 *)scr_txt_font_map;
    for (i = 0; i < 1024; i++) map[i] = 0;
    scr_txt_dirty = 1;
}

void rt_text_tile(u16 cell, u16 entry) {
    u16 *map;
    map = (u16 *)scr_txt_font_map;
    map[cell & 1023] = entry;
    scr_txt_dirty = 1;
}

s16 rt_abs(s16 v) { if (v < 0) return -v; return v; }
s16 rt_min(s16 a, s16 b) { if (a < b) return a; return b; }
s16 rt_max(s16 a, s16 b) { if (a > b) return a; return b; }
u16 rt_minu(u16 a, u16 b) { if (a < b) return a; return b; }
u16 rt_maxu(u16 a, u16 b) { if (a > b) return a; return b; }

/* Used instead of bgSetGfxPtr, which sets a wrong address bit for BG4 (PVSnesLib 4.8.0). */
static u8 rt_bg_nba[4];

void rt_bg_tiles(u8 layer, u16 address) {
    rt_bg_nba[layer] = address >> 12;
    REG_BG12NBA = rt_bg_nba[0] | (rt_bg_nba[1] << 4);
    REG_BG34NBA = rt_bg_nba[2] | (rt_bg_nba[3] << 4);
}

/* Button changes are found once per game frame. The library does it in each interrupt, so that a game frame that takes
   longer than 1/60 second would miss them. */
u16 rt_pad_down[2], rt_pad_up[2];
static u16 rt_pad_last[2];

void rt_wait_vblank(void) {
    u8 i;
    u16 keys;
    WaitForVBlank();
    for (i = 0; i < 2; i++) {
        keys = pad_keys[i];
        rt_pad_down[i] = keys & ~rt_pad_last[i];
        rt_pad_up[i] = rt_pad_last[i] & ~keys;
        rt_pad_last[i] = keys;
    }
}

void rt_pad_forget(void) {
    rt_pad_down[0] = 0; rt_pad_down[1] = 0;
    rt_pad_up[0] = 0; rt_pad_up[1] = 0;
}

/* Console.WriteLine: sets up a text screen with the first line. Same addresses as Text.Start of the engine. */
u8 rt_console_row;
static u8 rt_console_started;

void rt_console_line(void) {
    if (!rt_console_started) {
        rt_console_started = 1;
        setScreenOff();
        consoleSetTextGfxPtr(0x6000);
        consoleSetTextMapPtr(0x6800);
        consoleSetTextOffset(0);
        consoleInitText(0, 8, asset_sdk_font2, asset_sdk_fontpal);
        rt_text_clear();
        rt_bg_tiles(2, 0x6000);
        bgSetMapPtr(2, 0x6800, 0);
        setMode(1, 8);
        rt_main_screen(4);
        setScreenOn();
    }
    rt_console_row++;
    if (rt_console_row > 26) {
        rt_text_clear();
        rt_console_row = 1;
    }
}

/* ---- Sound: the SNESMOD driver plays modules and effects, an .spc song brings its own driver. ---- */

extern u8 spc_v; /* SNESMOD's message counter */

u8 rt_sound_driver; /* 0: none, the start program waits. 1: SNESMOD. 2: a song. 3: a song that cannot be stopped */

/* Ends the running driver, so that the sound processor waits for a new one. */
u8 rt_sound_reset(void) {
    if (rt_sound_driver == 0) return 1;
    if (rt_sound_driver == 3) return 0;
    if (rt_sound_driver == 1) {
        spcFlush();
        REG_APU00 = 7; /* SNESMOD's command "reset" */
        spc_v = spc_v ^ 0x80;
        REG_APU01 = spc_v;
    } else {
        /* see SpcFile.StopRequest */
        REG_APU00 = 0xC5;
        REG_APU01 = 0x3A;
        REG_APU02 = 0xA9;
        REG_APU03 = 0x5C;
    }
    while (REG_APU0001 != 0xBBAA) ;
    rt_sound_driver = 0;
    return 1;
}

void rt_sound_boot(void) {
    if (!rt_sound_reset()) return;
    spcBoot();
    REG_NMITIMEN = INT_VBLENABLE | INT_JOYPAD_ENABLE; /* spcBoot turns interrupts off */
    spcSetBank(&SOUNDBANK__);
    rt_sound_driver = 1;
}

u8 rt_song_start(u16 snapshot) {
    u8 *song;
    if (!rt_sound_reset()) return 0;
    song = asset_snapshots[snapshot];
    rt_spc_upload(song);
    rt_sound_driver = 3;
    if (song[12]) rt_sound_driver = 2;
    return 1;
}

char *rt_song_title(u16 song) { return asset_song_titles[song - 1]; }
char *rt_song_artist(u16 song) { return asset_song_artists[song - 1]; }

/* ---- Text ---- */

extern u8 txt_pal_adr;

void rt_text_palette(u8 palette) { txt_pal_adr = palette; }

void rt_text_center(u16 row, char *text) {
    u16 length;
    length = strlen(text);
    if (length > 32) length = 32;
    consoleDrawText((32 - length) >> 1, row, "%s", text);
}

/* ---- Saves with a header, so that an empty or damaged save is recognized ---- */

static u16 rt_save_header[2];

static u16 rt_checksum(u8 *data, u16 size) {
    u16 sum, i;
    sum = 0x1234 + size;
    for (i = 0; i < size; i++) sum = ((sum << 1) | (sum >> 15)) ^ data[i];
    return sum;
}

void rt_save(u8 *data, u16 size, u16 offset) {
    rt_save_header[0] = 0x5343; /* "CS" */
    rt_save_header[1] = rt_checksum(data, size);
    consoleCopySramWithOffset((u8 *)rt_save_header, 4, offset);
    consoleCopySramWithOffset(data, size, offset + 4);
}

u8 rt_load(u8 *data, u16 size, u16 offset) {
    u16 i;
    consoleLoadSramWithOffset((u8 *)rt_save_header, 4, offset);
    consoleLoadSramWithOffset(data, size, offset + 4);
    if (rt_save_header[0] == 0x5343 && rt_save_header[1] == rt_checksum(data, size)) return 1;
    for (i = 0; i < size; i++) data[i] = 0;
    return 0;
}

/* Position of the next sprite in the sprite memory, 4 bytes each. See snes_sprite.asm. */
u16 rt_sprite_next;
