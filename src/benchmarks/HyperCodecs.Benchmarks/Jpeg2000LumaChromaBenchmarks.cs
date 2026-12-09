// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native-precision YCC row conversion and public JP2 and JPX decoding.</summary>
public class Jpeg2000LumaChromaBenchmarks
{
    /// <summary>The row width, including a scalar tail.</summary>
    private const int Width = 1921;

    /// <summary>The number of rows converted per invocation.</summary>
    private const int Height = 16;

    /// <summary>The index of red chroma.</summary>
    private const int ChromaRed = Jpeg2000Header.ColorComponents - 1;

    /// <summary>The logical alpha channel in extended inputs.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The caller-owned output row or RGBA raster.</summary>
    private readonly byte[] _destination = new byte[Width * Height * ImageSize.PixelBytes];

    /// <summary>The caller-owned opacity row.</summary>
    private readonly byte[] _alpha = new byte[Width];

    /// <summary>The direct, full-range eight-bit case.</summary>
    private Input _direct = new([], [], default, []);

    /// <summary>A sixteen-bit case that must not quantize before conversion.</summary>
    private Input _wide = new([], [], default, []);

    /// <summary>A sixteen-bit case with 4:2:0 sampling.</summary>
    private Input _coarse = new([], [], default, []);

    /// <summary>An extended-gamut case with a separate opacity channel.</summary>
    private Input _extended = new([], [], default, []);

    /// <summary>Prepares independently specified sample planes and their sYCC or e-sYCC file declarations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Half = 2;
        _direct = Prepare(Jpeg2000SamplePrecision.ByteBits, 1, false);
        _wide = Prepare(Jpeg2000SamplePrecision.MaximumNativeBits, 1, false);
        _coarse = Prepare(Jpeg2000SamplePrecision.MaximumNativeBits, Half, false);
        _extended = Prepare(Jpeg2000SamplePrecision.MaximumNativeBits, 1, true);
    }

    /// <summary>Writes direct eight-bit sYCC rows without alpha.</summary>
    /// <returns>A sample-derived value.</returns>
    [Benchmark]
    public int ConvertDirectSycc() => Convert(_direct, Jpeg2000ColorSpace.Sycc, false);

    /// <summary>Writes sixteen-bit sYCC rows using the wide inverse matrix.</summary>
    /// <returns>A sample-derived value.</returns>
    [Benchmark]
    public int ConvertWideSycc() => Convert(_wide, Jpeg2000ColorSpace.Sycc, false);

    /// <summary>Resamples both chroma planes and writes eight-bit RGB rows.</summary>
    /// <returns>A sample-derived value.</returns>
    [Benchmark]
    public int ConvertSubsampledSycc() => Convert(_coarse, Jpeg2000ColorSpace.Sycc, false);

    /// <summary>Removes associated opacity before converting extended-gamut YCC and emits a separate mask.</summary>
    /// <returns>A sample-derived value.</returns>
    [Benchmark]
    public int ConvertAssociatedExtendedSycc() => Convert(_extended, Jpeg2000ColorSpace.ExtendedSycc, true);

    /// <summary>Decodes a complete subsampled native sYCC JP2 through the image registry.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeSubsampledSyccJp2() => ImageDecoders.Decode(_coarse.File, _destination, CancellationToken.None);

    /// <summary>Decodes a complete native e-sYCC JPX with associated opacity into straight RGBA.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeAssociatedExtendedSyccJpx() => ImageDecoders.Decode(_extended.File, _destination, CancellationToken.None);

    /// <summary>Creates a complete legal file and its caller-owned native sample planes.</summary>
    /// <param name="depth">The encoded sample depth.</param>
    /// <param name="spacing">The sampling grid spacing of each chroma plane.</param>
    /// <param name="extended">Whether to encode e-sYCC and associated opacity.</param>
    /// <returns>The ready-to-convert input.</returns>
    private static Input Prepare(int depth, int spacing, bool extended)
    {
        var size = new ImageSize(Width, Height);
        var count = extended ? ImageSize.PixelBytes : Jpeg2000Header.ColorComponents;
        var planes = new Jpeg2000ComponentPlane[count];
        var length = 0;
        for (var index = 0; index < count; index++)
        {
            var step = index is 0 or Alpha ? 1 : spacing;
            var planeSize = new ImageSize(1 + ((Width - 1) / step), 1 + ((Height - 1) / step));
            planes[index] = new(planeSize, length, 0, 0, step, step, new(depth, false));
            length += planeSize.Width * planeSize.Height;
        }

        var samples = new int[length];
        FillSamples(samples, depth);
        var file = new ArrayBufferWriter<byte>();
        var token = CancellationToken.None;
        var options = Jpeg2000EncodingOptions.Default;
        if (extended)
        {
            Jpeg2000Encoder.EncodePlanarJpx(samples, size, planes, options, new(Jpeg2000ColorSpace.ExtendedSycc, Jpeg2000AlphaAssociation.Premultiplied, default), file, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePlanarJp2(samples, size, planes, options, new(Jpeg2000ColorSpace.Sycc, default, default), file, token);
        }

        var layout = Jpeg2000Decoder.GetPlanarInformation(file.WrittenSpan, planes, token);
        return new(file.WrittenSpan.ToArray(), planes, layout, samples);
    }

    /// <summary>Varies the native magnitudes with a deterministic wraparound pattern.</summary>
    /// <param name="samples">The buffer holding all planes.</param>
    /// <param name="depth">The maximum native precision.</param>
    private static void FillSamples(Span<int> samples, int depth)
    {
        const int Factor = 137;
        var mask = (1 << depth) - 1;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (index * Factor) & mask;
        }
    }

    /// <summary>Converts every scanline into reused destination memory.</summary>
    /// <param name="input">The decoded sample planes and original metadata.</param>
    /// <param name="space">The inverse matrix to apply.</param>
    /// <param name="premultiplied">Whether the data has associated alpha.</param>
    /// <returns>A sum of converted samples.</returns>
    private int Convert(Input input, Jpeg2000ColorSpace space, bool premultiplied)
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(input.File, token);
        var rows = Jpeg2000SampleRows.Create(metadata, input.Layout, input.Planes, input.Samples, [], token);
        var lumaChroma = new Jpeg2000LumaChromaLayout(space, 0, 1, ChromaRed);
        var sum = 0;
        for (var y = 0; y < Height; y++)
        {
            if (premultiplied)
            {
                rows.CopyLumaChromaRowAsRedGreenBlue(y, lumaChroma, _destination, Alpha, true, _alpha, token);
            }
            else
            {
                rows.CopyLumaChromaRowAsRedGreenBlue(y, lumaChroma, _destination, token);
            }

            sum += _destination[y];
        }

        return sum;
    }

    /// <summary>Stores the native rows and the file metadata used to interpret them.</summary>
    /// <param name="File">The original JPEG 2000 wrapper and codestream.</param>
    /// <param name="Planes">The component descriptions.</param>
    /// <param name="Layout">The reference grid and buffer size.</param>
    /// <param name="Samples">The native samples.</param>
    private sealed record Input(byte[] File, Jpeg2000ComponentPlane[] Planes, Jpeg2000PlanarInformation Layout, int[] Samples);
}
