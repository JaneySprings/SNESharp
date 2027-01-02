.include "hdr.asm"

.ACCU 16
.INDEX 16
.16bit

; The uploads of VramQueue. The console ignores writes to video memory while it draws a picture, and the pause between two
; pictures is short. So both functions look at the current line first, and leave what does not fit for the next frame.

.SECTION ".rt_upload" SUPERFREE

; Sets the carry if there are less than tcc__r3 lines left before the next picture.
rt_upload_late:
    sep #$20
    lda.w $213F             ; the next read of $213D gets the lower byte
    lda.w $2137             ; remembers the current line
    lda.w $213D
    xba
    lda.w $213D
    and.b #1
    xba
    rep #$20
    cmp.w #225              ; already the next picture?
    bcc _late
    clc
    adc.b tcc__r3
    cmp.w #261
    rts
_late:
    sec
    rts

; u16 rt_upload_jobs(void *jobs, u16 count, u8 all)
; Returns how many are left. A job has 12 bytes, see VramQueue.cs: source (4), address (2), bytes (2), kind (2),
; and 2 that the C compiler adds, because structs with pointers begin at multiples of 4.
rt_upload_jobs:
    php
    phb
    rep #$30
    pea $0000
    plb
    plb
    lda 6,s
    sta.b tcc__r0
    lda 8,s
    sta.b tcc__r0h
    lda 10,s
    tax
    beq _done
_job:
    ldy.w #6
    lda.b [tcc__r0],y       ; bytes: about 170 fit into a line
    xba
    and.w #$00FF
    sta.b tcc__r3
    lsr a
    clc
    adc.b tcc__r3
    inc a
    sta.b tcc__r3
    lda 12,s                ; "all" turns the check off
    and.w #$00FF
    bne _intime
    jsr rt_upload_late
    bcs _done
_intime:

    ldy.w #8
    lda.b [tcc__r0],y       ; kind: 0 for colours, otherwise the value for $2115
    beq _palette
    sep #$20
    sta.w $2115
    rep #$20
    ldy.w #4
    lda.b [tcc__r0],y
    sta.w $2116
    lda.w #$1801            ; words to $2118
    bra _go
_palette:
    ldy.w #4
    lda.b [tcc__r0],y
    sep #$20
    sta.w $2121
    rep #$20
    lda.w #$2200            ; bytes to $2122
_go:
    sta.w $4300
    lda.b [tcc__r0]
    sta.w $4302
    ldy.w #6
    lda.b [tcc__r0],y
    sta.w $4305
    ldy.w #2
    lda.b [tcc__r0],y
    sep #$20
    sta.w $4304
    lda.b #1
    sta.w $420B
    rep #$20
    lda.b tcc__r0
    clc
    adc.w #12
    sta.b tcc__r0
    dex
    bne _job
_done:
    stx.b tcc__r0
    plb
    plp
    rtl

; u16 rt_upload_words(u16 *addresses, u16 *values, u16 count, u8 all)
; Writes single words, all or none. Returns how many are left.
rt_upload_words:
    php
    phb
    rep #$30
    pea $0000
    plb
    plb
    lda 14,s
    tax
    beq _end
    lsr a                   ; up to 4 in a line
    lsr a
    inc a
    sta.b tcc__r3
    lda 16,s                ; "all" turns the check off
    and.w #$00FF
    bne _inside
    jsr rt_upload_late
    bcs _end
_inside:
    lda 6,s
    sta.b tcc__r0
    lda 8,s
    sta.b tcc__r0h
    lda 10,s
    sta.b tcc__r1
    lda 12,s
    sta.b tcc__r1h
    sep #$20
    lda.b #$80
    sta.w $2115
    rep #$20
    ldy.w #0
_word:
    lda.b [tcc__r0],y
    sta.w $2116
    lda.b [tcc__r1],y
    sta.w $2118
    iny
    iny
    dex
    bne _word
_end:
    stx.b tcc__r0
    plb
    plp
    rtl
.ENDS
