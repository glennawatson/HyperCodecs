// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

// X11 color values are from https://gitlab.freedesktop.org/xorg/app/rgb/-/blob/master/rgb.txt
// Copyright 1985, 1989, 1998  The Open Group

// Permission to use, copy, modify, distribute, and sell this software and its
// documentation for any purpose is hereby granted without fee, provided that
// the above copyright notice appear in all copies and that both that
// copyright notice and this permission notice appear in supporting
// documentation.

// The above copyright notice and this permission notice shall be included
// in all copies or substantial portions of the Software.

// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
// OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
// MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
// IN NO EVENT SHALL THE OPEN GROUP BE LIABLE FOR ANY CLAIM, DAMAGES OR
// OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE,
// ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
// OTHER DEALINGS IN THE SOFTWARE.

// Except as contained in this notice, the name of The Open Group shall
// not be used in advertising or otherwise to promote the sale, use or
// other dealings in this Software without prior written authorization
// from The Open Group.

// Copyright (c) 1994, 2008, Oracle and/or its affiliates.

// Permission is hereby granted, free of charge, to any person obtaining a
// copy of this software and associated documentation files (the "Software"),
// to deal in the Software without restriction, including without limitation
// the rights to use, copy, modify, merge, publish, distribute, sublicense,
// and/or sell copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following conditions:

// The above copyright notice and this permission notice (including the next
// paragraph) shall be included in all copies or substantial portions of the
// Software.

// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.  IN NO EVENT SHALL
// THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
// FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

namespace HyperCodecs.Images.Xpm;

