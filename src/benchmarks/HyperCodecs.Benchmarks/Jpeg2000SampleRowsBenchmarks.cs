// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures row output from warmed JPEG 2000 component planes, as used when rendering a PDF image.</summary>
public class Jpeg2000SampleRowsBenchmarks
{
    /// <summary>The scanline width, including a scalar tail.</summary>
    private const int Width = 1921;

    /// <summary>The number of prepared scanlines per invocation.</summary>
    private const int Height = 16;

    /// <summary>The index of opacity in the four-channel input.</summary>
    private const int Alpha = 3;

    /// <summary>The caller's interleaved destination row.</summary>
    private readonly byte[] _color = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The caller's separate mask row.</summary>
    private readonly byte[] _alpha = new byte[Width];

    /// <summary>The caller's reusable storage for 256 entries in each of the three palette columns.</summary>
    private readonly long[] _palette = new long[(byte.MaxValue + 1) * Jpeg2000Header.ColorComponents];

    /// <summary>The grayscale codestream.</summary>
    private RowInput _gray = new([], [], default, []);

    /// <summary>The four-channel source with eight-bit samples.</summary>
    private RowInput _byteColor = new([], [], default, []);

    /// <summary>The four-channel source with sixteen-bit samples.</summary>
    private RowInput _wideColor = new([], [], default, []);

    /// <summary>The indexed source.</summary>
    private RowInput _indexed = new([], [], default, []);

    /// <summary>The source with two independently sampled components.</summary>
    private RowInput _subsampled = new([], [], default, []);

    /// <summary>The JPX source with a chroma key.</summary>
    private RowInput _keyed = new([], [], default, []);

