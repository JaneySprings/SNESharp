.include "hdr.asm"

.ACCU 16
.INDEX 16
.16bit

; void rt_spc_upload(u8 *song)
; Sends a song that was made from an .spc file to the sound processor, which must be waiting in its start program.
; The song: +0 address of the loader block, +2 where the loader starts, +4 the block (far pointer, 256 bytes), +8 port
; values, +16 one entry for each of the 256 pages of sound memory: address or fill value, bank, and 0 (fill), 1 (copy) or
; 2 (leave alone), +1040 the 240 variables in page 0, +1280 the 128 registers of the sound chip.
; The sound processor's side is in Snes.Build/SpcFile.cs.
.SECTION ".rt_spc_upload" SUPERFREE
rt_spc_upload:
    php
    phb
    sep #$20
    lda.b #0
    pha
    plb
    rep #$30
    lda 6,s
    sta.b tcc__r0
    lda 8,s
    sta.b tcc__r0h

    ; The start program takes the loader byte by byte.
_ready:
    lda.w $2140
    cmp.w #$BBAA
    bne _ready
    lda.b [tcc__r0]
    sta.w $2142
    ldy.w #4
    lda.b [tcc__r0],y
    sta.b tcc__r1
    ldy.w #6
    lda.b [tcc__r0],y
    sta.b tcc__r1h
    sep #$20
    lda.b #1
    sta.w $2141
    lda.b #$CC
    sta.w $2140
_accepted:
    cmp.w $2140
    bne _accepted
    ldy.w #0
_loader:
    lda.b [tcc__r1],y
    sta.w $2141
    tya
    sta.w $2140
_taken:
    cmp.w $2140
    bne _taken
    iny
    cpy.w #$0100
    bne _loader
    rep #$20
    ldy.w #2
    lda.b [tcc__r0],y
    sta.w $2142
    sep #$20
    stz.w $2141
    lda.b #$01
    sta.w $2140
_started:
    lda.w $2141
    cmp.b #$A5
    bne _started

    ; Now the loader fills the memory, two bytes at a time.
    ldx.w #0
    lda.b #$F1
    sta.b tcc__r2
_page:
    rep #$20
    txa
    asl a
    asl a
    clc
    adc.w #16
    tay
    lda.b [tcc__r0],y
    sta.b tcc__r1
    iny
    iny
    lda.b [tcc__r0],y
    sta.b tcc__r1h
    sep #$20
    lda.b tcc__r1h+1
    cmp.b #2
    beq _next
    sta.w $2141
    txa
    sta.w $2142
    lda.b tcc__r1
    sta.w $2143
    lda.b tcc__r2
    sta.w $2140
_command:
    cmp.w $2140
    bne _command
    eor.b #2
    sta.b tcc__r2
    lda.b tcc__r1h+1
    beq _next
    ldy.w #0
_word:
    rep #$20
    lda.b [tcc__r1],y
    sta.w $2142
    sep #$20
    tya
    sta.w $2140
_copied:
    cmp.w $2140
    bne _copied
    iny
    iny
    cpy.w #256
    bne _word
_next:
    inx
    cpx.w #256
    bne _page

    ; Page 0
    ldx.w #0
_variable:
    rep #$20
    txa
    clc
    adc.w #1040
    tay
    sep #$20
    lda.b [tcc__r0],y
    xba
    txa
    jsr _poke
    inx
    cpx.w #240
    bne _variable

    ; The sound chip: the register number goes to $F2, the value to $F3.
    ldx.w #0
_register:
    txa
    xba
    lda.b #$F2
    jsr _poke
    rep #$20
    txa
    clc
    adc.w #1280
    tay
    sep #$20
    lda.b [tcc__r0],y
    xba
    lda.b #$F3
    jsr _poke
    inx
    cpx.w #128
    bne _register

    ; Start: the song finds the port values that it had when it was recorded.
    lda.b #2
    sta.w $2141
    lda.b tcc__r2
    sta.w $2140
_last:
    cmp.w $2140
    bne _last
    ldy.w #8
    lda.b [tcc__r0],y
    eor.b #$FF
    sta.w $2140
_wait:
    lda.w $2141
    cmp.b #$5A
    bne _wait
    iny
    lda.b [tcc__r0],y
    sta.w $2141
    iny
    lda.b [tcc__r0],y
    sta.w $2142
    iny
    lda.b [tcc__r0],y
    sta.w $2143
    ldy.w #8
    lda.b [tcc__r0],y
    sta.w $2140
_playing:
    lda.w $2141
    cmp.b #$5A
    beq _playing
    plb
    plp
    rtl

    ; Writes the upper half of A to the address in the lower half.
_poke:
    sta.w $2142
    xba
    sta.w $2143
    lda.b #3
    sta.w $2141
    lda.b tcc__r2
    sta.w $2140
_poked:
    cmp.w $2140
    bne _poked
    eor.b #2
    sta.b tcc__r2
    rts
.ENDS
