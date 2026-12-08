// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures CUR encoding with reusable input and output storage.</summary>
public class CursorEncoderBenchmarks
{
    /// <summary>A common small cursor width.</summary>
    private const int SmallWidth = 32;

    /// <summary>An odd width that exercises both SIMD and padding tails.</summary>
    private const int UnalignedWidth = 65;

    /// <summary>The largest encodable cursor width.</summary>
    private const int MaximumWidth = byte.MaxValue + 1;

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The cursor dimensions and hotspot for the selected case.</summary>
    private CursorFrame _frame;

    /// <summary>The packed RGBA8 input pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width of the cursor.</summary>
    [Params(SmallWidth, UnalignedWidth, MaximumWidth)]
    public int Width { get; set; }

    /// <summary>Gets the repeated mix of transparent and nontransparent pixels.</summary>
    private static ReadOnlySpan<byte> Pattern => [0x12, 0x34, 0x56, 0x00, 0xAB, 0xCD, 0xEF, 0xC0];

    /// <summary>Prepares the input raster and reserves output capacity outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Width, Width - (Width & 1));
        _frame = new(size, size.Width - 1, size.Height - 1);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var pattern = Pattern;
        for (var offset = 0; offset < _pixels.Length; offset += pattern.Length)
        {
            pattern.CopyTo(_pixels.AsSpan(offset));
        }

        _ = _writer.GetSpan(WindowsIconWriter.GetEncodedByteCount(size, CancellationToken.None));
    }

    /// <summary>Encodes one RGBA8 cursor frame and its hotspot.</summary>
    /// <returns>The number of output bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.ResetWrittenCount();
        CursorEncoder.Encode(_pixels, _frame, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
