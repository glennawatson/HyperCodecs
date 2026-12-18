// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The coefficient workspace and geometry for one JPEG XS precinct.</summary>
internal readonly ref struct JpegXsPrecinct
{
    /// <summary>The destination coefficient planes.</summary>
    private readonly Span<int> _planes;

    /// <summary>The precinct row within the picture.</summary>
    private readonly int _row;

    /// <summary>Initializes a new instance of the <see cref="JpegXsPrecinct"/> struct.</summary>
    /// <param name="picture">The picture parameters.</param>
    /// <param name="bands">The subband rectangles for one component.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="row">The precinct row within the picture.</param>
    internal JpegXsPrecinct(scoped in JpegXsPicture picture, ReadOnlySpan<JpegXsBand> bands, Span<int> planes, int row)
    {
        Picture = picture;
        Bands = bands;
        _planes = planes;
        _row = row;
    }

    /// <summary>Gets the picture parameters.</summary>
    internal JpegXsPicture Picture { get; }

    /// <summary>Gets the subband rectangles for one component.</summary>
    internal ReadOnlySpan<JpegXsBand> Bands { get; }

    /// <summary>Finds the row within a subband.</summary>
    /// <param name="band">The subband number.</param>
    /// <param name="line">The line within the precinct.</param>
    /// <returns>The subband row.</returns>
    internal int LineIndex(int band, int line) => (_row * Bands[band].RowsPerPrecinct) + line;

    /// <summary>Gets the destination span of a subband row.</summary>
    /// <param name="band">The subband rectangle.</param>
    /// <param name="row">The row within the subband.</param>
    /// <param name="component">The component number.</param>
    /// <returns>The destination coefficients.</returns>
    internal Span<int> GetRow(JpegXsBand band, int row, int component)
    {
        var width = Picture.Size.Width;
        var offset = (component * width * Picture.Size.Height) + ((band.Y + row) * width) + band.X;
        return _planes.Slice(offset, band.Width);
    }
}
