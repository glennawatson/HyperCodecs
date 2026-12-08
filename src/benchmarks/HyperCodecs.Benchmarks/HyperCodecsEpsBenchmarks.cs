// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures managed EPS rendering and hexadecimal preview decoding into reusable output storage.</summary>
public class HyperCodecsEpsBenchmarks
{
    /// <summary>The side of the square preview and artwork raster.</summary>
    private const int Side = 64;

    /// <summary>The common dimensions for both workloads.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The caller-owned packed RGBA8 output.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The hexadecimal grayscale preview generated during setup.</summary>
    private byte[] _preview = [];

    /// <summary>Gets artwork whose overlapping paths use curves and literal paint operators.</summary>
    private static ReadOnlySpan<byte> Artwork =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: 0 0 64 64
        %%EndComments
        0.8 0.4 0.1 setrgbcolor
        1 1 44 38 rectfill
        0.2 0.5 0.8 setrgbcolor
        newpath
        4 4 moveto 8 60 52 12 60 60 curveto 8 60 lineto closepath fill
        %%EOF
        """u8;

    /// <summary>Builds a complete EPSI preview outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int DigitsPerByte = 2;
        const int LineLength = 1 + (Side * DigitsPerByte) + 1;
        var header = "%!PS-Adobe-3.0 EPSF-3.0\n%%BoundingBox: 0 0 64 64\n%%EndComments\n%%BeginPreview: 64 64 8 64\n"u8;
        var footer = "%%EndPreview\n%%EOF\n"u8;
        _preview = new byte[header.Length + (Side * LineLength) + footer.Length];
        header.CopyTo(_preview);
        var rows = _preview.AsSpan(header.Length);
        for (var y = 0; y < Side; y++)
        {
            var row = rows.Slice(y * LineLength, LineLength);
            row[0] = (byte)'%';
            row[1..^1].Fill((y & 1) == 0 ? (byte)'A' : (byte)'5');
            row[^1] = (byte)'\n';
        }

        footer.CopyTo(rows[(Side * LineLength)..]);
    }

    /// <summary>Decodes the embedded grayscale preview.</summary>
    /// <returns>The first grayscale component.</returns>
    [Benchmark]
    public byte DecodeEpsi()
    {
        _ = EpsImages.Decode(_preview, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Interprets the supported PostScript drawing commands and rasterizes their geometry.</summary>
    /// <returns>The red channel of the pixel at the centre of the image.</returns>
    [Benchmark]
    public byte RenderEps()
    {
        EpsImages.Render(Artwork, Size, _pixels, CancellationToken.None);
        const int Middle = Side / sizeof(ushort);
        return _pixels[((Middle * Side) + Middle) * ImageSize.PixelBytes];
    }
}
