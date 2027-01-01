# Attribution

The `Snes.Sdk` package contains these works of others. Their licence texts are in the package's `licenses` folder
(`Snes.Sdk/licenses` in the repository). The programs are unmodified binaries from the PVSnesLib 4.8.0 release.

| Part | Files in the package | Licence | Source |
|---|---|---|---|
| PVSnesLib 4.8.0 by alekmaul | `toolchain/lib`, `toolchain/include`, `816-opt`, `constify`, `smconv` | MIT | https://github.com/alekmaul/pvsneslib/tree/4.8.0 |
| 816-tcc, based on TinyCC by Fabrice Bellard | `816-tcc` | LGPL 2.1 | https://github.com/alekmaul/tcc/tree/ed1146115cda40408edd5fc382c0b71ef2cf3b61 |
| WLA DX by Ville Helin | `wla-65816`, `wlalink` | GPL 2.0 or later | https://github.com/vhelin/wla-dx/tree/91c52b1f4ef3cc8ba3c0638f7536539579af6a9f |
| SNESMOD by Mukunda Johnson, part of PVSnesLib | sound driver in `toolchain/lib` | see PVSnesLib | https://github.com/alekmaul/pvsneslib/tree/4.8.0 |
| clrdbg by Nikita Romanov, based on SharpDbg by MattParkerDev | Debug Adapter Protocol in `tools/snesc.dll` (`Snes.Build/Protocol`, unchanged copies from commit 546ecd1) | MIT | https://github.com/JaneySprings/clrdbg |

The font `native/font.png` is derived from a font in the PVSnesLib examples.

The translator runs 816-tcc and WLA DX as separate programs.

Not part of the package, but downloaded by `setup.sh` for playing: Mesen 2 (GPL 3, https://github.com/SourMesen/Mesen2)
and SDL 2 (zlib, https://github.com/libsdl-org/SDL). The local copy of Mesen is signed again, so that it finds SDL 2 in
this folder instead of needing Homebrew.