/// <summary>The X.Org RGB database indexed by lower-case names without spaces.</summary>
internal static class X11RedGreenBlueTable
{
    /// <summary>Gets each color's offset plus the end of the table.</summary>
    internal static ReadOnlySpan<ushort> Offsets =>
    [
        0x0000, 0x0010, 0x0023, 0x0037, 0x004B, 0x005F, 0x0073, 0x007E, 0x008F, 0x00A1, 0x00B3, 0x00C5,
        0x00D7, 0x00E3, 0x00F0, 0x00FD, 0x010A, 0x0117, 0x0123, 0x0130, 0x013E, 0x014C, 0x015A, 0x0168,
        0x0174, 0x0189, 0x0194, 0x01A0, 0x01AC, 0x01B8, 0x01C4, 0x01D5, 0x01E1, 0x01EE, 0x01FB, 0x0208,
        0x0215, 0x0225, 0x0236, 0x0247, 0x0258, 0x0269, 0x0279, 0x028A, 0x029B, 0x02AC, 0x02BD, 0x02CE,
        0x02E0, 0x02F2, 0x0304, 0x0316, 0x0326, 0x0337, 0x0348, 0x0359, 0x036A, 0x0376, 0x0383, 0x0390,
        0x039D, 0x03AA, 0x03BF, 0x03CE, 0x03DE, 0x03EE, 0x03FE, 0x040E, 0x041C, 0x0427, 0x0433, 0x043F,
        0x044B, 0x0457, 0x0466, 0x0475, 0x0489, 0x049E, 0x04B3, 0x04C8, 0x04DD, 0x04EC, 0x04FC, 0x050B,
        0x051B, 0x052D, 0x0542, 0x0558, 0x056E, 0x0584, 0x059A, 0x05AB, 0x05BD, 0x05CF, 0x05E1, 0x05F3,
        0x0604, 0x0616, 0x0628, 0x063A, 0x064C, 0x065A, 0x066B, 0x067E, 0x0692, 0x06A6, 0x06BA, 0x06CE,
        0x06E2, 0x06F6, 0x070B, 0x0720, 0x0735, 0x074A, 0x075E, 0x0772, 0x0783, 0x0792, 0x07A2, 0x07B2,
        0x07C2, 0x07D2, 0x07E4, 0x07F7, 0x080A, 0x081D, 0x0830, 0x083E, 0x084C, 0x085D, 0x086F, 0x0881,
        0x0893, 0x08A5, 0x08B5, 0x08C6, 0x08D7, 0x08E8, 0x08F9, 0x090B, 0x091D, 0x092B, 0x093B, 0x094C,
        0x0957, 0x0963, 0x096F, 0x097B, 0x0987, 0x0997, 0x09A8, 0x09B9, 0x09CA, 0x09DB, 0x09E6, 0x09F2,
        0x09FE, 0x0A0B, 0x0A19, 0x0A26, 0x0A33, 0x0A40, 0x0A4D, 0x0A5A, 0x0A67, 0x0A74, 0x0A81, 0x0A8E,
        0x0A9A, 0x0AA7, 0x0AB4, 0x0AC1, 0x0ACE, 0x0ADB, 0x0AE8, 0x0AF5, 0x0B02, 0x0B0F, 0x0B1C, 0x0B28,
        0x0B35, 0x0B42, 0x0B4F, 0x0B5C, 0x0B69, 0x0B76, 0x0B83, 0x0B90, 0x0B9D, 0x0BAA, 0x0BB6, 0x0BC3,
        0x0BD0, 0x0BDD, 0x0BEA, 0x0BF7, 0x0C04, 0x0C11, 0x0C1E, 0x0C2B, 0x0C38, 0x0C44, 0x0C51, 0x0C5E,
        0x0C6B, 0x0C78, 0x0C85, 0x0C92, 0x0C9F, 0x0CAC, 0x0CB9, 0x0CC6, 0x0CD2, 0x0CDF, 0x0CEC, 0x0CF9,
        0x0D06, 0x0D13, 0x0D20, 0x0D2D, 0x0D3A, 0x0D47, 0x0D54, 0x0D60, 0x0D6D, 0x0D7A, 0x0D87, 0x0D94,
        0x0DA1, 0x0DAE, 0x0DBB, 0x0DC8, 0x0DD5, 0x0DE2, 0x0DEE, 0x0DFB, 0x0E08, 0x0E15, 0x0E22, 0x0E2F,
        0x0E3C, 0x0E49, 0x0E56, 0x0E63, 0x0E70, 0x0E7C, 0x0E89, 0x0E96, 0x0EA3, 0x0EB0, 0x0EBD, 0x0ECA,
        0x0ED7, 0x0EE4, 0x0EF1, 0x0EFE, 0x0F0A, 0x0F17, 0x0F24, 0x0F31, 0x0F3E, 0x0F50, 0x0F5B, 0x0F67,
        0x0F73, 0x0F80, 0x0F8E, 0x0F9B, 0x0FA8, 0x0FB5, 0x0FC2, 0x0FCF, 0x0FDC, 0x0FE9, 0x0FF6, 0x1003,
        0x100F, 0x101C, 0x1029, 0x1036, 0x1043, 0x1050, 0x105D, 0x106A, 0x1077, 0x1084, 0x1091, 0x109D,
        0x10AA, 0x10B7, 0x10C4, 0x10D1, 0x10DE, 0x10EB, 0x10F8, 0x1105, 0x1112, 0x111F, 0x112B, 0x1138,
        0x1145, 0x1152, 0x115F, 0x116C, 0x1179, 0x1186, 0x1193, 0x11A0, 0x11AD, 0x11B9, 0x11C6, 0x11D3,
        0x11E0, 0x11ED, 0x11FA, 0x1207, 0x1214, 0x1221, 0x122E, 0x123B, 0x1247, 0x1254, 0x1261, 0x126E,
        0x127B, 0x1288, 0x1295, 0x12A2, 0x12AF, 0x12BC, 0x12C9, 0x12D5, 0x12E2, 0x12EF, 0x12FC, 0x1309,
        0x1316, 0x1323, 0x1330, 0x133D, 0x134A, 0x1357, 0x1363, 0x1370, 0x137D, 0x138A, 0x1397, 0x13A4,
        0x13B1, 0x13BE, 0x13CB, 0x13D8, 0x13E5, 0x13F1, 0x13FE, 0x140B, 0x1418, 0x1425, 0x1432, 0x143F,
        0x144C, 0x1459, 0x1466, 0x1473, 0x1482, 0x1492, 0x14A2, 0x14B2, 0x14C2, 0x14D0, 0x14DF, 0x14EE,
        0x14FD, 0x150C, 0x151C, 0x152D, 0x153E, 0x154F, 0x1560, 0x156D, 0x1579, 0x1586, 0x1593, 0x15A0,
        0x15AD, 0x15B9, 0x15C6, 0x15D3, 0x15E0, 0x15ED, 0x15FC, 0x1610, 0x1625, 0x163A, 0x164F, 0x1664,
        0x1674, 0x1687, 0x169B, 0x16AF, 0x16C3, 0x16D7, 0x16E7, 0x16F8, 0x1709, 0x171A, 0x172B, 0x173C,
        0x174C, 0x175D, 0x176E, 0x177F, 0x1790, 0x17A5, 0x17BB, 0x17D1, 0x17E7, 0x17FD, 0x1818, 0x1828,
        0x1839, 0x1849, 0x1859, 0x186A, 0x187B, 0x188C, 0x189D, 0x18AF, 0x18C2, 0x18D5, 0x18E8, 0x18FB,
        0x190F, 0x1922, 0x1936, 0x194A, 0x195E, 0x1972, 0x1987, 0x199C, 0x19B1, 0x19C6, 0x19DC, 0x19F2,
        0x1A08, 0x1A1E, 0x1A30, 0x1A43, 0x1A56, 0x1A69, 0x1A7C, 0x1A87, 0x1A97, 0x1AA3, 0x1AB1, 0x1AC0,
        0x1ACF, 0x1ADE, 0x1AED, 0x1AFA, 0x1B08, 0x1B16, 0x1B24, 0x1B32, 0x1B49, 0x1B5A, 0x1B6D, 0x1B81,
        0x1B95, 0x1BA9, 0x1BBD, 0x1BD0, 0x1BE4, 0x1BF8, 0x1C0C, 0x1C20, 0x1C35, 0x1C4B, 0x1C63, 0x1C79,
        0x1C8F, 0x1CA2, 0x1CB2, 0x1CC2, 0x1CD3, 0x1CE4, 0x1CF5, 0x1D06, 0x1D15, 0x1D27, 0x1D3A, 0x1D4D,
        0x1D60, 0x1D73, 0x1D7E, 0x1D8D, 0x1D9B, 0x1DA7, 0x1DB7, 0x1DC8, 0x1DD9, 0x1DEA, 0x1DFB, 0x1E08,
        0x1E16, 0x1E24, 0x1E32, 0x1E40, 0x1E50, 0x1E61, 0x1E72, 0x1E83, 0x1E94, 0x1EA1, 0x1EAF, 0x1EBD,
        0x1ECB, 0x1ED9, 0x1EED, 0x1EFD, 0x1F0E, 0x1F1F, 0x1F30, 0x1F41, 0x1F55, 0x1F6A, 0x1F7F, 0x1F94,
        0x1FA9, 0x1FBD, 0x1FD2, 0x1FE7, 0x1FFC, 0x2011, 0x2022, 0x2032, 0x2043, 0x2054, 0x2065, 0x2076,
        0x2081, 0x208C, 0x2098, 0x20A4, 0x20B0, 0x20BC, 0x20C7, 0x20D3, 0x20DF, 0x20EB, 0x20F7, 0x2108,
        0x2115, 0x2123, 0x2131, 0x213F, 0x214D, 0x2161, 0x216B, 0x2176, 0x2181, 0x218C, 0x2197, 0x21A7,
        0x21B8, 0x21C9, 0x21DA, 0x21EB, 0x21FB, 0x220C, 0x221D, 0x222E, 0x223F, 0x2251, 0x225E, 0x226C,
        0x227A, 0x2288, 0x2296, 0x22A7, 0x22B6, 0x22C6, 0x22D6, 0x22E6, 0x22F6, 0x2305, 0x2315, 0x2325,
        0x2335, 0x2345, 0x2352, 0x2360, 0x236E, 0x237C, 0x238A, 0x2397, 0x23A5, 0x23B4, 0x23C3, 0x23D2,
        0x23E1, 0x23F1, 0x2402, 0x2413, 0x2424, 0x2435, 0x2445, 0x2456, 0x2467, 0x2478, 0x2489, 0x2499,
        0x24A4, 0x24B0, 0x24BC, 0x24C8, 0x24D4, 0x24E6, 0x24F9, 0x250C, 0x251F, 0x2532, 0x2542, 0x2553,
        0x2564, 0x2575, 0x2586, 0x2590, 0x259B, 0x25A6, 0x25B1, 0x25BC, 0x25C7, 0x25D5, 0x25E4, 0x25F3,
        0x2602, 0x2611, 0x261E, 0x262C, 0x263A, 0x2648, 0x2656, 0x2666, 0x2677, 0x2688, 0x2699, 0x26AA,
        0x26B7, 0x26C7, 0x26D8, 0x26E9, 0x26FA, 0x270B, 0x2719, 0x2728, 0x2736, 0x2746, 0x2756, 0x2762,
        0x276F, 0x277C, 0x2789, 0x2796, 0x27A2, 0x27B3, 0x27C1, 0x27D0, 0x27DE, 0x27EE, 0x27FE, 0x280B,
        0x2819, 0x2827, 0x2835, 0x2843, 0x2854,
    ];

