// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex J reconstruction, validation and rejection of damaged transform headers.</summary>
public sealed class Jpeg2000DecorrelationDecoderTests
{
    /// <summary>The MCT marker code.</summary>
    private const ushort ArrayMarker = 0xFF74;

    /// <summary>The MCC marker code.</summary>
    private const ushort CollectionMarker = 0xFF75;

    /// <summary>The MCO marker code.</summary>
    private const ushort OrderMarker = 0xFF77;

    /// <summary>The CBD marker code.</summary>
    private const ushort DepthMarker = 0xFF78;

    /// <summary>The component descriptor for unsigned byte samples.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>The COD value that selects array decorrelation.</summary>
    private const byte ArrayTransform = 0x02;

    /// <summary>The COD value that selects no component transform.</summary>
    private const byte NoTransform = 0x00;

    /// <summary>The number of coded components in the generated streams.</summary>
    private const int CodedComponents = 0x02;

    /// <summary>The generated image width.</summary>
    private const int Width = 0x04;

    /// <summary>The size of the buffer that receives decoded samples.</summary>
    private const int BufferLength = 0x40;

    /// <summary>A coefficient large enough to overflow when added to its negative partner.</summary>
    private const double Huge = 1e308;

    /// <summary>The first array index used for matrices.</summary>
    private const byte MatrixIndex = 1;

    /// <summary>The first array index used for offsets.</summary>
    private const byte OffsetIndex = 0x02;

    /// <summary>The array kind of a matrix.</summary>
    private const byte MatrixKind = 1;

    /// <summary>The array kind of offsets.</summary>
    private const byte OffsetKind = 0x02;

    /// <summary>The offset of Psot within SOT.</summary>
    private const int TileSizeField = 0x06;

    /// <summary>The number of elements in a full two by two matrix.</summary>
    private const int MatrixCount = 0x04;

    /// <summary>The bytes of a marker code and length field.</summary>
    private const int SegmentHeader = 0x04;

    /// <summary>A reversible flag that the format does not define.</summary>
    private const byte UnknownFlag = 0x02;

    /// <summary>The number of stages that JPX Baseline does not allow.</summary>
    private const byte TwoStages = 0x02;

    /// <summary>The coded samples of the generated two-component streams.</summary>
    private static readonly int[] Coded = [-60, -4, 10, 100, 20, 6, -15, 30];

    /// <summary>The two coded components of the generated streams.</summary>
    private static readonly int[] Both = [0, 1];

