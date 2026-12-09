// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures random-access GIF frame composition with an existing output buffer.</summary>
public class GifAnimationBenchmarks
{
    /// <summary>The number of frames in the synthetic animation.</summary>
    private const int Frames = 8;

    /// <summary>The final frame index.</summary>
    private const int LastFrame = Frames - 1;

    /// <summary>The number of frames with a restore-previous control extension.</summary>
    private const int RestoredFrames = Frames / 2;

    /// <summary>The byte length of the GIF signature and logical screen descriptor.</summary>
    private const int HeaderBytes = 13;

    /// <summary>The position of the logical screen's packed flags.</summary>
    private const int ScreenFlagsOffset = 10;

    /// <summary>The three bits storing the global palette size exponent minus one.</summary>
    private const int PaletteSizeMask = 0x07;

    /// <summary>The GIF version character that distinguishes GIF89a from the fixture's GIF87a.</summary>
    private const int VersionOffset = 4;

    /// <summary>The encoded GIF89a animation with the same indexed source on each frame.</summary>
    private byte[] _source = [];

    /// <summary>The reusable output canvas.</summary>
    private byte[] _output = [];

    /// <summary>Gets or sets the image index to compose.</summary>
    [Params(0, LastFrame)]
    public int FrameIndex { get; set; }

    /// <summary>Builds an animation from the locally generated, independently encoded opaque GIF fixture.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixture = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-gif-benchmark.gif"));
        var paletteBytes = GifColours.EntryBytes << ((fixture[ScreenFlagsOffset] & PaletteSizeMask) + 1);
        var frameStart = HeaderBytes + paletteBytes;
        var image = fixture.AsSpan(frameStart, fixture.Length - frameStart - 1);
        ReadOnlySpan<byte> restorePrevious = [0x21, 0xF9, 0x04, 0x0C, 1, 0, 0, 0];
        var source = new byte[frameStart + (Frames * image.Length) + (restorePrevious.Length * RestoredFrames) + 1];
        fixture.AsSpan(0, frameStart).CopyTo(source);
        source[VersionOffset] = (byte)'9';
        var remaining = source.AsSpan(frameStart);
        for (var index = 0; index < Frames; index++)
        {
            if ((index & 1) != 0)
            {
                restorePrevious.CopyTo(remaining);
                remaining = remaining[restorePrevious.Length..];
            }

            image.CopyTo(remaining);
            remaining = remaining[image.Length..];
        }

        remaining[0] = fixture[^1];
        _source = source;
        _output = new byte[GifImage.GetSize(source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Writes the indexed image after composing any preceding frames.</summary>
    /// <returns>The logical screen dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeFrame() => GifAnimation.DecodeFrame(_source, FrameIndex, _output, CancellationToken.None);

    /// <summary>Reads the frame delay without expanding LZW data.</summary>
    /// <returns>The encoded display delay.</returns>
    [Benchmark]
    public TimeSpan GetFrameDelay() => ImageFrames.GetDelay(_source, FrameIndex, CancellationToken.None);
}
