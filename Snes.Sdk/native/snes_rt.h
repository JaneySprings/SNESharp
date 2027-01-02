/* Small C runtime behind the C# API (functions named rt_*). Included in every generated game. */
#ifndef SNES_RT_H
#define SNES_RT_H
#include <snes.h>

extern char SOUNDBANK__;
extern const u16 asset_sound_count, asset_module_count, asset_song_count;
extern u8 *asset_snapshots[];
extern char *asset_song_titles[], *asset_song_artists[];
extern char asset_sdk_font2[], asset_sdk_font4[], asset_sdk_fontpal[];
extern u16 m7sx, m7sy;
extern u8 scr_txt_font_map[0x800];
extern u8 scr_txt_dirty;
void consoleVblank(void);

typedef struct { u8 *tiles; u8 *map; u8 *palette; u16 tilesSize; u16 paletteSize; } rt_mode7_image;

void rt_clear_ram(void);
void rt_start(void);

extern u16 rt_pad_down[2], rt_pad_up[2];
void rt_wait_vblank(void);
void rt_pad_forget(void);
void rt_bg_tiles(u8 layer, u16 address);
void rt_on_vblank(void (*handler)(void));
void rt_main_screen(u8 layers);
void rt_sub_screen(u8 layers);
void rt_set_color(u8 index, u16 color);
u16 rt_get_color(u8 index);
void rt_vram_write(u16 address, u16 value);
void rt_fixed_color(u8 r, u8 g, u8 b);
void rt_window_range(u8 left, u8 right);
void rt_window_mask(u8 layers, u8 select);
void rt_window_black(void);
void rt_color_math(u8 select, u8 mode);
void rt_set_mode(u8 mode, u8 options);
void rt_large_tiles(u8 layer, u8 large);
void rt_mode7_load(void *image);
void rt_mode7_transform(u8 angle, u16 scale);
void rt_mode7_look_at(u16 x, u16 y);
void rt_hdma_start(u8 channel, u8 mode, u8 reg, u8 *table);
void rt_hdma_stop(u8 channel);
void rt_hdma_stop_all(void);
void rt_scroll(u8 layer, u16 x, u16 y);
void rt_defer(void);
void rt_apply(void);
void rt_text_clear(void);
void rt_text_tile(u16 cell, u16 entry);
void rt_text_center(u16 row, char *text);
void rt_text_palette(u8 palette);
extern u16 rt_sprite_next;
void rt_sprite_draw(s16 x, s16 y, u16 tile, u16 palette, u16 flags, u16 priority);
u8 rt_shape_at(void *map, s16 x, s16 y);
u16 rt_upload_jobs(void *jobs, u16 count, u8 all);
u16 rt_upload_words(u16 *addresses, u16 *values, u16 count, u8 all);
void rt_tile_entries(u8 *cells, u16 *words, u16 count, u16 step, u8 *styles, u16 style);
void rt_spc_upload(u8 *song);
u8 rt_song_start(u16 snapshot);
u8 rt_sound_reset(void);
void rt_sound_boot(void);
extern u8 rt_sound_driver;
char *rt_song_title(u16 song);
char *rt_song_artist(u16 song);
void rt_save(u8 *data, u16 size, u16 offset);
u8 rt_load(u8 *data, u16 size, u16 offset);
extern u8 rt_console_row;
void rt_console_line(void);
s16 rt_abs(s16 v);
s16 rt_min(s16 a, s16 b);
s16 rt_max(s16 a, s16 b);
u16 rt_minu(u16 a, u16 b);
u16 rt_maxu(u16 a, u16 b);
#endif