    /// <summary>Gets the name and six hexadecimal RGB digits for each entry.</summary>
    internal static ReadOnlySpan<byte> Entries =>
        """
        aliceblueF0F8FF
        antiquewhiteFAEBD7
        antiquewhite1FFEFDB
        antiquewhite2EEDFCC
        antiquewhite3CDC0B0
        antiquewhite48B8378
        aqua00FFFF
        aquamarine7FFFD4
        aquamarine17FFFD4
        aquamarine276EEC6
        aquamarine366CDAA
        aquamarine4458B74
        azureF0FFFF
        azure1F0FFFF
        azure2E0EEEE
        azure3C1CDCD
        azure4838B8B
        beigeF5F5DC
        bisqueFFE4C4
        bisque1FFE4C4
        bisque2EED5B7
        bisque3CDB79E
        bisque48B7D6B
        black000000
        blanchedalmondFFEBCD
        blue0000FF
        blue10000FF
        blue20000EE
        blue30000CD
        blue400008B
        blueviolet8A2BE2
        brownA52A2A
        brown1FF4040
        brown2EE3B3B
        brown3CD3333
        brown48B2323
        burlywoodDEB887
        burlywood1FFD39B
        burlywood2EEC591
        burlywood3CDAA7D
        burlywood48B7355
        cadetblue5F9EA0
        cadetblue198F5FF
        cadetblue28EE5EE
        cadetblue37AC5CD
        cadetblue453868B
        chartreuse7FFF00
        chartreuse17FFF00
        chartreuse276EE00
        chartreuse366CD00
        chartreuse4458B00
        chocolateD2691E
        chocolate1FF7F24
        chocolate2EE7621
        chocolate3CD661D
        chocolate48B4513
        coralFF7F50
        coral1FF7256
        coral2EE6A50
        coral3CD5B45
        coral48B3E2F
        cornflowerblue6495ED
        cornsilkFFF8DC
        cornsilk1FFF8DC
        cornsilk2EEE8CD
        cornsilk3CDC8B1
        cornsilk48B8878
        crimsonDC143C
        cyan00FFFF
        cyan100FFFF
        cyan200EEEE
        cyan300CDCD
        cyan4008B8B
        darkblue00008B
        darkcyan008B8B
        darkgoldenrodB8860B
        darkgoldenrod1FFB90F
        darkgoldenrod2EEAD0E
        darkgoldenrod3CD950C
        darkgoldenrod48B6508
        darkgrayA9A9A9
        darkgreen006400
        darkgreyA9A9A9
        darkkhakiBDB76B
        darkmagenta8B008B
        darkolivegreen556B2F
        darkolivegreen1CAFF70
        darkolivegreen2BCEE68
        darkolivegreen3A2CD5A
        darkolivegreen46E8B3D
        darkorangeFF8C00
        darkorange1FF7F00
        darkorange2EE7600
        darkorange3CD6600
        darkorange48B4500
        darkorchid9932CC
        darkorchid1BF3EFF
        darkorchid2B23AEE
        darkorchid39A32CD
        darkorchid468228B
        darkred8B0000
        darksalmonE9967A
        darkseagreen8FBC8F
        darkseagreen1C1FFC1
        darkseagreen2B4EEB4
        darkseagreen39BCD9B
        darkseagreen4698B69
        darkslateblue483D8B
        darkslategray2F4F4F
        darkslategray197FFFF
        darkslategray28DEEEE
        darkslategray379CDCD
        darkslategray4528B8B
        darkslategrey2F4F4F
        darkturquoise00CED1
        darkviolet9400D3
        deeppinkFF1493
        deeppink1FF1493
        deeppink2EE1289
        deeppink3CD1076
        deeppink48B0A50
        deepskyblue00BFFF
        deepskyblue100BFFF
        deepskyblue200B2EE
        deepskyblue3009ACD
        deepskyblue400688B
        dimgray696969
        dimgrey696969
        dodgerblue1E90FF
        dodgerblue11E90FF
        dodgerblue21C86EE
        dodgerblue31874CD
        dodgerblue4104E8B
        firebrickB22222
        firebrick1FF3030
        firebrick2EE2C2C
        firebrick3CD2626
        firebrick48B1A1A
        floralwhiteFFFAF0
        forestgreen228B22
        fuchsiaFF00FF
        gainsboroDCDCDC
        ghostwhiteF8F8FF
        goldFFD700
        gold1FFD700
        gold2EEC900
        gold3CDAD00
        gold48B7500
        goldenrodDAA520
        goldenrod1FFC125
        goldenrod2EEB422
        goldenrod3CD9B1D
        goldenrod48B6914
        grayBEBEBE
        gray0000000
        gray1030303
        gray101A1A1A
        gray100FFFFFF
        gray111C1C1C
        gray121F1F1F
        gray13212121
        gray14242424
        gray15262626
        gray16292929
        gray172B2B2B
        gray182E2E2E
        gray19303030
        gray2050505
        gray20333333
        gray21363636
        gray22383838
        gray233B3B3B
        gray243D3D3D
        gray25404040
        gray26424242
        gray27454545
        gray28474747
        gray294A4A4A
        gray3080808
        gray304D4D4D
        gray314F4F4F
        gray32525252
        gray33545454
        gray34575757
        gray35595959
        gray365C5C5C
        gray375E5E5E
        gray38616161
        gray39636363
        gray40A0A0A
        gray40666666
        gray41696969
        gray426B6B6B
        gray436E6E6E
        gray44707070
        gray45737373
        gray46757575
        gray47787878
        gray487A7A7A
        gray497D7D7D
        gray50D0D0D
        gray507F7F7F
        gray51828282
        gray52858585
        gray53878787
        gray548A8A8A
        gray558C8C8C
        gray568F8F8F
        gray57919191
        gray58949494
        gray59969696
        gray60F0F0F
        gray60999999
        gray619C9C9C
        gray629E9E9E
        gray63A1A1A1
        gray64A3A3A3
        gray65A6A6A6
        gray66A8A8A8
        gray67ABABAB
        gray68ADADAD
        gray69B0B0B0
        gray7121212
        gray70B3B3B3
        gray71B5B5B5
        gray72B8B8B8
        gray73BABABA
        gray74BDBDBD
        gray75BFBFBF
        gray76C2C2C2
        gray77C4C4C4
        gray78C7C7C7
        gray79C9C9C9
        gray8141414
        gray80CCCCCC
        gray81CFCFCF
        gray82D1D1D1
        gray83D4D4D4
        gray84D6D6D6
        gray85D9D9D9
        gray86DBDBDB
        gray87DEDEDE
        gray88E0E0E0
        gray89E3E3E3
        gray9171717
        gray90E5E5E5
        gray91E8E8E8
        gray92EBEBEB
        gray93EDEDED
        gray94F0F0F0
        gray95F2F2F2
        gray96F5F5F5
        gray97F7F7F7
        gray98FAFAFA
        gray99FCFCFC
        green00FF00
        green100FF00
        green200EE00
        green300CD00
        green4008B00
        greenyellowADFF2F
        greyBEBEBE
        grey0000000
        grey1030303
        grey101A1A1A
        grey100FFFFFF
        grey111C1C1C
        grey121F1F1F
        grey13212121
        grey14242424
        grey15262626
        grey16292929
        grey172B2B2B
        grey182E2E2E
        grey19303030
        grey2050505
        grey20333333
        grey21363636
        grey22383838
        grey233B3B3B
        grey243D3D3D
        grey25404040
        grey26424242
        grey27454545
        grey28474747
        grey294A4A4A
        grey3080808
        grey304D4D4D
        grey314F4F4F
        grey32525252
        grey33545454
        grey34575757
        grey35595959
        grey365C5C5C
        grey375E5E5E
        grey38616161
        grey39636363
        grey40A0A0A
        grey40666666
        grey41696969
        grey426B6B6B
        grey436E6E6E
        grey44707070
        grey45737373
        grey46757575
        grey47787878
        grey487A7A7A
        grey497D7D7D
        grey50D0D0D
        grey507F7F7F
        grey51828282
        grey52858585
        grey53878787
        grey548A8A8A
        grey558C8C8C
        grey568F8F8F
        grey57919191
        grey58949494
        grey59969696
        grey60F0F0F
        grey60999999
        grey619C9C9C
        grey629E9E9E
        grey63A1A1A1
        grey64A3A3A3
        grey65A6A6A6
        grey66A8A8A8
        grey67ABABAB
        grey68ADADAD
        grey69B0B0B0
        grey7121212
        grey70B3B3B3
        grey71B5B5B5
        grey72B8B8B8
        grey73BABABA
        grey74BDBDBD
        grey75BFBFBF
        grey76C2C2C2
        grey77C4C4C4
        grey78C7C7C7
        grey79C9C9C9
        grey8141414
        grey80CCCCCC
        grey81CFCFCF
        grey82D1D1D1
        grey83D4D4D4
        grey84D6D6D6
        grey85D9D9D9
        grey86DBDBDB
        grey87DEDEDE
        grey88E0E0E0
        grey89E3E3E3
        grey9171717
        grey90E5E5E5
        grey91E8E8E8
        grey92EBEBEB
        grey93EDEDED
        grey94F0F0F0
        grey95F2F2F2
        grey96F5F5F5
        grey97F7F7F7
        grey98FAFAFA
        grey99FCFCFC
        honeydewF0FFF0
        honeydew1F0FFF0
        honeydew2E0EEE0
        honeydew3C1CDC1
        honeydew4838B83
        hotpinkFF69B4
        hotpink1FF6EB4
        hotpink2EE6AA7
        hotpink3CD6090
        hotpink48B3A62
        indianredCD5C5C
        indianred1FF6A6A
        indianred2EE6363
        indianred3CD5555
        indianred48B3A3A
        indigo4B0082
        ivoryFFFFF0
        ivory1FFFFF0
        ivory2EEEEE0
        ivory3CDCDC1
        ivory48B8B83
        khakiF0E68C
        khaki1FFF68F
        khaki2EEE685
        khaki3CDC673
        khaki48B864E
        lavenderE6E6FA
        lavenderblushFFF0F5
        lavenderblush1FFF0F5
        lavenderblush2EEE0E5
        lavenderblush3CDC1C5
        lavenderblush48B8386
        lawngreen7CFC00
        lemonchiffonFFFACD
        lemonchiffon1FFFACD
        lemonchiffon2EEE9BF
        lemonchiffon3CDC9A5
        lemonchiffon48B8970
        lightblueADD8E6
        lightblue1BFEFFF
        lightblue2B2DFEE
        lightblue39AC0CD
        lightblue468838B
        lightcoralF08080
        lightcyanE0FFFF
        lightcyan1E0FFFF
        lightcyan2D1EEEE
        lightcyan3B4CDCD
        lightcyan47A8B8B
        lightgoldenrodEEDD82
        lightgoldenrod1FFEC8B
        lightgoldenrod2EEDC82
        lightgoldenrod3CDBE70
        lightgoldenrod48B814C
        lightgoldenrodyellowFAFAD2
        lightgrayD3D3D3
        lightgreen90EE90
        lightgreyD3D3D3
        lightpinkFFB6C1
        lightpink1FFAEB9
        lightpink2EEA2AD
        lightpink3CD8C95
        lightpink48B5F65
        lightsalmonFFA07A
        lightsalmon1FFA07A
        lightsalmon2EE9572
        lightsalmon3CD8162
        lightsalmon48B5742
        lightseagreen20B2AA
        lightskyblue87CEFA
        lightskyblue1B0E2FF
        lightskyblue2A4D3EE
        lightskyblue38DB6CD
        lightskyblue4607B8B
        lightslateblue8470FF
        lightslategray778899
        lightslategrey778899
        lightsteelblueB0C4DE
        lightsteelblue1CAE1FF
        lightsteelblue2BCD2EE
        lightsteelblue3A2B5CD
        lightsteelblue46E7B8B
        lightyellowFFFFE0
        lightyellow1FFFFE0
        lightyellow2EEEED1
        lightyellow3CDCDB4
        lightyellow48B8B7A
        lime00FF00
        limegreen32CD32
        linenFAF0E6
        magentaFF00FF
        magenta1FF00FF
        magenta2EE00EE
        magenta3CD00CD
        magenta48B008B
        maroonB03060
        maroon1FF34B3
        maroon2EE30A7
        maroon3CD2990
        maroon48B1C62
        mediumaquamarine66CDAA
        mediumblue0000CD
        mediumorchidBA55D3
        mediumorchid1E066FF
        mediumorchid2D15FEE
        mediumorchid3B452CD
        mediumorchid47A378B
        mediumpurple9370DB
        mediumpurple1AB82FF
        mediumpurple29F79EE
        mediumpurple38968CD
        mediumpurple45D478B
        mediumseagreen3CB371
        mediumslateblue7B68EE
        mediumspringgreen00FA9A
        mediumturquoise48D1CC
        mediumvioletredC71585
        midnightblue191970
        mintcreamF5FFFA
        mistyroseFFE4E1
        mistyrose1FFE4E1
        mistyrose2EED5D2
        mistyrose3CDB7B5
        mistyrose48B7D7B
        moccasinFFE4B5
        navajowhiteFFDEAD
        navajowhite1FFDEAD
        navajowhite2EECFA1
        navajowhite3CDB38B
        navajowhite48B795E
        navy000080
        navyblue000080
        oldlaceFDF5E6
        olive808000
        olivedrab6B8E23
        olivedrab1C0FF3E
        olivedrab2B3EE3A
        olivedrab39ACD32
        olivedrab4698B22
        orangeFFA500
        orange1FFA500
        orange2EE9A00
        orange3CD8500
        orange48B5A00
        orangeredFF4500
        orangered1FF4500
        orangered2EE4000
        orangered3CD3700
        orangered48B2500
        orchidDA70D6
        orchid1FF83FA
        orchid2EE7AE9
        orchid3CD69C9
        orchid48B4789
        palegoldenrodEEE8AA
        palegreen98FB98
        palegreen19AFF9A
        palegreen290EE90
        palegreen37CCD7C
        palegreen4548B54
        paleturquoiseAFEEEE
        paleturquoise1BBFFFF
        paleturquoise2AEEEEE
        paleturquoise396CDCD
        paleturquoise4668B8B
        palevioletredDB7093
        palevioletred1FF82AB
        palevioletred2EE799F
        palevioletred3CD6889
        palevioletred48B475D
        papayawhipFFEFD5
        peachpuffFFDAB9
        peachpuff1FFDAB9
        peachpuff2EECBAD
        peachpuff3CDAF95
        peachpuff48B7765
        peruCD853F
        pinkFFC0CB
        pink1FFB5C5
        pink2EEA9B8
        pink3CD919E
        pink48B636C
        plumDDA0DD
        plum1FFBBFF
        plum2EEAEEE
        plum3CD96CD
        plum48B668B
        powderblueB0E0E6
        purpleA020F0
        purple19B30FF
        purple2912CEE
        purple37D26CD
        purple4551A8B
        rebeccapurple663399
        redFF0000
        red1FF0000
        red2EE0000
        red3CD0000
        red48B0000
        rosybrownBC8F8F
        rosybrown1FFC1C1
        rosybrown2EEB4B4
        rosybrown3CD9B9B
        rosybrown48B6969
        royalblue4169E1
        royalblue14876FF
        royalblue2436EEE
        royalblue33A5FCD
        royalblue427408B
        saddlebrown8B4513
        salmonFA8072
        salmon1FF8C69
        salmon2EE8262
        salmon3CD7054
        salmon48B4C39
        sandybrownF4A460
        seagreen2E8B57
        seagreen154FF9F
        seagreen24EEE94
        seagreen343CD80
        seagreen42E8B57
        seashellFFF5EE
        seashell1FFF5EE
        seashell2EEE5DE
        seashell3CDC5BF
        seashell48B8682
        siennaA0522D
        sienna1FF8247
        sienna2EE7942
        sienna3CD6839
        sienna48B4726
        silverC0C0C0
        skyblue87CEEB
        skyblue187CEFF
        skyblue27EC0EE
        skyblue36CA6CD
        skyblue44A708B
        slateblue6A5ACD
        slateblue1836FFF
        slateblue27A67EE
        slateblue36959CD
        slateblue4473C8B
        slategray708090
        slategray1C6E2FF
        slategray2B9D3EE
        slategray39FB6CD
        slategray46C7B8B
        slategrey708090
        snowFFFAFA
        snow1FFFAFA
        snow2EEE9E9
        snow3CDC9C9
        snow48B8989
        springgreen00FF7F
        springgreen100FF7F
        springgreen200EE76
        springgreen300CD66
        springgreen4008B45
        steelblue4682B4
        steelblue163B8FF
        steelblue25CACEE
        steelblue34F94CD
        steelblue436648B
        tanD2B48C
        tan1FFA54F
        tan2EE9A49
        tan3CD853F
        tan48B5A2B
        teal008080
        thistleD8BFD8
        thistle1FFE1FF
        thistle2EED2EE
        thistle3CDB5CD
        thistle48B7B8B
        tomatoFF6347
        tomato1FF6347
        tomato2EE5C42
        tomato3CD4F39
        tomato48B3626
        turquoise40E0D0
        turquoise100F5FF
        turquoise200E5EE
        turquoise300C5CD
        turquoise400868B
        violetEE82EE
        violetredD02090
        violetred1FF3E96
        violetred2EE3A8C
        violetred3CD3278
        violetred48B2252
        webgray808080
        webgreen008000
        webgrey808080
        webmaroon800000
        webpurple800080
        wheatF5DEB3
        wheat1FFE7BA
        wheat2EED8AE
        wheat3CDBA96
        wheat48B7E66
        whiteFFFFFF
        whitesmokeF5F5F5
        x11grayBEBEBE
        x11green00FF00
        x11greyBEBEBE
        x11maroonB03060
        x11purpleA020F0
        yellowFFFF00
        yellow1FFFF00
        yellow2EEEE00
        yellow3CDCD00
        yellow48B8B00
        yellowgreen9ACD32
        """u8;
}
