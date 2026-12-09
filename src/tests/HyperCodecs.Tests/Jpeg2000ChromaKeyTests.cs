// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that JPX opacity keys preserve and compare native codes.</summary>
public sealed class Jpeg2000ChromaKeyTests
{
    /// <summary>Round-trips unsigned gray keys in native precision, including the wide sample path.</summary>
    /// <param name="bits">The file component precision.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(16)]
    [Arguments(38)]
    public async Task EncodeWidePlanarJpx_NativeKey_MasksOnlyMatchingSamples(int bits, CancellationToken token)
    {
        const int Side = 2;
        var size = new ImageSize(Side, Side);
        var key = 1L << (bits - 1);
        long[] samples = [key, key + 1, key - 1, key];
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(bits, false))];
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, default, default) { ChromaKey = new[] { key }, LayerRegistration = new(1, 1, 1, 1, 0, 0) };
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarJpx(samples, size, planes, Jpeg2000EncodingOptions.Default, file, encoded, token);

        var keyMatches = MatchesKey(encoded.WrittenSpan, key, bits, token);
        var image = ImageDecoders.Load(encoded.WrittenMemory, token);
        var pixelsMatch = MatchesPixels(image.Pixels.Span, samples, key, bits);
        await Assert.That(keyMatches && pixelsMatch).IsTrue();
        await Assert.That(image.Size).IsEqualTo(size);
    }

    /// <summary>Serializes a signed CIELab key with sign extension and compares its original codes.</summary>
    /// <param name="bits">The declared precision of the two signed chromatic planes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(13)]
    [Arguments(38)]
    public async Task EncodeWidePlanarJpx_SignedCieLabKey_PreservesTheWireSignAndOpacity(int bits, CancellationToken token)
    {
        const int Width = 2;
        const long Negative = -2;
        const int Alpha = ImageSize.PixelBytes - 1;
        var size = new ImageSize(Width, 1);
        Jpeg2000ComponentPlane[] planes = [
            new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.WordBits, false)),
            new(size, Width, 0, 0, 1, 1, new(bits, true)),
            new(size, Width * Width, 0, 0, 1, 1, new(bits, true))];
        var encoded = new ArrayBufferWriter<byte>();
        long[] key = [0, Negative, 0];
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { ChromaKey = key };
        Jpeg2000Encoder.EncodeWidePlanarJpx([0, 0, Negative, Negative + 1, 0, 0], size, planes, Jpeg2000EncodingOptions.Default, file, encoded, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(encoded.WrittenSpan, token);
        var recovered = new long[Jpeg2000Header.ColorComponents];
        metadata.CopyChromaKey(recovered, token);
        var offset = encoded.WrittenSpan.IndexOf("opct"u8) + sizeof(uint) + sizeof(ushort) + sizeof(ushort);
        var image = ImageDecoders.Load(encoded.WrittenMemory, token);

        await Assert.That(recovered.AsSpan().SequenceEqual(key)).IsTrue();
        await Assert.That(encoded.WrittenSpan[offset]).IsEqualTo(byte.MaxValue);
        await Assert.That(image.Pixels.Span[Alpha]).IsEqualTo((byte)0);
        await Assert.That(image.Pixels.Span[ImageSize.PixelBytes + Alpha]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Compares a key against each logical palette output rather than the index samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_PaletteKey_RequiresACompleteMatch(CancellationToken token)
    {
        const int Width = 3;
        const byte Red = 10;
        const byte Green = 20;
        const byte Blue = 30;
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream([0, 1, 0x02], new(new(Width, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, raw, token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        Jp2OpacityInput.WriteBox(defaults, "pclr"u8, [0, 0x03, 0x03, 0x07, 0x07, 0x07, Red, Green, Blue, Red, Green, Blue + 1, Red, Green, Blue]);
        Jp2OpacityInput.WriteBox(defaults, "cmap"u8, [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x02]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0x02, 0x03, Red, Green, Blue]);
        var source = JpxMetadataInput.Wrap(raw.WrittenSpan, defaults.WrittenSpan, [], layer.WrittenSpan);
        var image = ImageDecoders.Load(source, token);

        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([Red, Green, Blue, 0, Red, Green, Blue + 1, byte.MaxValue, Red, Green, Blue, 0])).IsTrue();
    }

    /// <summary>Reads a key whose precisions come from a decorrelated codestream.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyChromaKey_DecorrelatedCodestream_UsesTheOutputPrecisions(CancellationToken token)
    {
        const byte UnsignedByte = 0x07;
        const byte Value = 0x05;
        const int Components = 3;
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(new int[Components], new(1, 1), Components, Jpeg2000EncodingOptions.Default, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, Components, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(markers, 0xFF75, Jpeg2000DecorrelationInput.CollectionPayload([0, 1, 0x02], [0, 1, 0x02], 0, 0));
        var stream = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0x02, Components, Value, Value, Value]);
        var metadata = Jpeg2000Decoder.GetFileMetadata(JpxMetadataInput.Wrap(stream, defaults.WrittenSpan, [], layer.WrittenSpan), token);
        var recovered = new long[Components];

        metadata.CopyChromaKey(recovered, token);

        await Assert.That(recovered.AsSpan().SequenceEqual([Value, Value, Value])).IsTrue();
    }

    /// <summary>Rejects keys that are outside a component's native range.</summary>
    /// <param name="key">The supplied out-of-range sample.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(byte.MaxValue + 1L)]
    public async Task EncodePackedJpx_KeyOutsidePrecision_RejectsBeforeWriting(long key, CancellationToken token)
    {
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => Encode(destination, key, true, Jpeg2000EncodingOptions.Default, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a key in JP2 or a codestream that may change the key samples.</summary>
    /// <param name="jpx">Whether the invalid combination is irreversible JPX instead of JP2.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePacked_KeyRequiresReversibleJpx_RejectsBeforeWriting(bool jpx, CancellationToken token)
    {
        var destination = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { QuantizationStep = jpx ? 1 : 0 };
        await Assert.That(() => Encode(destination, 1, jpx, options, token)).Throws<ArgumentException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares both the metadata value and its signed or unsigned wire representation.</summary>
    /// <param name="file">The JPX wrapper.</param>
    /// <param name="key">The expected key code.</param>
    /// <param name="bits">The component precision.</param>
    /// <param name="token">Cancels metadata reads.</param>
    /// <returns>Whether the key and registration were written correctly.</returns>
    private static bool MatchesKey(ReadOnlySpan<byte> file, long key, int bits, CancellationToken token)
    {
        const ushort KeyFeature = 11;
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        Span<long> values = stackalloc long[1];
        metadata.CopyChromaKey(values, token);
        var keyBytes = (bits + Jpeg2000SamplePrecision.ByteBits - 1) / Jpeg2000SamplePrecision.ByteBits;
        var offset = file.IndexOf("opct"u8) + sizeof(uint);
        Span<byte> expected = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(expected, key);
        var fileType = file.IndexOf("jpxb"u8);
        var feature = file.IndexOf("rreq"u8) + sizeof(uint);
        return metadata.Registration is { IsIdentity: true } && values[0] == key && fileType < 0
            && file.Slice(offset + sizeof(ushort), keyBytes).SequenceEqual(expected[^keyBytes..])
            && file[feature..offset].IndexOf([(byte)(KeyFeature >> Jpeg2000SamplePrecision.ByteBits), (byte)KeyFeature]) >= 0;
    }

    /// <summary>Checks display bytes against rounded native values and exact transparency.</summary>
    /// <param name="pixels">The packed RGBA output.</param>
    /// <param name="samples">The original gray samples.</param>
    /// <param name="key">The native transparent value.</param>
    /// <param name="bits">The component precision.</param>
    /// <returns>Whether the output matches the reference calculation.</returns>
    private static bool MatchesPixels(ReadOnlySpan<byte> pixels, ReadOnlySpan<long> samples, long key, int bits)
    {
        var maximum = (1L << bits) - 1;
        for (var index = 0; index < samples.Length; index++)
        {
            var gray = (byte)(((samples[index] * byte.MaxValue) + (maximum >> 1)) / maximum);
            var alpha = samples[index] == key ? (byte)0 : byte.MaxValue;
            if (!pixels.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes).SequenceEqual([gray, gray, gray, alpha]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes one grayscale sample through the requested wrapper.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="key">The proposed colour key.</param>
    /// <param name="jpx">Whether to write JPX rather than JP2.</param>
    /// <param name="options">The codestream encoding settings.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void Encode(ArrayBufferWriter<byte> destination, long key, bool jpx, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, default, default) { ChromaKey = new[] { key } };
        var layout = new Jpeg2000PackedLayout(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        if (jpx)
        {
            Jpeg2000Encoder.EncodePackedJpx([1], layout, options, file, destination, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedJp2([1], layout, options, file, destination, token);
        }
    }
}
