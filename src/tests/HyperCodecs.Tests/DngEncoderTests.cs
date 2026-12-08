// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the DNG writer's independent TIFF fields, row packing and raw round trips.</summary>
public sealed class DngEncoderTests
{
    /// <summary>The classic TIFF strip file-offset tag.</summary>
    private const ushort StripOffsetsTag = 273;

    /// <summary>The DNG writing-version tag.</summary>
    private const ushort VersionTag = 50_706;

    /// <summary>The DNG black-level tag.</summary>
    private const ushort BlackLevelTag = 50_714;

    /// <summary>The DNG color matrix tag.</summary>
    private const ushort ColorMatrixTag = 50_721;

    /// <summary>The Bayer sample precision in the fixed packed case.</summary>
    private const int PackedBits = 12;

    /// <summary>The precision of a complete unsigned word.</summary>
    private const int WordBits = 16;

    /// <summary>The precision of a complete unsigned byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of linear red-green-blue samples in one pixel.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The maximum generated width and height.</summary>
    private const int GeneratedEdge = 41;

    /// <summary>The number of generated cases for each raw layout.</summary>
    private const int GeneratedCases = 96;

    /// <summary>The deterministic seed for CsCheck generation.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The expected DNG version field, including its TIFF type and element count.</summary>
    private const string VersionBytes = "12C601000400000001040000";

    /// <summary>Checks most significant bit-first samples and independent row-end padding in little-endian TIFF framing.</summary>
    /// <param name="cancellationToken">Cancels encoding and metadata parsing.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBayerRaw_PackedRows_WritesKnownBytesAndMetadata(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        const ushort ColorMatrixSrat = 10;
        const ushort MatrixElements = 9;
        var destination = new ArrayBufferWriter<byte>();
        var options = CreateOptions(new(Width, Height), PackedBits, "Test DNG");
        ushort[] samples = [0x123, 0xABC, 0xFFF, 0x000, 0x001, 0x800];

        DngImages.EncodeBayerRaw(samples, options, DngBayerPattern.Rggb, destination, cancellationToken);

