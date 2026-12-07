// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>Checks dimensions and derives YUV4MPEG2 plane sizes.</summary>
internal static class Yuv4Mpeg2Geometry
{
    /// <summary>The sampling factor of a half-size axis.</summary>
    private const int Half = 2;

    /// <summary>The horizontal sampling factor of a 4:1:1 chroma plane.</summary>
    private const int Quarter = 4;

    /// <summary>The two fields in an interlaced frame.</summary>
    private const int Fields = 2;

    /// <summary>Gets the exact plane dimensions and metadata tags for a stream.</summary>
    /// <param name="format">The dimensions and sample format.</param>
    /// <returns>The layout the writer can emit without padding.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The format does not have representable plane dimensions, chroma, or field order.</exception>
    internal static Yuv4Mpeg2Layout GetLayout(in Yuv4Mpeg2Format format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.Width, nameof(format));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.Height, nameof(format));

        // yuv4mpeg(5), GRAMMAR (C/I tags) and NOTES ON IMAGE DATA (plane sizes).
        var sampling = GetSampling(format.Chroma);
        var fieldOrder = GetFieldOrder(format.Interlace);
        ArgumentOutOfRangeException.ThrowIfNotEqual(format.Width % sampling.Horizontal, 0, nameof(format));
        ArgumentOutOfRangeException.ThrowIfNotEqual(format.Height % (sampling.Vertical * fieldOrder.FieldCount), 0, nameof(format));

        var luma = (long)format.Width * format.Height;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(luma, (long)int.MaxValue, nameof(format));
        var lumaLength = (int)luma;
        var chromaLength = sampling.HasChroma ? lumaLength / (sampling.Horizontal * sampling.Vertical) : 0;
        return new(sampling.Tag, fieldOrder.Tag, lumaLength, chromaLength, sampling.HasAlpha ? lumaLength : 0);
    }

    /// <summary>Gets the chroma plane factors and wire token for a declared mode.</summary>
    /// <param name="chroma">The stream chroma mode.</param>
    /// <returns>The chroma token, sampling factors and plane presence.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not defined.</exception>
    private static Sampling GetSampling(Yuv4Mpeg2Chroma chroma) => chroma switch
    {
        Yuv4Mpeg2Chroma.Yuv420Jpeg => new("420jpeg", Half, Half, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv420Mpeg2 => new("420mpeg2", Half, Half, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv420PalDv => new("420paldv", Half, Half, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv411 => new("411", Quarter, 1, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv422 => new("422", Half, 1, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv444 => new("444", 1, 1, HasChroma: true, HasAlpha: false),
        Yuv4Mpeg2Chroma.Yuv444Alpha => new("444alpha", 1, 1, HasChroma: true, HasAlpha: true),
        Yuv4Mpeg2Chroma.Monochrome => new("mono", 1, 1, HasChroma: false, HasAlpha: false),
        _ => throw new ArgumentOutOfRangeException(nameof(chroma), chroma, "The YUV4MPEG2 chroma mode is not defined."),
    };

    /// <summary>Gets the field order token and field count.</summary>
    /// <param name="interlace">The stream interlacing mode.</param>
    /// <returns>The token and the number of fields within each frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not defined.</exception>
    private static FieldOrder GetFieldOrder(Yuv4Mpeg2Interlace interlace) => interlace switch
    {
        Yuv4Mpeg2Interlace.Unknown => new("?", 1),
        Yuv4Mpeg2Interlace.Progressive => new("p", 1),
        Yuv4Mpeg2Interlace.TopFieldFirst => new("t", Fields),
        Yuv4Mpeg2Interlace.BottomFieldFirst => new("b", Fields),
        _ => throw new ArgumentOutOfRangeException(nameof(interlace), interlace, "The YUV4MPEG2 field order is not defined."),
    };

    /// <summary>The payload geometry for a declared chroma token.</summary>
    /// <param name="Tag">The chroma token value.</param>
    /// <param name="Horizontal">The horizontal chroma sampling factor.</param>
    /// <param name="Vertical">The vertical chroma sampling factor.</param>
    /// <param name="HasChroma">Whether two chroma planes follow luma.</param>
    /// <param name="HasAlpha">Whether an alpha plane follows chroma.</param>
    private readonly record struct Sampling(string Tag, int Horizontal, int Vertical, bool HasChroma, bool HasAlpha);

    /// <summary>The presentation tag and field count in its frame.</summary>
    /// <param name="Tag">The interlace token value.</param>
    /// <param name="FieldCount">The number of fields per frame.</param>
    private readonly record struct FieldOrder(string Tag, int FieldCount);
}
