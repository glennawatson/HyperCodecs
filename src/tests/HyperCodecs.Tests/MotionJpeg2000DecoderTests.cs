// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Motion JPEG 2000 decoder reads colour declarations, colour planes and the track description.</summary>
public sealed class MotionJpeg2000DecoderTests
{
    /// <summary>The width of the pictures.</summary>
    private const int Width = 8;

    /// <summary>The height of the pictures.</summary>
    private const int Height = 6;

    /// <summary>The three colour components.</summary>
    private const int Components = 3;

    /// <summary>The spacing of subsampled chroma.</summary>
    private const int Spacing = 2;

    /// <summary>The bits of an eight bit sample.</summary>
    private const int EightBits = 8;

    /// <summary>The bits of a ten bit sample.</summary>
    private const int TenBits = 10;

    /// <summary>The size of a box header.</summary>
    private const int BoxHeader = sizeof(ulong);

    /// <summary>The colour method of an enumerated colour space.</summary>
    private const byte Enumerated = 1;

    /// <summary>The colour method of an embedded profile.</summary>
    private const byte EmbeddedProfile = 2;

    /// <summary>The enumerated sRGB colour space.</summary>
    private const uint Srgb = 16;

    /// <summary>The enumerated grayscale colour space.</summary>
    private const uint Grayscale = 17;

    /// <summary>The enumerated sYCC colour space.</summary>
    private const uint Sycc = 18;

    /// <summary>The luma of the gray test picture.</summary>
    private const int Gray = 100;

    /// <summary>The neutral chroma value of eight bit video.</summary>
    private const int Neutral = 128;

    /// <summary>The red value of the colour test picture.</summary>
    private const int Red = 200;

    /// <summary>The green and blue value of the colour test picture.</summary>
    private const int GreenBlue = 30;

    /// <summary>The luma that the colour test picture converts to.</summary>
    private const int ExpectedLuma = 81;

    /// <summary>The blue difference that the colour test picture converts to.</summary>
    private const int ExpectedBlue = 99;

    /// <summary>The red difference that the colour test picture converts to.</summary>
    private const int ExpectedRed = 213;

    /// <summary>The largest difference between a converted value and its expected value.</summary>
    private const int Tolerance = 2;

    /// <summary>The bytes that a colour declaration needs for its method and approximation bytes.</summary>
    private const int DeclarationBytes = 3;

    /// <summary>Checks that three full resolution planes without a colour declaration are read as red, green and blue.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FullResolutionPlanesWithoutDeclaration_ConvertsFromRedGreenBlue()
    {
        var frame = Decode(Codestream(Width, Height, 1, [Gray, Gray, Gray]), []);
        await Assert.That(frame.Y.AsSpan().ContainsAnyExcept((byte)Gray)).IsFalse();
        await Assert.That(frame.U.AsSpan().ContainsAnyExcept((byte)Neutral)).IsFalse();
        await Assert.That(frame.V.AsSpan().ContainsAnyExcept((byte)Neutral)).IsFalse();
    }

    /// <summary>Checks the conversion of a coloured picture, whether the declaration comes from the track or from the sample.</summary>
    /// <param name="fromSample">Whether the declaration is in the sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_DeclaredRedGreenBlue_ConvertsToLumaAndChroma(bool fromSample)
    {
        var header = Box("jp2h"u8, Box("colr"u8, Colour(Enumerated, Srgb)));
        var codestream = Codestream(Width, Height, 1, [Red, GreenBlue, GreenBlue]);
        var frame = fromSample ? Decode(Sample(header, Box("jp2c"u8, codestream)), []) : Decode(Box("jp2c"u8, codestream), header);
        await Assert.That(Math.Abs(frame.Y[0] - ExpectedLuma) <= Tolerance).IsTrue();
        await Assert.That(Math.Abs(frame.U[0] - ExpectedBlue) <= Tolerance).IsTrue();
        await Assert.That(Math.Abs(frame.V[0] - ExpectedRed) <= Tolerance).IsTrue();
    }