    /// <summary>Rejects an MCC series that is truncated, out of order or incomplete.</summary>
    /// <param name="payload">The hexadecimal MCC marker payload.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0000")]
    [Arguments("00000000")]
    [Arguments("000100000000")]
    [Arguments("000000000100")]
    [Arguments("00000000000001")]
    [Arguments("0000000000000101")]
    public Task DecodePlanar_MalformedCollectionSeries_Throws(string payload, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, Convert.FromHexString(payload));
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects an MCT series that is truncated, mixes element types or uses a reserved type.</summary>
    /// <param name="first">The hexadecimal first MCT marker payload.</param>
    /// <param name="second">The hexadecimal second MCT marker payload, or empty for none.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000D", "")]
    [Arguments("000011010000000000000000", "")]
    [Arguments("00000D01000100000000000000", "00010501000000000000000000")]
    public Task DecodePlanar_MalformedArraySeries_Throws(string first, string second, CancellationToken token)
    {
        var markers = Standard(MatrixIndex, 0);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Convert.FromHexString(first));
        if (second.Length != 0)
        {
            Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Convert.FromHexString(second));
        }

        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects matrices and offset arrays that are the wrong size or hold values that cannot be used.</summary>
    /// <param name="kind">The array kind.</param>
    /// <param name="first">The first element.</param>
    /// <param name="second">The second element.</param>
    /// <param name="count">The number of elements written.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MatrixKind, 1.0, 0.0, 3)]
    [Arguments(MatrixKind, double.NaN, 0.0, 4)]
    [Arguments(MatrixKind, Huge, Huge, 4)]
    [Arguments(OffsetKind, 1.0, 0.0, 1)]
    public Task DecodePlanar_UnusableArray_Throws(byte kind, double first, double second, int count, CancellationToken token)
    {
        var markers = kind == MatrixKind ? Standard(MatrixIndex, 0) : Standard(0, OffsetIndex);
        var values = new double[count];
        values[0] = first;
        values[1 % count] = count == 1 ? first : second;
        values[^1] = count == MatrixCount ? 1 : values[^1];
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Jpeg2000DecorrelationInput.WriteDoubleArray(kind, kind == MatrixKind ? MatrixIndex : OffsetIndex, values));
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects an array transform whose MCO marker is absent.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_OrderingMissing_Throws(CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, Both, Both, 0, 0);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects an MCO marker when COD does not select array decorrelation.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_OrderingWithoutArrayCoding_Throws(CancellationToken token) => Reject(Standard(0, 0), NoTransform, token);

    /// <summary>Rejects an MCO list of the wrong shape and a list with no stages.</summary>
    /// <param name="payload">The hexadecimal MCO marker payload.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00")]
    [Arguments("01")]
    public Task DecodePlanar_MalformedOrdering_Throws(string payload, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, Both, Both, 0, 0);
        Jpeg2000DecorrelationInput.Write(markers, OrderMarker, Convert.FromHexString(payload));
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a second MCO marker.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_OrderingDuplicate_Throws(CancellationToken token)
    {
        var markers = Standard(0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a reserved precision descriptor in CBD.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_ReservedPrecision_Throws(CancellationToken token)
    {
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepthOnly(markers, CodedComponents, 0x7F);
        Collect(markers, Both, Both, 0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection whose control fields have the wrong size or an unknown flag.</summary>
    /// <param name="extra">Whether to append a stray byte instead of changing the reversible flag.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task DecodePlanar_MalformedCollectionControl_Throws(bool extra, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        var payload = Jpeg2000DecorrelationInput.CollectionPayload(Both, Both, 0, 0);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, extra ? ExtendedControl(payload) : Reversible(payload, UnknownFlag));
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection that does not use every coded component.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_InputsIncomplete_Throws(CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, [0], Both, 0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a CBD marker that is cut short, has no component count, has too many, or lists the wrong number of descriptors.</summary>
    /// <param name="payload">The hexadecimal CBD marker payload.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0001")]
    [Arguments("000007")]
    [Arguments("800007")]
    [Arguments("FFFF07")]
    [Arguments("000207")]
    public Task DecodePlanar_MalformedImageDepth_Throws(string payload, CancellationToken token)
    {
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.Write(markers, DepthMarker, Convert.FromHexString(payload));
        Collect(markers, Both, Both, 0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection that names more than one stage or an array kind other than decorrelation.</summary>
    /// <param name="field">The payload byte to change, where six is the stage count and seven is the kind.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(6)]
    [Arguments(7)]
    public async Task DecodePlanar_CollectionStageOrKindNotSupported_Throws(int field, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        var payload = Jpeg2000DecorrelationInput.CollectionPayload(Both, Both, 0, 0);
        payload[field] = TwoStages;
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, payload);
        Order(markers);
        var source = Build(markers, ArrayTransform, token);

        await Assert.That(() => Decode(source, 0, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a collection whose component index list is empty, too long for the collection, or counts more than any image holds.</summary>
    /// <param name="high">The first byte of the input count.</param>
    /// <param name="low">The second byte of the input count.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(0, byte.MaxValue)]
    [Arguments(0x7F, byte.MaxValue)]
    public Task DecodePlanar_InvalidInputListLength_Throws(byte high, byte low, CancellationToken token)
    {
        const int CountField = 8;
        var markers = Depths(CodedComponents);
        var payload = Jpeg2000DecorrelationInput.CollectionPayload(Both, Both, 0, 0);
        payload[CountField] = high;
        payload[CountField + 1] = low;
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, payload);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection that reads a coded component the tile does not have.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_InputBeyondTheCodedComponents_Throws(CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, [0, CodedComponents + 1], Both, 0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection whose inputs are sampled on different lattices.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_InputsOnDifferentLattices_Throws(CancellationToken token)
    {
        const int SecondComponentHorizontalSampling = Jp2PaletteInput.FirstPrecision + 4;
        var markers = Depths(CodedComponents);
        Collect(markers, Both, Both, 0, 0);
        Order(markers);
        var source = Build(markers, ArrayTransform, token);
        source[SecondComponentHorizontalSampling] = TwoStages;

        await Assert.That(() => Decode(source, 0, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a collection whose outputs repeat a component or name one past the declared components.</summary>
    /// <param name="second">The second output index.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(CodedComponents + 1)]
    public Task DecodePlanar_InvalidOutputIndex_Throws(int second, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, Both, [0, second], 0, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a collection that names a matrix array no marker defines.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_MatrixWithoutMarker_Throws(CancellationToken token)
    {
        const byte AbsentIndex = 5;
        var markers = Depths(CodedComponents);
        Collect(markers, Both, Both, AbsentIndex, 0);
        Order(markers);
        return Reject(markers, ArrayTransform, token);
    }

    /// <summary>Rejects a tile that declares more reconstructed components than it codes without an array transform.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DecodePlanar_UntransformedComponentCount_Throws(CancellationToken token) => Reject(Depths(CodedComponents + 1), NoTransform, token);

    /// <summary>Rejects transform stages and reversible arrays that JPX Baseline does not cover.</summary>
    /// <param name="reversible">Whether to flag the collection reversible instead of listing two stages.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodePlanar_UnsupportedTransform_Throws(bool reversible, CancellationToken token)
    {
        var markers = Depths(CodedComponents);
        var payload = Jpeg2000DecorrelationInput.CollectionPayload(Both, Both, 0, 0);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, reversible ? Reversible(payload, 1) : payload);
        Jpeg2000DecorrelationInput.Write(markers, OrderMarker, reversible ? [1, 0] : [TwoStages, 0, 1]);
        var source = Build(markers, ArrayTransform, token);

        await Assert.That(() => Decode(source, 0, token)).Throws<NotSupportedException>();
    }

    /// <summary>Writes the centred samples when no array transform is declared.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_NoOrdering_WritesCodedSamples(CancellationToken token)
    {
        var decoded = Decode(Build(Depths(CodedComponents), NoTransform, token), 0, token);

        await Assert.That(decoded[..(Width * CodedComponents)]).IsEquivalentTo([0, 0, 0x0A, 0x64, 0x14, 0x06, 0, 0x1E]);
    }

    /// <summary>Applies a matrix to a list whose inputs repeat a component, without double-counting it.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_RepeatedInput_UsesEveryColumn(CancellationToken token)
    {
        var markers = Depths(1);
        Collect(markers, [0, 1, 1], [0], MatrixIndex, 0);
        Order(markers);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Jpeg2000DecorrelationInput.WriteDoubleArray(MatrixKind, MatrixIndex, [1, 1, 1]));

        var decoded = Decode(Build(markers, ArrayTransform, token), 0, token);

        await Assert.That(decoded[0]).IsEqualTo(0);
    }

    /// <summary>Writes zero for a component that the collection does not produce.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_NullOutput_IsZero(CancellationToken token)
    {
        var markers = Depths(CodedComponents + 1);
        Collect(markers, Both, Both, MatrixIndex, 0);
        Order(markers);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Jpeg2000DecorrelationInput.WriteDoubleArray(MatrixKind, MatrixIndex, [1, 0, 0, 1]));

        var decoded = Decode(Build(markers, ArrayTransform, token), 0, token);

        await Assert.That(decoded.AsSpan(Width * CodedComponents, Width).SequenceEqual([0, 0, 0, 0])).IsTrue();
    }

    /// <summary>Fills an output that has no input with its offset alone.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_ExtraIdentityOutput_UsesTheOffset(CancellationToken token)
    {
        var markers = Depths(CodedComponents + 1);
        Collect(markers, Both, [0, 1, CodedComponents], 0, OffsetIndex);
        Order(markers);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Jpeg2000DecorrelationInput.WriteDoubleArray(OffsetKind, OffsetIndex, [0, 0, 0x2A]));

        var decoded = Decode(Build(markers, ArrayTransform, token), 0, token);

        await Assert.That(decoded.AsSpan(Width * CodedComponents, Width).SequenceEqual([0x2A, 0x2A, 0x2A, 0x2A])).IsTrue();
    }

    /// <summary>Accepts wide component indices and one precision descriptor per component.</summary>
    /// <param name="wide">Whether to use two-byte indices instead of a descriptor table.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodePlanar_IndexAndDescriptorForms_MatchTheNarrowForms(bool wide, CancellationToken token)
    {
        var markers = new ArrayBufferWriter<byte>();
        if (wide)
        {
            Jpeg2000DecorrelationInput.WriteImageDepthOnly(markers, CodedComponents, UnsignedByte);
            Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, Jpeg2000DecorrelationInput.CollectionPayload(Both, Both, 0, 0, true));
        }
        else
        {
            Jpeg2000DecorrelationInput.Write(markers, DepthMarker, [0, CodedComponents, UnsignedByte, UnsignedByte]);
            Collect(markers, Both, Both, 0, 0);
        }

        Order(markers);
        var decoded = Decode(Build(markers, ArrayTransform, token), 0, token);

        await Assert.That(decoded.AsSpan(0, Width * CodedComponents).SequenceEqual(Decode(Build(Standard(0, 0), ArrayTransform, token), 0, token).AsSpan(0, Width * CodedComponents))).IsTrue();
    }

    /// <summary>Skips tiles with no samples at the reduced resolution.</summary>
    /// <param name="collection">Whether to add an identity collection instead of leaving the components untransformed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodePlanar_EmptyReducedTile_IsSkipped(bool collection, CancellationToken token)
    {
        const int Levels = 2;
        int[] coded = [-60, -4, 10, 100];
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(1, 1), DecompositionLevels = Levels };
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(coded, new(Width, 1), 1, options, token);
        var markers = Depths(1);
        if (collection)
        {
            Collect(markers, [0], [0], 0, 0);
            Order(markers);
        }

        var decoded = Decode(WithTransform(raw, markers.WrittenSpan, collection ? ArrayTransform : NoTransform), 1, token);

        await Assert.That(decoded[..CodedComponents]).IsEquivalentTo([0, 0x0A]);
    }

    /// <summary>Reads a tile header that repeats the main quantization marker.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_TileQuantizationOverride_ResolvesTileDefaults(CancellationToken token)
    {
        var stream = Build(Standard(0, 0), ArrayTransform, token);
        var main = Jpeg2000Header.ReadMainHeader(stream, Jpeg2000Header.ReadSize(stream), true, token);
        var source = Jpeg2000DecorrelationInput.AddTile(stream, stream.AsSpan(main.QuantizationOffset - SegmentHeader, main.QuantizationLength + SegmentHeader), 0);

        var decoded = Decode(source, 0, token);
        var plain = Decode(stream, 0, token);

        await Assert.That(decoded.AsSpan(0, Width * CodedComponents).SequenceEqual(plain.AsSpan(0, Width * CodedComponents))).IsTrue();
    }

    /// <summary>Rejects extra bytes after the last packet of a tile.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_BytesAfterLastPacket_Throws(CancellationToken token)
    {
        var stream = Build(Depths(CodedComponents), NoTransform, token);
        var tile = stream.AsSpan().IndexOf<byte>([0xFF, 0x90, 0x00, 0x0A]);
        var end = stream.Length - sizeof(ushort);
        byte[] source = [.. stream[..end], 0x01, .. stream[end..]];
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(tile + TileSizeField), BinaryPrimitives.ReadUInt32BigEndian(stream.AsSpan(tile + TileSizeField)) + 1);

        await Assert.That(() => Decode(source, 0, token)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a tile that holds no coefficients.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_EmptyPackets_AreFlat(CancellationToken token)
    {
        int[] coded = [0, 0, 0, 0];
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(coded, new(Width, 1), new(Width, 1), 1, token);

        var decoded = Decode(WithTransform(raw, Depths(1).WrittenSpan, NoTransform), 0, token);

        await Assert.That(decoded[..Width]).IsEquivalentTo([0, 0, 0, 0]);
    }

    /// <summary>Applies an irreversible wavelet to a coded depth that needs 64-bit samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_IrreversibleWide_RoundTripsWithinTolerance(CancellationToken token)
    {
        const int Side = 8;
        const int CodedBits = 30;
        const int Offset = 1 << (CodedBits - 1);
        const long Stride = 40_503_197;
        const long Tolerance = 1L << 24;
        const byte UnsignedThirtyOneBits = 0x1E;
        var size = new ImageSize(Side, Side);
        long[] coded = [.. Enumerable.Range(0, Side * Side).Select(static value => (value * Stride % Offset) - (Offset >> 1))];
        Jpeg2000ComponentPlane[] plane = [new(size, 0, 0, 0, 1, 1, new(CodedBits, true))];
        var options = Jpeg2000EncodingOptions.Default with { TileSize = size, DecompositionLevels = 1, QuantizationStep = 1F };
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarCodestream(coded, size, plane, options, encoded, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, 1, UnsignedThirtyOneBits);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, Jpeg2000DecorrelationInput.CollectionPayload([0], [0], 0, 0));
        var source = Jpeg2000DecorrelationInput.AddMain(encoded.WrittenSpan, markers.WrittenSpan, false);
        var decoded = new long[Side * Side];

        _ = Jpeg2000Decoder.DecodeWidePlanar(source, decoded, token);

        var worst = 0L;
        for (var index = 0; index < decoded.Length; index++)
        {
            worst = Math.Max(worst, Math.Abs(decoded[index] - Math.Max(coded[index], 0)));
        }

        await Assert.That(worst).IsLessThan(Tolerance);
    }

    /// <summary>Rejects descriptors that overlap the codestream.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_DescriptorsOverlapStream_Throws(CancellationToken token)
    {
        var source = Build(Depths(CodedComponents), NoTransform, token);

        await Assert.That(() => DescribeOverlapping(source, token)).Throws<ArgumentException>();
    }

    /// <summary>Rejects reconstructed planes that cannot share one buffer.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_HugeImage_Throws(CancellationToken token)
    {
        const int Side = 0x8000;
        const int ImageWidth = 0x08;
        const int ImageHeight = 0x0C;
        const int TileWidth = 0x18;
        const int TileHeight = 0x1C;
        var source = Build(Depths(CodedComponents), NoTransform, token);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(ImageWidth), Side);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(ImageHeight), Side);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(TileWidth), Side);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(TileHeight), Side);

        await Assert.That(() => Describe(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reports the reconstructed component count and precisions of a transform image.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetComponentInformation_ArrayTransform_ReportsReconstructedComponents(CancellationToken token)
    {
        var source = Build(Standard(0, 0), ArrayTransform, token);
        var precisions = new Jpeg2000SamplePrecision[CodedComponents];

        var information = Jpeg2000Decoder.GetComponentInformation(source, precisions, token);

        await Assert.That(information.Components).IsEqualTo(CodedComponents);
        await Assert.That(precisions[0]).IsEqualTo(new(0x08, false));
    }

    /// <summary>Rejects a transform image with subsampled coded components in the component API.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetComponentInformation_SubsampledComponent_Throws(CancellationToken token)
    {
        const int FirstSampling = 0x2B;
        var source = Build(Standard(0, 0), ArrayTransform, token);
        source[FirstSampling] = 0x02;

        await Assert.That(() => GetComponentInformation(source, token)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes component planes of a transform image.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeComponents_ArrayTransform_MatchesPlanarDecode(CancellationToken token)
    {
        var source = Build(Standard(0, 0), ArrayTransform, token);
        var components = new int[BufferLength];

        var information = Jpeg2000Decoder.DecodeComponents(source, components, token);

        await Assert.That(information.Components).IsEqualTo(CodedComponents);
        await Assert.That(components).IsEquivalentTo(Decode(source, 0, token));
    }

    /// <summary>Rejects row delivery of a transform image, which cannot apply the array transform per row.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanarRows_ArrayTransform_Throws(CancellationToken token)
    {
        var source = Build(Standard(0, 0), ArrayTransform, token);

        await Assert.That(() => DeliverRows(source, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects destinations that overlap the encoded input.</summary>
    /// <param name="wide">Whether to use the 64-bit destination.</param>
    /// <param name="transform">Whether the stream has an array transform.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task DecodePlanar_DestinationOverlapsInput_Throws(bool wide, bool transform, CancellationToken token)
    {
        var source = transform ? Build(Standard(0, 0), ArrayTransform, token) : Build(Depths(CodedComponents), NoTransform, token);

        await Assert.That(() => DecodeOverlapping(source, wide, token)).Throws<ArgumentException>();
    }

    /// <summary>Reads component information with the destination sized for the reconstructed layout.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void GetComponentInformation(byte[] source, CancellationToken token)
    {
        var precisions = new Jpeg2000SamplePrecision[CodedComponents];
        _ = Jpeg2000Decoder.GetComponentInformation(source, precisions, token);
    }

    /// <summary>Asks for rows from a transform image.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DeliverRows(byte[] source, CancellationToken token)
    {
        var state = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(source, 0, static (scoped Jpeg2000PlanarRow _, scoped ref int count, CancellationToken _) => count++, ref state, token);
    }

    /// <summary>Decodes into a buffer that holds the encoded bytes.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="wide">Whether to decode 64-bit samples.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeOverlapping(byte[] source, bool wide, CancellationToken token)
    {
        if (wide)
        {
            var samples = new long[source.Length];
            var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
            source.CopyTo(bytes);
            _ = Jpeg2000Decoder.DecodeWidePlanar(bytes[..source.Length], samples, token);
            return;
        }

        var narrow = new int[source.Length];
        var narrowBytes = MemoryMarshal.AsBytes(narrow.AsSpan());
        source.CopyTo(narrowBytes);
        _ = Jpeg2000Decoder.DecodePlanar(narrowBytes[..source.Length], narrow, token);
    }

    /// <summary>Describes the planes of a stream in an exactly sized buffer.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels the call.</param>
    private static void Describe(byte[] source, CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[CodedComponents];
        _ = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
    }

    /// <summary>Describes a stream while the plane descriptors share its memory.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels the call.</param>
    private static void DescribeOverlapping(byte[] source, CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[source.Length];
        var bytes = MemoryMarshal.AsBytes(planes.AsSpan());
        source.CopyTo(bytes);
        _ = Jpeg2000Decoder.GetPlanarInformation(bytes[..source.Length], planes, token);
    }

    /// <summary>Decodes into a generous buffer.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="reduction">The number of resolutions to drop.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The decoded samples.</returns>
    private static int[] Decode(byte[] source, int reduction, CancellationToken token)
    {
        var decoded = new int[BufferLength];
        _ = Jpeg2000Decoder.DecodePlanar(source, decoded, reduction, token);
        return decoded;
    }

    /// <summary>Asserts that a stream with the given transform headers is rejected as damaged.</summary>
    /// <param name="markers">The transform markers.</param>
    /// <param name="transform">The COD transform value.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task Reject(ArrayBufferWriter<byte> markers, byte transform, CancellationToken token)
    {
        var source = Build(markers, transform, token);

        await Assert.That(() => Decode(source, 0, token)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a two-component stream around the supplied transform headers.</summary>
    /// <param name="markers">The transform markers.</param>
    /// <param name="transform">The COD transform value.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Build(ArrayBufferWriter<byte> markers, byte transform, CancellationToken token)
    {
        var size = new ImageSize(Width, 1);
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(Coded, size, size, CodedComponents, token);
        return WithTransform(raw, markers.WrittenSpan, transform);
    }

    /// <summary>Wraps the raw stream with the markers and chooses the COD multiple component transform byte.</summary>
    /// <param name="raw">The Part 1 stream.</param>
    /// <param name="markers">The transform markers.</param>
    /// <param name="transform">The COD transform value.</param>
    /// <returns>The Part 2 stream.</returns>
    private static byte[] WithTransform(byte[] raw, ReadOnlySpan<byte> markers, byte transform)
    {
        var stream = Jpeg2000DecorrelationInput.AddMain(raw, markers, false);
        Jpeg2000DecorrelationInput.SetTransform(stream, transform);
        return stream;
    }

    /// <summary>Writes a valid CBD marker for the given reconstructed component count.</summary>
    /// <param name="count">The reconstructed component count.</param>
    /// <returns>A marker buffer holding only CBD.</returns>
    private static ArrayBufferWriter<byte> Depths(int count)
    {
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepthOnly(markers, (byte)count, UnsignedByte);
        return markers;
    }

    /// <summary>Writes the single-stage MCO marker.</summary>
    /// <param name="markers">The marker destination.</param>
    private static void Order(ArrayBufferWriter<byte> markers) => Jpeg2000DecorrelationInput.Write(markers, OrderMarker, [1, 0]);

    /// <summary>Writes a collection of one stage.</summary>
    /// <param name="markers">The marker destination.</param>
    /// <param name="inputs">The input component indices.</param>
    /// <param name="outputs">The output component indices.</param>
    /// <param name="matrix">The matrix array index.</param>
    /// <param name="offset">The offset array index.</param>
    private static void Collect(ArrayBufferWriter<byte> markers, int[] inputs, int[] outputs, byte matrix, byte offset) =>
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, Jpeg2000DecorrelationInput.CollectionPayload(inputs, outputs, matrix, offset));

    /// <summary>Writes CBD, MCC and MCO markers for an array whose own marker the case adds.</summary>
    /// <param name="matrix">The matrix array index.</param>
    /// <param name="offset">The offset array index.</param>
    /// <returns>The marker buffer.</returns>
    private static ArrayBufferWriter<byte> Standard(byte matrix, byte offset)
    {
        var markers = Depths(CodedComponents);
        Collect(markers, Both, Both, matrix, offset);
        Order(markers);
        return markers;
    }

    /// <summary>Adds a stray byte after the control fields.</summary>
    /// <param name="payload">The collection payload.</param>
    /// <returns>The longer payload.</returns>
    private static byte[] ExtendedControl(byte[] payload) => [.. payload, 0];

    /// <summary>Sets the reversible flag in a collection payload.</summary>
    /// <param name="payload">The collection payload.</param>
    /// <param name="flag">The reversible value.</param>
    /// <returns>The modified payload.</returns>
    private static byte[] Reversible(byte[] payload, byte flag)
    {
        const int FromEnd = 3;
        payload[^FromEnd] = flag;
        return payload;
    }
}
