.include "hdr.asm"

.ACCU 16
.INDEX 16
.16bit

; void rt_sprite_draw(s16 x, s16 y, u16 tile, u16 palette, u16 flags, u16 priority)
; Writes the next sprite into the copy of the sprite memory that the library uploads in each vertical blank. Games call it
; for every sprite in every frame, so it is the one part of the engine in assembler. Flags: 1 flip x, 2 flip y, 4 large.
.SECTION ".rt_sprite_draw" SUPERFREE
rt_sprite_draw:
    php
    phb
    rep #$30
    ; Outside of the screen? x must be -63 to 255, y -63 to 223.
    lda 6,s
    clc
    adc.w #63
    cmp.w #319
    bcc _xok
    brl _out
_xok:
    lda 8,s
    clc
    adc.w #63
    cmp.w #287
    bcc _yok
    brl _out
_yok:
    lda.l rt_sprite_next
    cmp.w #512
    bcc _free
    brl _out
_free:
    tax
    sep #$20
    lda.b #$7E
    pha
    plb

    lda 6,s
    sta.w oamMemory,x
    lda 8,s
    dec a                   ; the picture starts one line below the sprite coordinate
    sta.w oamMemory+1,x
    lda 10,s
    sta.w oamMemory+2,x
    lda 14,s                ; flip y, flip x, priority (2 bits), palette (3 bits), bit 8 of the tile
    and.b #3
    lsr a
    ror a
    ror a
    sta.b tcc__r0
    lda 16,s
    asl a
    asl a
    asl a
    asl a
    ora.b tcc__r0
    sta.b tcc__r0
    lda 12,s
    asl a
    ora.b tcc__r0
    sta.b tcc__r0
    lda 11,s
    and.b #1
    ora.b tcc__r0
    sta.w oamMemory+3,x

    ; Two more bits for each sprite, four sprites in a byte: bit 8 of x, and the size.
    lda 14,s
    and.b #4
    lsr a
    sta.b tcc__r0
    lda 7,s
    and.b #1
    ora.b tcc__r0
    sta.b tcc__r0
    rep #$20
    txa
    lsr a
    lsr a
    lsr a
    lsr a
    tay
    txa
    lsr a
    lsr a
    and.w #3
    tax
    sep #$20
    lda.l _keep,x
    and.w oamMemory+512,y
    sta.b tcc__r1
    lda.b tcc__r0
    cpx.w #0
    beq _shifted
_shift:
    asl a
    asl a
    dex
    bne _shift
_shifted:
    ora.b tcc__r1
    sta.w oamMemory+512,y

    rep #$20
    lda.w rt_sprite_next
    clc
    adc.w #4
    sta.w rt_sprite_next
_out:
    plb
    plp
    rtl

_keep:
    .db $FC, $F3, $CF, $3F
.ENDS
