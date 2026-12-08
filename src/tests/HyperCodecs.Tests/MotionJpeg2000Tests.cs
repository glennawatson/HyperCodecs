// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Verifies JPEG 2000 planes through the MJ2 sample and video registry entry points.</summary>
public sealed class MotionJpeg2000Tests
{
    /// <summary>The odd luma width of the colour and field fixtures.</summary>
    private const int Width = 17;

    /// <summary>The odd full height of the fixtures.</summary>
    private const int Height = 13;

    /// <summary>The three YCbCr components.</summary>
    private const int ColorComponents = 3;

    /// <summary>The payload start of a regular MJ2 box.</summary>
    private const int BoxHeader = sizeof(ulong);

    /// <summary>Checks lossless ten-bit 4:2:0 data, including the last sampled column and row.</summary>
    /// <param name="token">Cancels construction and decoding.</param>
    /// <returns>The native video precision and complete plane assertions.</returns>
    [Test]
    public async Task Decode_ProgressiveLumaChroma_PreservesTenBitSamples(CancellationToken token)
    {
        const int Precision = 10;
        const int ChromaSpacing = 2;
        const int LumaCount = Width * Height;
        const int ChromaWidth = (Width + 1) / ChromaSpacing;
        const int ChromaHeight = (Height + 1) / ChromaSpacing;
        const int ChromaCount = ChromaWidth * ChromaHeight;
        const int EndOfChromaBlue = LumaCount + ChromaCount;
        const int TileSide = 8;
        var size = new ImageSize(Width, Height);
        var chroma = new ImageSize(ChromaWidth, ChromaHeight);
        var samples = new int[LumaCount + ChromaCount + ChromaCount];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (index * Width) & ((1 << Precision) - 1);
        }

