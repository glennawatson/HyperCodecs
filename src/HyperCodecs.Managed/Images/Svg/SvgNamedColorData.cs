// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The sRGB keywords from CSS Color 4, sections 6.1 and 6.3, ordered by length and then by name.</summary>
internal static class SvgNamedColorData
{
    /// <summary>Gets the first colour row of each name length and the end of the last group.</summary>
    internal static ReadOnlySpan<ushort> Rows =>
    [
        0x0000, 0x0000, 0x0000, 0x0000, 0x0002, 0x000F, 0x001B, 0x0027,
        0x0031, 0x003C, 0x005A, 0x006A, 0x0076, 0x007D, 0x0088, 0x008F,
        0x0092, 0x0093, 0x0094, 0x0094, 0x0094, 0x0095,
    ];

    /// <summary>Gets the UTF-8 byte offset of the first name of each length.</summary>
    internal static ReadOnlySpan<ushort> Offsets =>
    [
        0x0000, 0x0000, 0x0000, 0x0000, 0x0008, 0x0049, 0x0091, 0x00E5,
        0x0135, 0x0198, 0x02C4, 0x0374, 0x0404, 0x045F, 0x04F9, 0x0562,
        0x0592, 0x05A3, 0x05B5, 0x05B5, 0x05B5, 0x05CA,
    ];

    /// <summary>Gets the packed non-premultiplied RGBA values in row order.</summary>
    internal static ReadOnlySpan<uint> Values =>
    [
        0xFF0000FF, 0xD2B48CFF, 0x00FFFFFF, 0x0000FFFF, 0x00FFFFFF, 0xFFD700FF, 0x808080FF, 0x808080FF,
        0x00FF00FF, 0x000080FF, 0xCD853FFF, 0xFFC0CBFF, 0xDDA0DDFF, 0xFFFAFAFF, 0x008080FF, 0xF0FFFFFF,
        0xF5F5DCFF, 0x000000FF, 0xA52A2AFF, 0xFF7F50FF, 0x008000FF, 0xFFFFF0FF, 0xF0E68CFF, 0xFAF0E6FF,
        0x808000FF, 0xF5DEB3FF, 0xFFFFFFFF, 0xFFE4C4FF, 0x4B0082FF, 0x800000FF, 0xFFA500FF, 0xDA70D6FF,
        0x800080FF, 0xFA8072FF, 0xA0522DFF, 0xC0C0C0FF, 0xFF6347FF, 0xEE82EEFF, 0xFFFF00FF, 0xDC143CFF,
        0x8B0000FF, 0x696969FF, 0x696969FF, 0xFF00FFFF, 0xFF69B4FF, 0xFF00FFFF, 0xFDF5E6FF, 0x87CEEBFF,
        0xD8BFD8FF, 0xFFF8DCFF, 0x00008BFF, 0x008B8BFF, 0xA9A9A9FF, 0xA9A9A9FF, 0xFF1493FF, 0xF0FFF0FF,
        0xE6E6FAFF, 0xFFE4B5FF, 0x2E8B57FF, 0xFFF5EEFF, 0xF0F8FFFF, 0xDEB887FF, 0x5F9EA0FF, 0xD2691EFF,
        0x006400FF, 0xBDB76BFF, 0xB22222FF, 0xDCDCDCFF, 0xDAA520FF, 0xCD5C5CFF, 0x7CFC00FF, 0xADD8E6FF,
        0xE0FFFFFF, 0xD3D3D3FF, 0xD3D3D3FF, 0xFFB6C1FF, 0x32CD32FF, 0xF5FFFAFF, 0xFFE4E1FF, 0x6B8E23FF,
        0xFF4500FF, 0x98FB98FF, 0xFFDAB9FF, 0xBC8F8FFF, 0x4169E1FF, 0x6A5ACDFF, 0x708090FF, 0x708090FF,
        0x4682B4FF, 0x40E0D0FF, 0x7FFFD4FF, 0x8A2BE2FF, 0x7FFF00FF, 0xFF8C00FF, 0x9932CCFF, 0xE9967AFF,
        0x9400D3FF, 0x1E90FFFF, 0xF8F8FFFF, 0xF08080FF, 0x90EE90FF, 0x0000CDFF, 0xFFEFD5FF, 0xB0E0E6FF,
        0xF4A460FF, 0xF5F5F5FF, 0x8B008BFF, 0x00BFFFFF, 0xFFFAF0FF, 0x228B22FF, 0xADFF2FFF, 0xFFA07AFF,
        0xFFFFE0FF, 0xFFDEADFF, 0x8B4513FF, 0x00FF7FFF, 0x00000000, 0x9ACD32FF, 0xFAEBD7FF, 0x8FBC8FFF,
        0xFFFACDFF, 0x87CEFAFF, 0xBA55D3FF, 0x9370DBFF, 0x191970FF, 0xB8860BFF, 0x483D8BFF, 0x2F4F4FFF,
        0x2F4F4FFF, 0x00CED1FF, 0xFFF0F5FF, 0x20B2AAFF, 0xEEE8AAFF, 0xAFEEEEFF, 0xDB7093FF, 0x663399FF,
        0xFFEBCDFF, 0x6495EDFF, 0x556B2FFF, 0x778899FF, 0x778899FF, 0xB0C4DEFF, 0x3CB371FF, 0x7B68EEFF,
        0x48D1CCFF, 0xC71585FF, 0x66CDAAFF, 0x00FA9AFF, 0xFAFAD2FF,
    ];