    /// <summary>Checks that planes of different depths, one of them signed, are brought to the depth of the deepest.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PlanesOfDifferentDepths_UseTheDeepestPrecision()
    {
        var size = new ImageSize(Width, Height);
        const int count = Width * Height;
        var samples = new int[count * Components];
        samples.AsSpan(0, count).Fill(Gray);
        samples.AsSpan(count, count).Clear();
        samples.AsSpan(count * Spacing, count).Fill(Gray << Spacing);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes =
        [
            new(size, 0, 0, 0, 1, 1, new(EightBits, false)),
            new(size, count, 0, 0, 1, 1, new(EightBits, true)),
            new(size, count * Spacing, 0, 0, 1, 1, new(TenBits, false)),
        ];
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, Jpeg2000EncodingOptions.Default, output, CancellationToken.None);
        var frame = Decode(Box("jp2c"u8, output.WrittenSpan), []);
        await Assert.That(frame.BitsPerSample).IsEqualTo(TenBits);
    }

    /// <summary>Checks that a picture that is the size of the track decodes from a bare codestream with no boxes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BareCodestream_GivesAFrame()
    {
        var frame = Decode(Codestream(Width, Height, 1, [Gray]), []);
        await Assert.That(frame.Y.AsSpan().ContainsAnyExcept((byte)Gray)).IsFalse();
    }

    /// <summary>Checks that a colour declaration that is cut short or uses a profile is refused when the track is described.</summary>
    /// <param name="method">The colour method.</param>
    /// <param name="length">The bytes of the declaration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Enumerated, 1)]
    [Arguments(EmbeddedProfile, DeclarationBytes + sizeof(uint))]
    [Arguments(Enumerated, DeclarationBytes + 1)]
    public async Task Create_DeclarationCutShortOrAProfile_GivesNoDecoder(byte method, int length)
    {
        var declaration = new byte[length];
        declaration[0] = method;
        var configuration = Box("jp2h"u8, Box("colr"u8, declaration));
        await Assert.That(VideoDecoders.Create(Track(configuration))).IsNull();
    }

    /// <summary>Checks that the same faults in the declaration of a sample are errors.</summary>
    /// <param name="method">The colour method.</param>
    /// <param name="length">The bytes of the declaration.</param>
    /// <param name="truncated">Whether the error is a format error rather than an unsupported feature.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Enumerated, 1, true)]
    [Arguments(EmbeddedProfile, DeclarationBytes + sizeof(uint), false)]
    [Arguments(Enumerated, DeclarationBytes + 1, true)]
    public async Task Decode_DeclarationInSampleCutShortOrAProfile_Throws(byte method, int length, bool truncated)
    {
        var declaration = new byte[length];
        declaration[0] = method;
        var sample = Sample(Box("jp2h"u8, Box("colr"u8, declaration)), Box("jp2c"u8, Codestream(Width, Height, 1, [Gray])));
        if (truncated)
        {
            await Assert.That(() => Decode(sample, [])).Throws<InvalidDataException>();
        }
        else
        {
            await Assert.That(() => Decode(sample, [])).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that colour planes and declarations that do not go together are refused.</summary>
    /// <param name="components">The number of components.</param>
    /// <param name="spacing">The spacing of the second and third components.</param>
    /// <param name="space">The declared colour space.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, 1, 0U)]
    [Arguments(Components, Spacing, Srgb)]
    [Arguments(Components, 1, Grayscale)]
    [Arguments(1, 1, Sycc)]
    public async Task Decode_PlanesThatDoNotMatchTheDeclaration_ThrowsNotSupported(int components, int spacing, uint space)
    {
        var header = Box("jp2h"u8, Box("colr"u8, Colour(Enumerated, space)));
        var codestream = Codestream(Width, Height, spacing, Enumerable.Repeat(Gray, components).ToArray());
        await Assert.That(() => Decode(Box("jp2c"u8, codestream), header)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that fields that disagree about their colours are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FieldsWithDifferentColourInterpretation_ThrowsInvalidData()
    {
        var top = Codestream(Width, Height / Spacing, 1, [Gray, Gray, Gray]);
        var bottom = Codestream(Width, Height / Spacing, Spacing, [Gray, Gray, Gray]);
        var sample = Sample(Box("jp2c"u8, top), Box("jp2c"u8, bottom));
        var configuration = Box("fiel"u8, [Spacing, 1]);
        await Assert.That(() => Decode(sample, configuration)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a field whose size differs from the track is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FieldOfTheWrongSize_ThrowsInvalidData() =>
        await Assert.That(static () => Decode(Box("jp2c"u8, Codestream(Width + 1, Height, 1, [Gray])), [])).Throws<InvalidDataException>();

    /// <summary>Checks that samples with too many, too few or empty codestreams are refused.</summary>
    /// <param name="shape">The shape of the sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Spacing)]
    public async Task Decode_WrongNumberOfCodestreams_ThrowsInvalidData(int shape)
    {
        var codestream = Box("jp2c"u8, Codestream(Width, Height, 1, [Gray]));
        var sample = shape switch
        {
            0 => Box("jp2c"u8, []),
            1 => Sample(codestream, codestream),
            _ => codestream[..^1],
        };
        await Assert.That(() => Decode(sample, [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that chroma planes with different spacing are both expanded to full resolution, at eight and ten bits.</summary>
    /// <param name="bits">The bits of each sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EightBits)]
    [Arguments(TenBits)]
    public async Task Decode_ChromaPlanesOfDifferentSpacing_AreExpandedToFullResolution(int bits)
    {
        var codestream = Codestream(Width, Height, [1, Spacing, 1], [Gray, Gray, Gray], bits);
        var frame = Decode(Box("jp2c"u8, codestream), []);
        await Assert.That(frame.ChromaWidth).IsEqualTo(Width);
        await Assert.That(frame.ChromaHeight).IsEqualTo(Height);
        await Assert.That(frame.BitsPerSample).IsEqualTo(bits);
    }

    /// <summary>Checks that full resolution planes declared as sYCC are not converted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DeclaredSyccAtFullResolution_KeepsThePlanes()
    {
        var header = Box("jp2h"u8, Box("colr"u8, Colour(Enumerated, Sycc)));
        var frame = Decode(Box("jp2c"u8, Codestream(Width, Height, 1, [Red, GreenBlue, Gray])), header);
        await Assert.That(frame.Y[0]).IsEqualTo((byte)Red);
        await Assert.That(frame.U[0]).IsEqualTo((byte)GreenBlue);
        await Assert.That(frame.V[0]).IsEqualTo((byte)Gray);
    }

    /// <summary>Checks that fields whose chroma sampling differs are given full resolution chroma.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FieldsWithDifferentChromaSampling_UseFullResolutionChroma()
    {
        var top = Codestream(Width, Height / Spacing, Spacing, [Gray, Gray, Gray]);
        var bottom = Codestream(Width, Height / Spacing, 1, [Gray, Gray, Gray]);
        var header = Box("jp2h"u8, Box("colr"u8, Colour(Enumerated, Sycc)));
        var sample = Sample(Box("jp2c"u8, top), Box("jp2c"u8, bottom));
        var frame = Decode(sample, [.. Box("fiel"u8, [Spacing, 1]), .. header]);
        await Assert.That(frame.ChromaWidth).IsEqualTo(Width);
    }

    /// <summary>Checks that a chroma plane with no samples is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetLayout_EmptyChromaPlane_ThrowsNotSupported()
    {
        var full = new ImageSize(Width, Height);
        var empty = new ImageSize(0, 0);
        var precision = new Jpeg2000SamplePrecision(EightBits, false);
        Jpeg2000ComponentPlane[] planes = [new(full, 0, 0, 0, 1, 1, precision), new(empty, 0, 0, 0, 1, 1, precision), new(full, 0, 0, 0, 1, 1, precision)];
        await Assert.That(() => MotionJpeg2000Planes.GetLayout(planes, 0)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a recycled picture is used again when its layout fits, and not otherwise.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    [Test]
    public async Task Recycle_PictureOfTheSameLayout_IsUsedAgain()
    {
        using var decoder = VideoDecoders.Create(Track([])) ?? throw new InvalidOperationException("No decoder.");
        var sample = Box("jp2c"u8, Codestream(Width, Height, 1, [Gray]));
        var first = DecodeWith(decoder, sample);
        decoder.Recycle(new(Width + 1, Height, 0));
        decoder.Recycle(first);
        var second = DecodeWith(decoder, sample);
        await Assert.That(second).IsSameReferenceAs(first);
        decoder.Recycle(new(Width, Height, 0, 1, 1, TenBits));
        var third = DecodeWith(decoder, sample);
        await Assert.That(third.BitsPerSample).IsEqualTo(EightBits);
        await Assert.That(() => decoder.Recycle(TestArguments.Null<VideoFrame>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that the decoder refuses use after it is disposed, and checks its arguments.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    [Test]
    public async Task Decode_AfterDispose_ThrowsObjectDisposed()
    {
        var decoder = VideoDecoders.Create(Track([])) ?? throw new InvalidOperationException("No decoder.");
        var sample = Box("jp2c"u8, Codestream(Width, Height, 1, [Gray]));
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
        decoder.Flush([]);
        decoder.Reset();
        decoder.Recycle(DecodeWith(decoder, sample));
        decoder.Dispose();
        decoder.Dispose();
        decoder.Recycle(new(Width, Height, 0));
        await Assert.That(() => DecodeWith(decoder, sample)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks which tracks are given a decoder.</summary>
    /// <param name="width">The width of the track.</param>
    /// <param name="height">The height of the track.</param>
    /// <param name="depth">The expected reorder depth.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Width, Height, 0)]
    [Arguments(0, Height, -1)]
    [Arguments(Width, 0, -1)]
    [Arguments(ushort.MaxValue + 1, Height, -1)]
    [Arguments(Width, ushort.MaxValue + 1, -1)]
    public async Task ReorderDepth_Track_IsZeroOnlyForSupportedSizes(int width, int height, int depth)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.MotionJpeg2000, 0, 0, 0, width, height, default);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(depth);
        await Assert.That(VideoDecoders.Create(track) is null).IsEqualTo(depth < 0);
    }

    /// <summary>Checks that a prefix and a field that together are too long for one codestream are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JoinPrefix_PrefixAndFieldTooLong_ThrowsInvalidData() => await Assert.That(static () => JoinHuge()).Throws<InvalidDataException>();

    /// <summary>Checks that a sample is refused when it overlaps its output, or when an input is not a whole codestream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteSample_BadInput_Throws()
    {
        var codestream = Codestream(Width, Height, 1, [Gray]);
        await Assert.That(() => MotionJpeg2000.WriteSample(codestream.AsSpan(0, 1), [], new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<InvalidDataException>();
        var cut = codestream.AsSpan(0, codestream.Length - Spacing).ToArray();
        await Assert.That(() => MotionJpeg2000.WriteSample(cut, [], new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(() => MotionJpeg2000.WriteSample(codestream, cut, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<InvalidDataException>();
        var backing = new byte[codestream.Length * Spacing * Spacing];
        codestream.CopyTo(backing, 0);
        await Assert.That(() => WriteOverlapping(backing, codestream, false)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => WriteOverlapping(backing, codestream, true)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => MotionJpeg2000.WriteSample(codestream, [], TestArguments.Null<IBufferWriter<byte>>(), CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Writes a sample into a buffer that holds one of its inputs.</summary>
    /// <param name="backing">The buffer that starts with the codestream.</param>
    /// <param name="codestream">The codestream.</param>
    /// <param name="asSecond">Whether the overlapping input is the second field.</param>
    private static void WriteOverlapping(byte[] backing, byte[] codestream, bool asSecond)
    {
        var window = backing.AsSpan(0, codestream.Length);
        var writer = new OverlappingWriter(backing);
        if (asSecond)
        {
            MotionJpeg2000.WriteSample(codestream, window, writer, CancellationToken.None);
        }
        else
        {
            MotionJpeg2000.WriteSample(window, [], writer, CancellationToken.None);
        }
    }

    /// <summary>Calls the prefix join with a field that is as long as an array can be.</summary>
    private static void JoinHuge()
    {
        byte anchor = 0;
        var huge = MemoryMarshal.CreateReadOnlySpan(ref anchor, Array.MaxLength);
        _ = MotionJpeg2000Decoder.JoinPrefix(huge, [1], out _);
    }

    /// <summary>Makes a track description.</summary>
    /// <param name="configuration">The sample entry boxes.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(byte[] configuration) => new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg2000, 0, 0, 0, Width, Height, configuration);

    /// <summary>Decodes a sample.</summary>
    /// <param name="sample">The sample bytes.</param>
    /// <param name="configuration">The sample entry boxes.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    private static VideoFrame Decode(byte[] sample, byte[] configuration)
    {
        using var decoder = VideoDecoders.Create(Track(configuration)) ?? throw new InvalidOperationException("The decoder was not made.");
        return DecodeWith(decoder, sample);
    }

    /// <summary>Decodes a sample with an existing decoder.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="sample">The sample bytes.</param>
    /// <returns>The frame.</returns>
    private static VideoFrame DecodeWith(VideoDecoder decoder, byte[] sample)
    {
        var packet = new MediaPacket();
        sample.CopyTo(packet.Begin(0, sample.Length, 0, 0, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        return output[0];
    }

    /// <summary>Encodes constant planes.</summary>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="spacing">The spacing of every component after the first.</param>
    /// <param name="values">The constant value of each component.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(int width, int height, int spacing, int[] values) =>
        Codestream(width, height, values.Select((_, index) => index == 0 ? 1 : spacing).ToArray(), values, EightBits);

    /// <summary>Encodes constant planes with their own spacing.</summary>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="spacings">The spacing of each component.</param>
    /// <param name="values">The constant value of each component.</param>
    /// <param name="bits">The bits of each sample.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(int width, int height, int[] spacings, int[] values, int bits)
    {
        var size = new ImageSize(width, height);
        var planes = new Jpeg2000ComponentPlane[values.Length];
        var samples = new List<int>();
        for (var index = 0; index < values.Length; index++)
        {
            var step = spacings[index];
            var plane = new ImageSize((width + step - 1) / step, (height + step - 1) / step);
            planes[index] = new(plane, samples.Count, 0, 0, step, step, new(bits, false));
            samples.AddRange(Enumerable.Repeat(values[index], plane.Width * plane.Height));
        }

        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples.ToArray(), size, planes, Jpeg2000EncodingOptions.Default, output, CancellationToken.None);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Makes the payload of a colour declaration.</summary>
    /// <param name="method">The colour method.</param>
    /// <param name="space">The enumerated colour space.</param>
    /// <returns>The payload.</returns>
    private static byte[] Colour(byte method, uint space)
    {
        var payload = new byte[DeclarationBytes + sizeof(uint)];
        payload[0] = method;
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(DeclarationBytes), space);
        return payload;
    }

    /// <summary>Joins the boxes of a sample.</summary>
    /// <param name="first">The first box.</param>
    /// <param name="second">The second box.</param>
    /// <returns>The sample.</returns>
    private static byte[] Sample(byte[] first, byte[] second) => [.. first, .. second];

    /// <summary>Writes a box.</summary>
    /// <param name="tag">The four character type.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The box.</returns>
    private static byte[] Box(ReadOnlySpan<byte> tag, ReadOnlySpan<byte> payload)
    {
        var box = new byte[BoxHeader + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        tag.CopyTo(box.AsSpan(sizeof(uint)));
        payload.CopyTo(box.AsSpan(BoxHeader));
        return box;
    }
}
