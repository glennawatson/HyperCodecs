// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures whether starting a 1080p frame on a 64-byte cache-line boundary changes the speed of the vector loops, by placing the same
/// pixels 0, 4, 16 or 32 bytes past a boundary in pinned buffers.
/// </summary>
public class ImageAlignmentBenchmarks
{
    /// <summary>The bytes in a cache line.</summary>
    private const int LineBytes = 64;

    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The pinned buffer beneath.</summary>
    private byte[] _below = [];

    /// <summary>The pinned layer buffer.</summary>
    private byte[] _above = [];

    /// <summary>The pinned straight buffer.</summary>
    private byte[] _straight = [];

    /// <summary>The offset of each frame in its buffer.</summary>
    private int _belowStart;

    /// <summary>The offset of the layer in its buffer.</summary>
    private int _aboveStart;

    /// <summary>The offset of the straight pixels in their buffer.</summary>
    private int _straightStart;

    /// <summary>Gets or sets how many bytes past a cache-line boundary each frame starts.</summary>
    [Params(0, 4, 8, 16, 32)]
    public int Misalignment { get; set; }

    /// <summary>Gets the frame length.</summary>
    private static int FrameBytes => Size.RedGreenBlueAlphaByteCount;

    /// <summary>Prepares pinned buffers with the frames at the chosen distance from a boundary.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 5_003;
        const int StraightSeed = Seed + 2;
        _below = GC.AllocateUninitializedArray<byte>(FrameBytes + LineBytes + LineBytes, pinned: true);
        _above = GC.AllocateUninitializedArray<byte>(FrameBytes + LineBytes + LineBytes, pinned: true);
        _straight = GC.AllocateUninitializedArray<byte>(FrameBytes + LineBytes + LineBytes, pinned: true);
        _belowStart = Start(_below);
        _aboveStart = Start(_above);
        _straightStart = Start(_straight);
        BenchmarkPixels.Premultiplied(Size, Seed).CopyTo(_below, _belowStart);
        BenchmarkPixels.Premultiplied(Size, Seed + 1).CopyTo(_above, _aboveStart);
        BenchmarkPixels.Premultiplied(Size, StraightSeed).CopyTo(_straight, _straightStart);
    }

    /// <summary>Draws the layer over the frame with the whole-byte source-over loop.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte SourceOver()
    {
        var layout = ImageBufferLayout.Packed(Size);
        ImageComposite.Draw(_below.AsSpan(_belowStart, FrameBytes), layout, _above.AsSpan(_aboveStart, FrameBytes), layout, new(0, 0, ImageCompositeOptions.Normal), CancellationToken.None);
        return _below[_belowStart];
    }

    /// <summary>Box-blurs the frame.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Box()
    {
        const int Reach = 4;
        ImageBlur.Box(_below.AsSpan(_belowStart, FrameBytes), ImageBufferLayout.Packed(Size), Reach, CancellationToken.None);
        return _below[_belowStart];
    }

    /// <summary>Premultiplies straight pixels into the frame.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Premultiply()
    {
        PremultipliedAlpha.Premultiply(_straight.AsSpan(_straightStart, FrameBytes), _below.AsSpan(_belowStart, FrameBytes));
        return _below[_belowStart];
    }

    /// <summary>Finds the offset in a pinned buffer that puts its data the chosen distance past a cache-line boundary.</summary>
    /// <param name="buffer">The pinned buffer.</param>
    /// <returns>The offset.</returns>
    private unsafe int Start(byte[] buffer)
    {
        fixed (byte* first = buffer)
        {
            return ((LineBytes - (int)((nuint)first % LineBytes)) % LineBytes) + Misalignment;
        }
    }
}