    /// <summary>Builds the original codestreams and reconstructs their planar samples outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int ChromaSpacing = 2;
        _gray = Prepare(1, Jpeg2000SamplePrecision.ByteBits, 1);
        _byteColor = Prepare(ImageSize.PixelBytes, Jpeg2000SamplePrecision.ByteBits, 1);
        _wideColor = Prepare(ImageSize.PixelBytes, Jpeg2000SamplePrecision.MaximumNativeBits, 1);
        _indexed = _gray with { Source = Jpeg2000MetadataBenchmarks.MakeIndexed(_gray.Source) };
        _subsampled = Prepare(Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits, ChromaSpacing);
        _keyed = _byteColor with { Source = MakeKeyed(_byteColor.Source) };
    }

    /// <summary>Copies reference-grid grayscale rows without a mask.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyGray() => Copy(_gray, [0], false, false);

    /// <summary>Packs three eight-bit channels and writes a separate opacity row.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyRedGreenBlueAndOpacity() => Copy(_byteColor, [0, 1, 0x02], true, false);

    /// <summary>Packs four native channels as bytes without interpreting the colour space.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyFourChannels() => Copy(_byteColor, [0, 1, 0x02, 0x03], false, false);

    /// <summary>Divides associated opacity at sixteen-bit precision and writes straight byte rows.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyDeepPremultiplied() => Copy(_wideColor, [0, 1, 0x02], true, true);

    /// <summary>Expands the file's byte palette once and writes its three mapped channels.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyIndexed() => Copy(_indexed, [0, 1, 0x02], false, false);

    /// <summary>Maps a full-resolution first plane and two quarter-size planes to ordered byte rows.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopySubsampled() => Copy(_subsampled, [0, 1, 0x02], false, false);

    /// <summary>Clips native sixteen-bit indices to bytes for an external colour table.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyExternalIndices()
    {
        var rows = ReadRows(_wideColor);
        var sum = 0;
        for (var y = 0; y < Height; y++)
        {
            rows.CopyIndexRow(y, 0, _alpha, CancellationToken.None);
            sum += _alpha[y];
        }

        return sum;
    }

    /// <summary>Compares four native logical channels and writes the chroma-key opacity row.</summary>
    /// <returns>A sum of the written samples.</returns>
    [Benchmark]
    public int CopyChromaKey()
    {
        var rows = ReadRows(_keyed);
        var sum = 0;
        for (var y = 0; y < Height; y++)
        {
            rows.CopyChromaKeyMask(y, _alpha, CancellationToken.None);
            sum += _alpha[y];
        }

        return sum;
    }

    /// <summary>Writes one JPX layer with an original four-channel chroma key.</summary>
    /// <param name="raw">The four native channels used by the layer.</param>
    /// <returns>The completed JPX file.</returns>
    private static byte[] MakeKeyed(ReadOnlySpan<byte> raw)
    {
        var layer = new ArrayBufferWriter<byte>();
        Jpeg2000MetadataBenchmarks.WriteBox(layer, "opct"u8, [0x02, ImageSize.PixelBytes, 0, 0, 0, 0]);
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jpeg2000MetadataBenchmarks.WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        Jpeg2000MetadataBenchmarks.WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        Jpeg2000MetadataBenchmarks.WriteBox(output, "jplh"u8, layer.WrittenSpan);
        Jpeg2000MetadataBenchmarks.WriteBox(output, "jp2c"u8, raw);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Creates the encoded metadata and retained native planes for one case.</summary>
    /// <param name="channels">The number of component planes.</param>
    /// <param name="depth">The native component precision.</param>
    /// <param name="spacing">The sample spacing to use after the first plane.</param>
    /// <returns>The original metadata and reconstructed samples.</returns>
    private static RowInput Prepare(int channels, int depth, int spacing)
    {
        const int Multiplier = 137;
        var size = new ImageSize(Width, Height);
        var planes = new Jpeg2000ComponentPlane[channels];
        var count = 0;
        for (var index = 0; index < channels; index++)
        {
            var step = index == 0 ? 1 : spacing;
            var planeSize = new ImageSize(1 + ((Width - 1) / step), 1 + ((Height - 1) / step));
            planes[index] = new(planeSize, count, 0, 0, step, step, new(depth, false));
            count += planeSize.Width * planeSize.Height;
        }

        var samples = new int[count];
        var maximum = (1 << depth) - 1;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (index * Multiplier) & maximum;
        }

        var token = CancellationToken.None;
        var destination = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, Jpeg2000EncodingOptions.Default, destination, token);
        var source = destination.WrittenSpan.ToArray();
        var information = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        return new(source, planes, information, samples);
    }

    /// <summary>Copies all the scanlines into the same caller-owned output buffers.</summary>
    /// <param name="input">The warmed source and native planes.</param>
    /// <param name="channels">The logical channel order.</param>
    /// <param name="mask">Whether to write a separate opacity row.</param>
    /// <param name="premultiplied">Whether to divide out the source opacity.</param>
    /// <returns>A sum of the written samples.</returns>
    private int Copy(RowInput input, ReadOnlySpan<int> channels, bool mask, bool premultiplied)
    {
        var token = CancellationToken.None;
        var rows = ReadRows(input);
        var sum = 0;
        for (var y = 0; y < Height; y++)
        {
            if (mask)
            {
                rows.CopyRow(y, channels, _color, Alpha, premultiplied, _alpha, token);
            }
            else
            {
                rows.CopyRow(y, channels, _color, token);
            }

            sum += _color[y] + _alpha[y];
        }

        return sum;
    }

    /// <summary>Creates the byte row reader over caller-owned arrays without copying or decoding its native planes.</summary>
    /// <param name="input">The warmed source and decoded samples.</param>
    /// <returns>The reader with the expanded palette, when needed.</returns>
    private Jpeg2000SampleRows ReadRows(RowInput input)
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(input.Source, token);
        return Jpeg2000SampleRows.Create(metadata, input.Layout, input.Planes, input.Samples, _palette, token);
    }

    /// <summary>Holds the source metadata and native samples prepared before measurement.</summary>
    /// <param name="Source">The encoded file.</param>
    /// <param name="Planes">The component layout.</param>
    /// <param name="Layout">The reference image grid.</param>
    /// <param name="Samples">The reconstructed native samples.</param>
    private sealed record RowInput(byte[] Source, Jpeg2000ComponentPlane[] Planes, Jpeg2000PlanarInformation Layout, int[] Samples);
}