    /// <summary>Gets the ASCII names, separated by line feeds.</summary>
    internal static ReadOnlySpan<byte> Names =>
        """
        red
        tan
        aqua
        blue
        cyan
        gold
        gray
        grey
        lime
        navy
        peru
        pink
        plum
        snow
        teal
        azure
        beige
        black
        brown
        coral
        green
        ivory
        khaki
        linen
        olive
        wheat
        white
        bisque
        indigo
        maroon
        orange
        orchid
        purple
        salmon
        sienna
        silver
        tomato
        violet
        yellow
        crimson
        darkred
        dimgray
        dimgrey
        fuchsia
        hotpink
        magenta
        oldlace
        skyblue
        thistle
        cornsilk
        darkblue
        darkcyan
        darkgray
        darkgrey
        deeppink
        honeydew
        lavender
        moccasin
        seagreen
        seashell
        aliceblue
        burlywood
        cadetblue
        chocolate
        darkgreen
        darkkhaki
        firebrick
        gainsboro
        goldenrod
        indianred
        lawngreen
        lightblue
        lightcyan
        lightgray
        lightgrey
        lightpink
        limegreen
        mintcream
        mistyrose
        olivedrab
        orangered
        palegreen
        peachpuff
        rosybrown
        royalblue
        slateblue
        slategray
        slategrey
        steelblue
        turquoise
        aquamarine
        blueviolet
        chartreuse
        darkorange
        darkorchid
        darksalmon
        darkviolet
        dodgerblue
        ghostwhite
        lightcoral
        lightgreen
        mediumblue
        papayawhip
        powderblue
        sandybrown
        whitesmoke
        darkmagenta
        deepskyblue
        floralwhite
        forestgreen
        greenyellow
        lightsalmon
        lightyellow
        navajowhite
        saddlebrown
        springgreen
        transparent
        yellowgreen
        antiquewhite
        darkseagreen
        lemonchiffon
        lightskyblue
        mediumorchid
        mediumpurple
        midnightblue
        darkgoldenrod
        darkslateblue
        darkslategray
        darkslategrey
        darkturquoise
        lavenderblush
        lightseagreen
        palegoldenrod
        paleturquoise
        palevioletred
        rebeccapurple
        blanchedalmond
        cornflowerblue
        darkolivegreen
        lightslategray
        lightslategrey
        lightsteelblue
        mediumseagreen
        mediumslateblue
        mediumturquoise
        mediumvioletred
        mediumaquamarine
        mediumspringgreen
        lightgoldenrodyellow
        """u8;
}