        var depth = new Jpeg2000SamplePrecision(Precision, false);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes =
        [
            new(size, 0, 0, 0, 1, 1, depth),
            new(chroma, LumaCount, 0, 0, ChromaSpacing, ChromaSpacing, depth),
            new(chroma, EndOfChromaBlue, 0, 0, ChromaSpacing, ChromaSpacing, depth),
        ];
        var codestream = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(TileSide, TileSide) };
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, codestream, token);
        var sample = new ArrayBufferWriter<byte>();
        MotionJpeg2000.WriteSample(codestream.WrittenSpan, [], sample, token);
        var frame = Decode(sample.WrittenSpan, default);
        await Assert.That(frame.BitsPerSample).IsEqualTo(Precision);
        await Assert.That(frame.ChromaWidth).IsEqualTo(ChromaWidth);
        await Assert.That(frame.ChromaHeight).IsEqualTo(ChromaHeight);
        await Assert.That(EqualsSamples(frame.Y16, samples.AsSpan(0, LumaCount))).IsTrue();
        await Assert.That(EqualsSamples(frame.U16, samples.AsSpan(LumaCount, ChromaCount))).IsTrue();
        await Assert.That(EqualsSamples(frame.V16, samples.AsSpan(EndOfChromaBlue))).IsTrue();
    }

    /// <summary>Checks odd absolute origins across multiple tiles and the first chroma sampling interval on both axes.</summary>
    /// <param name="token">Cancels codestream construction and the native reference read.</param>
    /// <returns>The unshifted movie luma and expanded chroma assertions.</returns>
    [Test]
    public async Task Decode_OddReferenceGridOrigin_ExtendsTheFirstChromaSample(CancellationToken token)
    {
        const int ChromaSpacing = 2;
        const int TileSize = 8;
        const int LumaCount = Width * Height;
        var size = new ImageSize(Width, Height);
        var layout = new Jpeg2000SubsampledInputOptions(size, new(TileSize, TileSize), 1, 1, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
        var codestream = Jpeg2000SubsampledInput.Build(layout, [new(1, 1), new(ChromaSpacing, ChromaSpacing), new(ChromaSpacing, ChromaSpacing)], token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[ColorComponents];
        var information = Jpeg2000Decoder.GetPlanarInformation(codestream, planes, token);
        var samples = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(codestream, samples, token);
        var encoded = new ArrayBufferWriter<byte>();
        MotionJpeg2000.WriteSample(codestream, [], encoded, token);
        var frame = Decode(encoded.WrittenSpan, default);
        var expected = new byte[LumaCount];
        ExpandChromaReference(samples, planes[1], information, expected);
        var matchesBlue = frame.U.AsSpan().SequenceEqual(expected);
        ExpandChromaReference(samples, planes[ColorComponents - 1], information, expected);
        var matchesRed = frame.V.AsSpan().SequenceEqual(expected);
        await Assert.That(frame.ChromaWidth).IsEqualTo(Width);
        await Assert.That(frame.ChromaHeight).IsEqualTo(Height);
        await Assert.That(EqualsSamples(frame.Y, samples.AsSpan(0, LumaCount))).IsTrue();
        await Assert.That(matchesBlue).IsTrue();
        await Assert.That(matchesRed).IsTrue();
    }

    /// <summary>Checks odd field heights, bottom-first storage and a shared codestream prefix.</summary>
    /// <param name="token">Cancels source encoding and field construction.</param>
    /// <returns>The woven luma and neutral chroma assertions.</returns>
    [Test]
    public async Task Decode_BottomFieldFirst_PrependsTheSharedMarker(CancellationToken token)
    {
        const int FieldCount = MotionJpegFieldCoding.MaximumFields;
        const byte TopValue = 41;
        const byte BottomValue = 177;
        const byte Neutral = 128;
        var top = CreateGray((Height + 1) / FieldCount, TopValue, token);
        var bottom = CreateGray(Height / FieldCount, BottomValue, token);
        const byte BottomFirst = 6;
        var configuration = new ArrayBufferWriter<byte>();
        WriteBox(configuration, "fiel"u8, [FieldCount, BottomFirst]);
        WriteBox(configuration, "jp2x"u8, top.WrittenSpan[..sizeof(ushort)]);
        var sample = new ArrayBufferWriter<byte>();
        WriteBox(sample, "jp2c"u8, bottom.WrittenSpan[sizeof(ushort)..]);
        WriteBox(sample, "jp2c"u8, top.WrittenSpan[sizeof(ushort)..]);
        var frame = Decode(sample.WrittenSpan, configuration.WrittenMemory);
        for (var row = 0; row < Height; row++)
        {
            var value = (row & 1) == 0 ? TopValue : BottomValue;
            await Assert.That(frame.Y.AsSpan(row * Width, Width).ContainsAnyExcept(value)).IsFalse();
        }

        await Assert.That(frame.U.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
        await Assert.That(frame.V.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
    }

    /// <summary>Builds one grayscale codestream with a constant sample value.</summary>
    /// <param name="height">The field height.</param>
    /// <param name="value">The native grayscale level.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The complete JPEG 2000 codestream.</returns>
    private static ArrayBufferWriter<byte> CreateGray(int height, int value, CancellationToken token)
    {
        var size = new ImageSize(Width, height);
        var samples = new int[Width * height];
        samples.AsSpan().Fill(value);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [new(size, 0, 0, 0, 1, 1, new(VideoFrame.ByteSampleBits, false))], Jpeg2000EncodingOptions.Default, output, token);
        return output;
    }

    /// <summary>Decodes a sample with its MJ2 visual sample entry through the normal video registry.</summary>
    /// <param name="data">The encoded sample.</param>
    /// <param name="configuration">The track's optional sample description boxes.</param>
    /// <returns>The decoded video frame.</returns>
    /// <exception cref="InvalidOperationException">The video registry did not return an MJ2 decoder.</exception>
    private static VideoFrame Decode(ReadOnlySpan<byte> data, ReadOnlyMemory<byte> configuration)
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg2000, 0, 0, 0, Width, Height, configuration))
            ?? throw new InvalidOperationException("The Motion JPEG 2000 decoder is unavailable.");
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames);
        return frames[0];
    }

    /// <summary>Samples a chroma lattice at each visible reference-grid position.</summary>
    /// <param name="samples">The native component planes.</param>
    /// <param name="plane">The selected chroma lattice.</param>
    /// <param name="information">The visible luma extent and origin.</param>
    /// <param name="output">Receives one sample per visible pixel.</param>
    private static void ExpandChromaReference(ReadOnlySpan<int> samples, in Jpeg2000ComponentPlane plane, Jpeg2000PlanarInformation information, Span<byte> output)
    {
        for (var y = 0; y < Height; y++)
        {
            var row = Math.Clamp((int)((information.Top + y) / plane.VerticalSampling) - (int)plane.Top, 0, plane.Size.Height - 1);
            for (var x = 0; x < Width; x++)
            {
                var column = Math.Clamp((int)((information.Left + x) / plane.HorizontalSampling) - (int)plane.Left, 0, plane.Size.Width - 1);
                output[(y * Width) + x] = (byte)samples[plane.SampleOffset + (row * plane.Size.Width) + column];
            }
        }
    }

    /// <summary>Checks the complete set of native unsigned samples against their source values.</summary>
    /// <typeparam name="T">The byte or word video sample type.</typeparam>
    /// <param name="actual">The decoded component.</param>
    /// <param name="expected">The source component.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool EqualsSamples<T>(ReadOnlySpan<T> actual, ReadOnlySpan<int> expected)
        where T : unmanaged, System.Numerics.IBinaryInteger<T>
    {
        if (actual.Length != expected.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            if (int.CreateTruncating(actual[index]) != expected[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes a regular eight-byte box header and its payload.</summary>
    /// <param name="output">The sample or track description under construction.</param>
    /// <param name="tag">The four-character box type.</param>
    /// <param name="payload">The bytes of the box.</param>
    private static void WriteBox(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> payload)
    {
        var size = BoxHeader + payload.Length;
        var bytes = output.GetSpan(size);
        BinaryPrimitives.WriteInt32BigEndian(bytes, size);
        tag.CopyTo(bytes[sizeof(uint)..]);
        payload.CopyTo(bytes[BoxHeader..]);
        output.Advance(size);
    }
}