        await Assert.That(destination.WrittenSpan.StartsWith("II*\0"u8)).IsTrue();
        await Assert.That(Convert.ToHexString(FindEntry(destination.WrittenSpan, VersionTag))).IsEqualTo(VersionBytes);
        await Assert.That(Convert.ToHexString(FirstStrip(destination.WrittenSpan))).IsEqualTo("123ABCFFF00000018000");
        var field = ReadMatrixField(destination.WrittenSpan);
        await Assert.That(field.Type).IsEqualTo(ColorMatrixSrat);
        await Assert.That(field.Count).IsEqualTo((uint)MatrixElements);
        await Assert.That(field.FirstCoefficient).IsEqualTo(new(1, 1));
        await Assert.That(field.SecondCoefficient).IsEqualTo(new(-1, 1));
        var metadata = DngImages.ReadMetadata(destination.WrittenSpan, cancellationToken);
        await Assert.That(metadata.UniqueCameraModel).IsEqualTo(options.UniqueCameraModel);
        await Assert.That(metadata.Raw.IsColorFilterArray).IsTrue();
        await Assert.That(Convert.ToHexString(metadata.ColorFilterPattern.Span)).IsEqualTo("00010102");
        await Assert.That(metadata.PreviewSize).IsNull();
    }

    /// <summary>Checks little-endian 16-bit linear red-green-blue codes, inline ASCII, and three raw black levels.</summary>
    /// <param name="cancellationToken">Cancels writing and reading the DNG.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeLinearRawRedGreenBlue_WordSamples_PreservesChannelOrderAndLevels(CancellationToken cancellationToken)
    {
        const ushort BlackCode = 0x1234;
        var destination = new ArrayBufferWriter<byte>();
        var options = CreateOptions(new(1, 1), WordBits, "RGB") with { BlackLevel = BlackCode };
        ushort[] samples = [0x0102, 0x3421, 0xFE10];

        DngImages.EncodeLinearRawRedGreenBlue(samples, options, destination, cancellationToken);

        await Assert.That(Convert.ToHexString(FirstStrip(destination.WrittenSpan))).IsEqualTo("0201213410FE");
        await Assert.That(Convert.ToHexString(BlackLevels(destination.WrittenSpan))).IsEqualTo("341234123412");
        var metadata = DngImages.ReadMetadata(destination.WrittenSpan, cancellationToken);
        await Assert.That(metadata.UniqueCameraModel).IsEqualTo(options.UniqueCameraModel);
        await Assert.That(DngImages.ReadUniqueCameraModel(destination.WrittenSpan, cancellationToken).SequenceEqual("RGB"u8)).IsTrue();
        await Assert.That(metadata.Raw.IsColorFilterArray).IsFalse();
        await Assert.That(metadata.Raw.SamplesPerPixel).IsEqualTo(RedGreenBlueChannels);
        await Assert.That(metadata.ColorFilterPattern.IsEmpty).IsTrue();
    }

    /// <summary>Preserves every printable code in a camera name spanning multiple write blocks.</summary>
    /// <param name="cancellationToken">Cancels encoding and reading the DNG.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBayerRaw_LongCameraModel_PreservesPrintableAscii(CancellationToken cancellationToken)
    {
        const int NameLength = 8_193;
        const byte First = (byte)' ';
        const byte Last = (byte)'~';
        var expected = new byte[NameLength];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = (byte)(First + (index % (Last - First + 1)));
        }

        var camera = System.Text.Encoding.ASCII.GetString(expected);
        var options = CreateOptions(new(1, 1), ByteBits, camera);
        var destination = new ArrayBufferWriter<byte>();
        DngImages.EncodeBayerRaw([0], options, DngBayerPattern.Rggb, destination, cancellationToken);
        await Assert.That(DngImages.ReadUniqueCameraModel(destination.WrittenSpan, cancellationToken).SequenceEqual(expected)).IsTrue();
        await Assert.That(FirstStrip(destination.WrittenSpan)[0]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects an invalid character in the tail of a long camera model before writing.</summary>
    /// <param name="invalid">The non-printable or non-ASCII code unit.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments('\0')]
    [Arguments('é')]
    public async Task EncodeBayerRaw_LongCameraModelWithInvalidTail_LeavesWriterUntouched(char invalid, CancellationToken cancellationToken)
    {
        const int PrefixLength = 8_192;
        var camera = new string('M', PrefixLength) + invalid;
        var options = CreateOptions(new(1, 1), ByteBits, camera);
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => DngImages.EncodeBayerRaw([0], options, DngBayerPattern.Rggb, destination, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that the writer accepts only the declared calibration illuminants.</summary>
    /// <param name="code">The numeric illuminant code.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(2)]
    [Arguments(16)]
    [Arguments(24)]
    public async Task EncodeBayerRaw_UnknownIlluminantCode_LeavesWriterUntouched(int code, CancellationToken cancellationToken)
    {
        var options = CreateOptions(new(1, 1), ByteBits, "Test DNG") with { CalibrationIlluminant = (DngCalibrationIlluminant)code };
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => DngImages.EncodeBayerRaw([0], options, DngBayerPattern.Rggb, destination, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a row wider than one packing block still round trips in bounded writes.</summary>
    /// <param name="cancellationToken">Cancels writing or decoding the raw image.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBayerRaw_WideRows_BoundsEachOutputRequest(CancellationToken cancellationToken)
    {
        const int Width = 8_193;
        const int Height = 3;
        const int RequestLimit = 8_192;
        var destination = new RequestTrackingWriter();
        var options = CreateOptions(new(Width, Height), PackedBits, "DNG Sensor");
        var samples = new ushort[Width * Height];
        const int mask = (1 << PackedBits) - 1;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)(index & mask);
        }

        DngImages.EncodeBayerRaw(samples, options, DngBayerPattern.Gbrg, destination, cancellationToken);

        await Assert.That(destination.LargestRequest).IsLessThanOrEqualTo(RequestLimit);
        await Assert.That(DecodesExactly(destination.WrittenMemory.Span, samples, options, 1, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that invalid sample values and cancellation do not write a partial header.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBayerRaw_InvalidOrPreCancelled_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        const ushort FirstInvalidCode = 0x1000;
        var destination = new ArrayBufferWriter<byte>();
        var options = CreateOptions(new(1, 1), PackedBits, "Bayer");
        var canceled = new CancellationToken(canceled: true);

        await Assert.That(() => DngImages.EncodeBayerRaw([FirstInvalidCode], options, DngBayerPattern.Rggb, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => DngImages.EncodeBayerRaw([0], options, DngBayerPattern.Rggb, destination, canceled)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks range validation in the vector body, not only the scalar tail.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBayerRaw_OutOfRangeSampleInVectorBody_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        const int Width = 128;
        const int InvalidIndex = 63;
        const ushort FirstInvalidCode = 0x0100;
        var destination = new ArrayBufferWriter<byte>();
        var options = CreateOptions(new(Width, 1), ByteBits, "Bayer");
        var samples = new ushort[Width];
        samples[InvalidIndex] = FirstInvalidCode;

        await Assert.That(() => DngImages.EncodeBayerRaw(samples, options, DngBayerPattern.Rggb, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a zero color calibration rather than writing an unusable camera profile.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeLinearRawRedGreenBlue_SingularColorMatrix_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        const int MatrixElements = 9;
        var destination = new ArrayBufferWriter<byte>();
        var matrix = new DngSignedRational[MatrixElements];
        matrix.AsSpan().Fill(new(0, 1));
        var options = CreateOptions(new(1, 1), WordBits, "RGB") with { ColorMatrix1 = matrix };

        await Assert.That(() => DngImages.EncodeLinearRawRedGreenBlue([0, 0, 0], options, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Generates shrinkable unsigned raw values at every supported precision.</summary>
    /// <param name="linearRedGreenBlue">Whether the generated pixels have three samples rather than one.</param>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>A task representing the property assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeRaw_GeneratedImages_RoundTripsExactly(bool linearRedGreenBlue, CancellationToken cancellationToken)
    {
        var shapes = Gen.Select(
            Gen.Int[1, GeneratedEdge],
            Gen.Int[1, GeneratedEdge],
            Gen.Int[ByteBits, WordBits],
            static (width, height, bits) => new RawShape(new(width, height), bits));
        var channels = linearRedGreenBlue ? RedGreenBlueChannels : 1;
        var images = Gen.SelectMany(
            shapes,
            shape => Gen.Int[0, (1 << shape.Bits) - 1].Array[shape.Size.Width * shape.Size.Height * channels],
            static (shape, samples) => new GeneratedRaw(shape, samples));
        await Assert.That(() => images.Sample(
            image => RoundTrips(image, linearRedGreenBlue, cancellationToken),
            seed: Seed,
            iter: GeneratedCases,
            threads: 1)).ThrowsNothing();
    }

    /// <summary>Decodes generated Bayer or linear red-green-blue sensor values after writing them.</summary>
    /// <param name="image">The dimensions, precision and samples.</param>
    /// <param name="linearRedGreenBlue">Whether the image uses interleaved linear red-green-blue.</param>
    /// <param name="cancellationToken">Cancels the generated round trip.</param>
    /// <returns>Whether the image exactly preserves dimensions, channels and every sample.</returns>
    private static bool RoundTrips(GeneratedRaw image, bool linearRedGreenBlue, CancellationToken cancellationToken)
    {
        var (shape, generated) = image;
        var (size, bits) = shape;
        var options = CreateOptions(size, bits, "CsCheck DNG");
        var samples = new ushort[generated.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)generated[index];
        }

        var destination = new ArrayBufferWriter<byte>();
        if (linearRedGreenBlue)
        {
            DngImages.EncodeLinearRawRedGreenBlue(samples, options, destination, cancellationToken);
        }
        else
        {
            DngImages.EncodeBayerRaw(samples, options, DngBayerPattern.Bggr, destination, cancellationToken);
        }

        var encoded = destination.WrittenSpan;
        return DngImages.ReadUniqueCameraModel(encoded, cancellationToken).SequenceEqual("CsCheck DNG"u8)
            && DecodesExactly(encoded, samples, options, linearRedGreenBlue ? RedGreenBlueChannels : 1, cancellationToken);
    }

    /// <summary>Compares decoded raw channel values and geometry with the original input.</summary>
    /// <param name="source">The encoded DNG.</param>
    /// <param name="expected">The unsigned raw source samples.</param>
    /// <param name="options">The original image dimensions and sample precision.</param>
    /// <param name="channels">The expected number of samples per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether all expected raw geometry and sample values match.</returns>
    private static bool DecodesExactly(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<ushort> expected,
        DngRawEncodingOptions options,
        int channels,
        CancellationToken cancellationToken)
    {
        var samples = new uint[expected.Length];
        var layout = DngImages.DecodeRaw(source, samples, cancellationToken);
        var equal = layout.Size == options.Size && layout.BitsPerSample == options.BitsPerSample && layout.SamplesPerPixel == channels;
        for (var index = 0; index < expected.Length; index++)
        {
            equal &= samples[index] == expected[index];
        }

        return equal;
    }

    /// <summary>Builds a synthetic calibration with a signed off-diagonal coefficient.</summary>
    /// <param name="size">The raw image dimensions.</param>
    /// <param name="bits">The precision of the stored samples.</param>
    /// <param name="camera">The TIFF ASCII camera model.</param>
    /// <returns>The input options for an unsigned test image.</returns>
    private static DngRawEncodingOptions CreateOptions(ImageSize size, int bits, string camera)
    {
        DngSignedRational[] matrix = [new(1, 1), new(-1, 1), new(0, 1), new(0, 1), new(1, 1), new(0, 1), new(0, 1), new(0, 1), new(1, 1)];
        return new(size, bits, camera, matrix, DngCalibrationIlluminant.D65, 0, (ushort)((1 << bits) - 1), 1);
    }

    /// <summary>Reads the first strip of a known single-strip file without using the library TIFF reader.</summary>
    /// <param name="source">The encoded DNG fixture.</param>
    /// <returns>The stored raw sample bytes.</returns>
    private static ReadOnlySpan<byte> FirstStrip(ReadOnlySpan<byte> source)
    {
        var entry = FindEntry(source, StripOffsetsTag);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[^sizeof(uint)..]);
        return source[(int)offset..];
    }

    /// <summary>Reads the three SHORT black level values directly from the encoded TIFF field.</summary>
    /// <param name="source">The encoded linear red-green-blue fixture.</param>
    /// <returns>All three little-endian SHORT values.</returns>
    private static ReadOnlySpan<byte> BlackLevels(ReadOnlySpan<byte> source)
    {
        var entry = FindEntry(source, BlackLevelTag);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[^sizeof(uint)..]);
        return source.Slice((int)offset, RedGreenBlueChannels * sizeof(ushort));
    }

    /// <summary>Reads the TIFF type and first signed fractions of ColorMatrix1 directly from the file.</summary>
    /// <param name="source">The encoded DNG fixture.</param>
    /// <returns>The matrix tag's type, count and first two coefficients.</returns>
    private static MatrixField ReadMatrixField(ReadOnlySpan<byte> source)
    {
        var entry = FindEntry(source, ColorMatrixTag);
        var type = BinaryPrimitives.ReadUInt16LittleEndian(entry[sizeof(ushort)..]);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(entry[sizeof(uint)..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[^sizeof(uint)..]);
        var values = source[(int)offset..];
        return new(type, count, ReadRational(values), ReadRational(values[sizeof(ulong)..]));
    }

    /// <summary>Reads a signed rational from a known-good TIFF buffer.</summary>
    /// <param name="value">The bytes starting at the numerator.</param>
    /// <returns>The exact signed TIFF fraction.</returns>
    private static DngSignedRational ReadRational(ReadOnlySpan<byte> value) =>
        new(BinaryPrimitives.ReadInt32LittleEndian(value), BinaryPrimitives.ReadInt32LittleEndian(value[sizeof(int)..]));

    /// <summary>Finds a classic TIFF field by walking the directory count and 12-byte entries.</summary>
    /// <param name="source">The encoded DNG fixture.</param>
    /// <param name="tag">The numeric TIFF field identifier.</param>
    /// <returns>The complete encoded entry.</returns>
    /// <exception cref="InvalidDataException">The expected tag was not written.</exception>
    private static ReadOnlySpan<byte> FindEntry(ReadOnlySpan<byte> source, ushort tag)
    {
        const int EntryBytes = 12;
        var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]);
        var entries = source[(offset + sizeof(ushort))..];
        for (var index = 0; index < count; index++)
        {
            var entry = entries.Slice(index * EntryBytes, EntryBytes);
            if (BinaryPrimitives.ReadUInt16LittleEndian(entry) == tag)
            {
                return entry;
            }
        }

        throw new InvalidDataException("The fixture has no requested TIFF tag.");
    }

    /// <summary>A generated raw layout with dimensions and precision.</summary>
    /// <param name="Size">The dimensions in pixels.</param>
    /// <param name="Bits">The raw bits per sample.</param>
    private readonly record struct RawShape(ImageSize Size, int Bits);

    /// <summary>The fields read from the written ColorMatrix1 entry.</summary>
    /// <param name="Type">The TIFF field type code.</param>
    /// <param name="Count">The number of elements in the matrix.</param>
    /// <param name="FirstCoefficient">The first exact rational coefficient.</param>
    /// <param name="SecondCoefficient">The second exact rational coefficient.</param>
    private readonly record struct MatrixField(
        ushort Type,
        uint Count,
        DngSignedRational FirstCoefficient,
        DngSignedRational SecondCoefficient);

    /// <summary>Collects the output while recording the largest contiguous request.</summary>
    private sealed class RequestTrackingWriter : IBufferWriter<byte>
    {
        /// <summary>The accumulated test output.</summary>
        private readonly ArrayBufferWriter<byte> _buffer = new();

        /// <summary>Gets the largest requested span or memory length.</summary>
        internal int LargestRequest { get; private set; }

        /// <summary>Gets the encoded bytes written to the collector.</summary>
        internal ReadOnlyMemory<byte> WrittenMemory => _buffer.WrittenMemory;

        /// <inheritdoc/>
        public void Advance(int count) => _buffer.Advance(count);

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint)
        {
            LargestRequest = Math.Max(LargestRequest, sizeHint);
            return _buffer.GetMemory(sizeHint);
        }

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint)
        {
            LargestRequest = Math.Max(LargestRequest, sizeHint);
            return _buffer.GetSpan(sizeHint);
        }
    }

    /// <summary>One generated raw sample sequence and its layout.</summary>
    /// <param name="Shape">The stored size and precision.</param>
    /// <param name="Samples">The generated samples in row order.</param>
    private sealed record GeneratedRaw(RawShape Shape, int[] Samples);
}
