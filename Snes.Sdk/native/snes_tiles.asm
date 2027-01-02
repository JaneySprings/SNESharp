.include "hdr.asm"

.ACCU 16
.INDEX 16
.16bit

; u8 rt_shape_at(Tilemap *map, s16 x, s16 y)
; The shape of the tile at a position in pixels: map->Shapes[map->Cells[cell]]. Outside of the map the nearest cell counts.
; Every moving body asks for several tiles in every frame, so this is in assembler. The numbers after ldy are the positions
; of the fields in the struct Tilemap of the engine (Tilemap.cs).
.SECTION ".rt_shape_at" SUPERFREE
rt_shape_at:
    php
    rep #$30
    lda 5,s
    sta.b tcc__r1
    lda 7,s
    sta.b tcc__r1h

    lda 9,s
    ldy.w #16               ; Width. Without a sign, negative numbers are too large as well
    cmp.b [tcc__r1],y
    bcc _xok
    asl a                   ; the sign
    lda.w #0
    bcs _xok
    lda.b [tcc__r1],y
    dec a
_xok:
    lsr a
    lsr a
    lsr a
    lsr a
    sta.b tcc__r2

    lda 11,s
    ldy.w #18               ; Height
    cmp.b [tcc__r1],y
    bcc _yok
    asl a
    lda.w #0
    bcs _yok
    lda.b [tcc__r1],y
    dec a
_yok:
    and.w #$7FF0
    sta.b tcc__r0
    ldy.w #20               ; rowShift, and a byte that does not matter
    lda.b [tcc__r1],y
    and.w #$00FF
    tax
    lda.b tcc__r0
    cpx.w #0
    beq _shifted
_shift:
    asl a
    dex
    bne _shift
_shifted:
    clc
    adc.b tcc__r2
    sta.b tcc__r2

    lda.b [tcc__r1]         ; Cells
    sta.b tcc__r0
    ldy.w #2
    lda.b [tcc__r1],y
    sta.b tcc__r0h
    ldy.b tcc__r2
    lda.b [tcc__r0],y
    and.w #$00FF
    tax
    ldy.w #8                ; Shapes
    lda.b [tcc__r1],y
    sta.b tcc__r0
    ldy.w #10
    lda.b [tcc__r1],y
    sta.b tcc__r0h
    txy
    lda.b [tcc__r0],y
    and.w #$00FF
    sta.b tcc__r0
    plp
    rtl
.ENDS

; void rt_tile_entries(u8 *cells, u16 *words, u16 count, u16 step, u8 *styles, u16 style)
; Translates tile numbers to entries of the map in video memory: a row (step 1) or a column (step: cells in a row). The
; upper byte of an entry is the look: styles[tile], or the same for all if styles is null. Runs while the game scrolls.
.SECTION ".rt_tile_entries" SUPERFREE
rt_tile_entries:
    php
    rep #$30
    lda 5,s
    sta.b tcc__r0
    lda 7,s
    sta.b tcc__r0h
    lda 9,s
    sta.b tcc__r1
    lda 11,s
    sta.b tcc__r1h
    lda 17,s
    sta.b tcc__r2
    lda 19,s
    sta.b tcc__r2h
    lda 13,s
    tax
_cell:
    lda.b [tcc__r0]
    and.w #$00FF
    tay
    and.w #$00F8            ; 8 tiles of 16x16 in a row of the sheet, which has 16 tiles of 8x8
    asl a
    sta.b tcc__r3
    tya
    and.w #$0007
    ora.b tcc__r3
    asl a
    sta.b tcc__r3
    lda.b tcc__r2
    ora.b tcc__r2h
    beq _same
    lda.b [tcc__r2],y
    bra _look
_same:
    lda 21,s
_look:
    and.w #$00FF
    xba
    ora.b tcc__r3
    sta.b [tcc__r1]
    inc.b tcc__r1
    inc.b tcc__r1
    lda.b tcc__r0
    clc
    adc 15,s
    sta.b tcc__r0
    dex
    bne _cell
    plp
    rtl
.ENDS
