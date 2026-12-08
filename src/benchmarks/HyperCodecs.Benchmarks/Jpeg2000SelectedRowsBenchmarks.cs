// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native row delivery when a PDF image uses colour, opacity or both.</summary>
public class Jpeg2000SelectedRowsBenchmarks
{
    /// <summary>The first component restored by the colour transform.</summary>
    private const uint Color = 1;

    /// <summary>The independent fourth component used as opacity.</summary>
    private const uint Opacity = 1U << Jpeg2000Header.ColorComponents;

    /// <summary>All four native components.</summary>
    private const uint All = (Opacity << 1) - 1;

    /// <summary>The compressed four-component image used for each request.</summary>
    private byte[] _source = [];

    /// <summary>Gets or sets the native components to deliver.</summary>
    [Params(Color, Opacity, All)]
    public uint ComponentMask { get; set; }

    /// <summary>Encodes four nonempty planes with a transform on the first three and independent opacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Width = 257;
        const int Height = 193;
        const int Levels = 3;
        const ushort Layers = 2;
        const int Components = Jpeg2000Header.MaximumComponents;
        const int Area = Width * Height;
        var size = new ImageSize(Width, Height);
        var samples = new int[Area * Components];
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Components];
        for (var channel = 0; channel < Components; channel++)
        {
            var offset = channel * Area;
            planes[channel] = new(size, offset, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
            FillPlane(samples.AsSpan(offset, Area), channel, Width);
        }

        var options = new Jpeg2000EncodingOptions(Levels, size, default, Layers, 0) { ColorTransform = true };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, CancellationToken.None);
        _source = writer.WrittenSpan.ToArray();
    }

    /// <summary>Reconstructs only the selected outputs and their colour transform dependencies.</summary>
    /// <returns>The number of samples delivered.</returns>
    [Benchmark]
    public int DecodeRows()
    {
        var samples = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(_source, 0, ComponentMask, Count, ref samples, CancellationToken.None);
        return samples;
    }

    /// <summary>Reconstructs the selected rows when the complete tile is missing only its final delimiter.</summary>
    /// <returns>The number of samples delivered.</returns>
    [Benchmark]
    public int DecodeRowsWithoutEndMarker()
    {
        var samples = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(_source.AsSpan()[..^sizeof(ushort)], 0, ComponentMask, Jpeg2000PdfReadMode.Compatible, Count, ref samples, CancellationToken.None);
        return samples;
    }

    /// <summary>Reconstructs rows from the complete packets when the last packet body is cut off.</summary>
    /// <returns>The number of samples delivered.</returns>
    [Benchmark]
    public int DecodeRowsWithTruncatedPacket()
    {
        var samples = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(_source.AsSpan()[..^(sizeof(ushort) + 1)], 0, ComponentMask, Jpeg2000PdfReadMode.Compatible, Count, ref samples, CancellationToken.None);
        return samples;
    }

    /// <summary>Fills each component with reproducible fine detail and horizontal variation.</summary>
    /// <param name="samples">The unsigned component samples.</param>
    /// <param name="channel">The native component number.</param>
    /// <param name="width">The number of samples per row.</param>
    private static void FillPlane(Span<int> samples, int channel, int width)
    {
        const int Step = 7;
        const int Bias = 43;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = ((index * (Step + channel)) + (index / width) + (channel * Bias)) & byte.MaxValue;
        }
    }

    /// <summary>Counts a borrowed row without copying it.</summary>
    /// <param name="row">The decoded component row.</param>
    /// <param name="samples">The running count.</param>
    /// <param name="token">Cancels row processing.</param>
    private static void Count(scoped Jpeg2000PlanarRow row, scoped ref int samples, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        samples += row.Samples.Length;
    }
}
