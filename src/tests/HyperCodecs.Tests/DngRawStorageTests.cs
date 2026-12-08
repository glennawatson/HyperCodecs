// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Dng;

namespace HyperCodecs.Tests;

/// <summary>Round-trips raw sensor samples through every supported storage layout and rejects damaged layouts.</summary>
public sealed class DngRawStorageTests
{
    /// <summary>The width of the test images.</summary>
    private const int ImageWidth = 70;

    /// <summary>The height of the test images.</summary>
    private const int ImageHeight = 5;

    /// <summary>The number of rows in each test strip.</summary>
    private const int StripRows = 2;

    /// <summary>The width and height of each test tile.</summary>
    private const int TileEdge = 40;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of red, green and blue samples.</summary>
    private const int ColourSamples = 3;

    /// <summary>The 32-bit sample precision.</summary>
    private const int DoubleWordBits = 32;

    /// <summary>The tile edge that cannot be allocated.</summary>
    private const uint HugeTile = 100_000;

    /// <summary>The photometric code for a colour filter array.</summary>
    private const ushort ColorFilterArray = 32_803;

    /// <summary>The photometric code for linear raw samples.</summary>
    private const ushort LinearRaw = 34_892;

    /// <summary>The lossless JPEG sample precision used by the compressed tests.</summary>
    private const int JpegBits = 12;

    /// <summary>The reconstructed value of every sample in the compressed tests.</summary>
    private const uint JpegMidpoint = 0x800;

    /// <summary>The compressed test image width.</summary>
    private const int JpegWidth = 6;

    /// <summary>The compressed test image height.</summary>
    private const int JpegHeight = 4;

    /// <summary>The raw directory edits that must be rejected as invalid data.</summary>
    private static readonly Dictionary<string, Action<DngComposer, int>> InvalidEdits = new(StringComparer.Ordinal)
    {
        ["bits-low"] = static (composer, raw) => Replace(composer, raw, DngComposer.BitsPerSample, 0x04),
        ["bits-high"] = static (composer, raw) => Replace(composer, raw, DngComposer.BitsPerSample, 0x21),
        ["format-signed"] = static (composer, raw) => composer.Short(raw, DngComposer.SampleFormat, 0x02),
        ["bits-count"] = static (composer, raw) => Replace(composer, raw, DngComposer.BitsPerSample, 0x08, 0x08),
        ["bits-inconsistent"] = static (composer, raw) =>
        {
            Replace(composer, raw, DngComposer.SamplesPerPixel, ColourSamples);
            Replace(composer, raw, DngComposer.Photometric, LinearRaw);
            Replace(composer, raw, DngComposer.BitsPerSample, 0x08, 0x08, 0x0C);
        },
        ["cfa-three-samples"] = static (composer, raw) => Replace(composer, raw, DngComposer.SamplesPerPixel, ColourSamples),
        ["active-count"] = static (composer, raw) => composer.Short(raw, DngComposer.ActiveArea, 0, 0, 0x05),
        ["active-type"] = static (composer, raw) => composer.Bytes(raw, DngComposer.ActiveArea, 0, 0, 0x05, 0x05),
        ["active-right"] = static (composer, raw) => composer.Short(raw, DngComposer.ActiveArea, 0, 0x0A, 0x05, 0x0A),
        ["active-bottom"] = static (composer, raw) => composer.Short(raw, DngComposer.ActiveArea, 0x05, 0, 0x05, 0x0A),
        ["active-wide"] = static (composer, raw) => composer.Short(raw, DngComposer.ActiveArea, 0, 0, 0x04, ImageWidth + 1),
        ["active-tall"] = static (composer, raw) => composer.Short(raw, DngComposer.ActiveArea, 0, 0, ImageHeight + 1, 0x04),
        ["compression-count"] = static (composer, raw) => Replace(composer, raw, DngComposer.Compression, 1, 1),
        ["planar-three"] = static (composer, raw) => composer.Short(raw, DngComposer.PlanarConfiguration, 0x03),
        ["rows-zero"] = static (composer, raw) => Replace(composer, raw, DngComposer.RowsPerStrip, 0),
        ["segment-counts"] = static (composer, raw) => ReplaceLong(composer, raw, DngComposer.StripByteCounts, 1),
        ["segment-empty"] = static (composer, raw) => ReplaceLong(composer, raw, DngComposer.StripByteCounts, 0, 0, 0),
        ["segment-outside"] = static (composer, raw) => ReplaceLong(composer, raw, DngComposer.StripOffsets, 0x7FFFFFF, 0x7FFFFFF, 0x7FFFFFF),
        ["segment-short"] = static (composer, raw) => ReplaceLong(composer, raw, DngComposer.StripByteCounts, 1, 1, 1),
        ["segment-extra"] = static (composer, raw) => ReplaceLong(composer, raw, DngComposer.StripByteCounts, 0x8D, 0x8D, 0x47),
        ["tile-huge"] = static (composer, raw) =>
        {
            var blob = composer.AddBlob(new byte[ByteBits]);
            composer.Remove(raw, DngComposer.StripOffsets);
            composer.Remove(raw, DngComposer.StripByteCounts);
            composer.Remove(raw, DngComposer.RowsPerStrip);
            composer.Long(raw, DngComposer.TileWidth, HugeTile);
            composer.Long(raw, DngComposer.TileHeight, HugeTile);
            composer.Segments(raw, DngComposer.TileOffsets, DngComposer.TileByteCounts, blob);
        },
    };

    /// <summary>The raw directory edits that must be rejected as unsupported.</summary>
    private static readonly Dictionary<string, Action<DngComposer, int>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["float"] = static (composer, raw) => composer.Short(raw, DngComposer.SampleFormat, 0x03),
        ["compression"] = static (composer, raw) => Replace(composer, raw, DngComposer.Compression, 0x05),
        ["fill-order"] = static (composer, raw) => composer.Short(raw, DngComposer.FillOrder, 0x02),
        ["row-interleave"] = static (composer, raw) => composer.Short(raw, DngComposer.RowInterleaveFactor, 0x02),
        ["sub-tile-count"] = static (composer, raw) => composer.Short(raw, DngComposer.SubTileBlockSize, 1, 1, 1),
        ["sub-tile-rows"] = static (composer, raw) => composer.Short(raw, DngComposer.SubTileBlockSize, 0x02, 1),
        ["sub-tile-columns"] = static (composer, raw) => composer.Short(raw, DngComposer.SubTileBlockSize, 1, 0x02),
    };

    /// <summary>Gets the names of the invalid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the names of the unsupported cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Reads samples of every precision, byte order, plane layout and segment shape exactly.</summary>
    /// <param name="bits">The sample precision.</param>
    /// <param name="bigEndian">Whether the file uses big-endian integers.</param>
    /// <param name="samples">The samples per pixel.</param>
    /// <param name="planar">Whether samples are stored in separate planes.</param>
    /// <param name="tile">The tile edge, or zero for strips.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x08, false, 1, false, 0)]
    [Arguments(0x08, true, ColourSamples, true, 0)]
    [Arguments(0x08, false, ColourSamples, false, TileEdge)]
    [Arguments(0x08, true, 1, false, TileEdge)]
    [Arguments(0x0A, false, 1, false, 0)]
    [Arguments(0x0A, true, ColourSamples, true, TileEdge)]
    [Arguments(0x0C, false, ColourSamples, false, 0)]
    [Arguments(0x0C, true, 1, false, TileEdge)]
    [Arguments(0x10, false, 1, false, 0)]
    [Arguments(0x10, true, 1, false, 0)]
    [Arguments(0x10, false, ColourSamples, true, 0)]
    [Arguments(0x10, true, ColourSamples, false, TileEdge)]
    [Arguments(DoubleWordBits, false, 1, false, 0)]
    [Arguments(DoubleWordBits, true, 1, false, 0)]
    [Arguments(DoubleWordBits, false, ColourSamples, true, TileEdge)]
    [Arguments(DoubleWordBits, true, ColourSamples, false, 0)]
    public async Task DecodeRaw_Storage_RoundTrips(int bits, bool bigEndian, int samples, bool planar, int tile, CancellationToken cancellationToken)
    {
        var (composer, _, expected) = Compose(new(samples, bits, planar, tile, bigEndian));
        var file = composer.Build();
        var layout = DngImages.GetRawLayout(file, cancellationToken);
        var decoded = new uint[layout.SampleCount];
        _ = DngImages.DecodeRaw(file, decoded, cancellationToken);
        await Assert.That(layout.Size).IsEqualTo(new(ImageWidth, ImageHeight));
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Accepts the optional ordering tags when they hold their default values.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeRaw_DefaultOrderingTags_AreAccepted(CancellationToken cancellationToken)
    {
        var (composer, raw, expected) = Compose(new(1, ByteBits, false, 0, false));
        composer.Short(raw, DngComposer.FillOrder, 1);
        composer.Short(raw, DngComposer.RowInterleaveFactor, 1);
        composer.Short(raw, DngComposer.SubTileBlockSize, 1, 1);
        composer.Short(raw, DngComposer.ActiveArea, 1, 1, ImageHeight, ImageWidth);
        var file = composer.Build();
        var decoded = new uint[ImageWidth * ImageHeight];
        var layout = DngImages.DecodeRaw(file, decoded, cancellationToken);
        await Assert.That(layout.ActiveLeft).IsEqualTo(1);
        await Assert.That(layout.ActiveSize).IsEqualTo(new(ImageWidth - 1, ImageHeight - 1));
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects raw layouts with damaged fields.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task DecodeRaw_DamagedLayout_Throws(string name, CancellationToken cancellationToken)
    {
        var (composer, raw, _) = Compose(new(1, ByteBits, false, 0, false));
        InvalidEdits[name](composer, raw);
        var file = composer.Build();
        var decoded = new uint[ImageWidth * ImageHeight * ColourSamples];
        await Assert.That(() => DngImages.DecodeRaw(file, decoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects raw layouts that cannot be decoded as unsigned integers.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task DecodeRaw_UnsupportedLayout_Throws(string name, CancellationToken cancellationToken)
    {
        var (composer, raw, _) = Compose(new(1, ByteBits, false, 0, false));
        UnsupportedEdits[name](composer, raw);
        var file = composer.Build();
        var decoded = new uint[ImageWidth * ImageHeight];
        await Assert.That(() => DngImages.DecodeRaw(file, decoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes lossless JPEG strips for interleaved and planar samples.</summary>
    /// <param name="samples">The samples per pixel.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(ColourSamples)]
    public async Task DecodeRaw_LosslessJpeg_ReconstructsMidpoints(int samples, CancellationToken cancellationToken)
    {
        var file = ComposeJpeg(samples, JpegBits, JpegBits, 0);
        var decoded = new uint[JpegWidth * JpegHeight * samples];
        _ = DngImages.DecodeRaw(file, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().ContainsAnyExcept(JpegMidpoint)).IsFalse();
    }

    /// <summary>Rejects lossless JPEG strips that disagree with the directory.</summary>
    /// <param name="declaredBits">The precision in the TIFF directory.</param>
    /// <param name="jpegBits">The precision in the JPEG frame.</param>
    /// <param name="widthChange">The amount added to the JPEG frame width.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x0E, JpegBits, 0)]
    [Arguments(JpegBits, JpegBits, 1)]
    public async Task DecodeRaw_LosslessJpegMismatch_Throws(int declaredBits, int jpegBits, int widthChange, CancellationToken cancellationToken)
    {
        var file = ComposeJpeg(1, declaredBits, jpegBits, widthChange);
        var decoded = new uint[JpegWidth * JpegHeight];
        await Assert.That(() => DngImages.DecodeRaw(file, decoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a JPEG frame that is not lossless.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeRaw_NonLosslessJpegFrame_Throws(CancellationToken cancellationToken)
    {
        var file = ComposeJpeg(1, JpegBits, JpegBits, 0, frameMarker: 0xC1);
        var decoded = new uint[JpegWidth * JpegHeight];
        await Assert.That(() => DngImages.DecodeRaw(file, decoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a sample count that cannot index a managed span.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SampleCount_TooLarge_Throws()
    {
        await Assert.That(static () => new DngRawLayout(new(int.MaxValue, 0x02), 1, ByteBits, false, true, 0, 0, default).SampleCount).Throws<InvalidDataException>();
        await Assert.That(static () => new DngRawLayout(new(0x04, 0x04), 0, ByteBits, false, true, 0, 0, default).SampleCount).Throws<InvalidDataException>();
    }

    /// <summary>Returns every Bayer pattern and rejects an unknown one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPattern_EachBayerPattern_ReturnsPlaneIndices()
    {
        await Assert.That(DngRawWriter.GetPattern(DngBayerPattern.Rggb)).IsEqualTo(0x02010100U);
        await Assert.That(DngRawWriter.GetPattern(DngBayerPattern.Bggr)).IsEqualTo(0x00010102U);
        await Assert.That(DngRawWriter.GetPattern(DngBayerPattern.Grbg)).IsEqualTo(0x01020001U);
        await Assert.That(DngRawWriter.GetPattern(DngBayerPattern.Gbrg)).IsEqualTo(0x01000201U);
        await Assert.That(static () => DngRawWriter.GetPattern((DngBayerPattern)0x63)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Replaces a short field.</summary>
    /// <param name="composer">The file composer.</param>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The new values.</param>
    private static void Replace(DngComposer composer, int directory, ushort tag, params ushort[] values)
    {
        composer.Remove(directory, tag);
        composer.Short(directory, tag, values);
    }

    /// <summary>Replaces a long field.</summary>
    /// <param name="composer">The file composer.</param>
    /// <param name="directory">The directory index.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The new values.</param>
    private static void ReplaceLong(DngComposer composer, int directory, ushort tag, params uint[] values)
    {
        composer.Remove(directory, tag);
        composer.Long(directory, tag, values);
    }

    /// <summary>Builds a file with raw samples stored as the layout describes.</summary>
    /// <param name="image">The storage layout.</param>
    /// <returns>The composer, the raw directory index and the expected samples.</returns>
    private static RawFile Compose(RawImage image)
    {
        var composer = new DngComposer(image.BigEndian);
        var root = composer.AddDirectory();
        var raw = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, 1, 0x04, 0, 0);
        composer.Pointers(root, DngComposer.SubImageFileDirectories, raw);
        composer.Long(raw, DngComposer.NewSubfileType, 0);
        composer.Long(raw, DngComposer.Width, ImageWidth);
        composer.Long(raw, DngComposer.Height, ImageHeight);
        composer.Short(raw, DngComposer.BitsPerSample, [.. Enumerable.Repeat((ushort)image.Bits, image.Samples)]);
        composer.Short(raw, DngComposer.Compression, 1);
        composer.Short(raw, DngComposer.Photometric, image.Samples == 1 ? ColorFilterArray : LinearRaw);
        composer.Short(raw, DngComposer.SamplesPerPixel, (ushort)image.Samples);
        if (image.Planar)
        {
            composer.Short(raw, DngComposer.PlanarConfiguration, 0x02);
        }

        var random = new SeededRandom(image.Bits + image.Samples + image.Tile);
        var expected = new uint[ImageWidth * ImageHeight * image.Samples];
        Span<byte> word = stackalloc byte[sizeof(uint)];
        for (var index = 0; index < expected.Length; index++)
        {
            random.NextBytes(word);
            var value = BinaryPrimitives.ReadUInt32LittleEndian(word);
            expected[index] = image.Bits == DoubleWordBits ? value : value & ((1U << image.Bits) - 1);
        }

        var blobs = BuildSegments(image, expected, composer);
        if (image.Tile == 0)
        {
            composer.Long(raw, DngComposer.RowsPerStrip, StripRows);
            composer.Segments(raw, DngComposer.StripOffsets, DngComposer.StripByteCounts, blobs);
        }
        else
        {
            composer.Long(raw, DngComposer.TileWidth, (uint)image.Tile);
            composer.Long(raw, DngComposer.TileHeight, (uint)image.Tile);
            composer.Segments(raw, DngComposer.TileOffsets, DngComposer.TileByteCounts, blobs);
        }

        return new(composer, raw, expected);
    }

    /// <summary>Encodes every strip or tile of every plane.</summary>
    /// <param name="image">The storage layout.</param>
    /// <param name="expected">The sample values.</param>
    /// <param name="composer">The composer that owns the blocks.</param>
    /// <returns>The block indices in file order.</returns>
    private static int[] BuildSegments(RawImage image, uint[] expected, DngComposer composer)
    {
        var planes = image.Planar ? image.Samples : 1;
        var segmentWidth = image.Tile == 0 ? ImageWidth : image.Tile;
        var segmentHeight = image.Tile == 0 ? StripRows : image.Tile;
        var columns = ((ImageWidth - 1) / segmentWidth) + 1;
        var rows = ((ImageHeight - 1) / segmentHeight) + 1;
        var blobs = new List<int>();
        for (var plane = 0; plane < planes; plane++)
        {
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var top = row * segmentHeight;
                    var storedHeight = image.Tile == 0 ? Math.Min(segmentHeight, ImageHeight - top) : segmentHeight;
                    var area = new SegmentArea(column * segmentWidth, top, segmentWidth, storedHeight, plane);
                    blobs.Add(composer.AddBlob(EncodeSegment(image, expected, area)));
                }
            }
        }

        return [.. blobs];
    }

    /// <summary>Encodes one strip or tile with padding as stored in a file.</summary>
    /// <param name="image">The storage layout.</param>
    /// <param name="expected">The sample values.</param>
    /// <param name="area">The segment bounds.</param>
    /// <returns>The encoded segment.</returns>
    private static byte[] EncodeSegment(RawImage image, uint[] expected, SegmentArea area)
    {
        var rowSamples = area.Width * (image.Planar ? 1 : image.Samples);
        var rowBytes = ((rowSamples * image.Bits) + ByteBits - 1) / ByteBits;
        var data = new byte[rowBytes * area.Height];
        var values = new uint[rowSamples];
        for (var row = 0; row < area.Height; row++)
        {
            FillRow(values, expected, image, area, row);
            Pack(values, image, data.AsSpan(row * rowBytes, rowBytes));
        }

        return data;
    }

    /// <summary>Copies one segment row of expected samples, using zero for padding outside the image.</summary>
    /// <param name="values">The row samples to fill.</param>
    /// <param name="expected">The sample values.</param>
    /// <param name="image">The storage layout.</param>
    /// <param name="area">The segment bounds.</param>
    /// <param name="row">The row within the segment.</param>
    private static void FillRow(uint[] values, uint[] expected, RawImage image, SegmentArea area, int row)
    {
        var channels = image.Planar ? 1 : image.Samples;
        for (var column = 0; column < area.Width; column++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var inside = area.X + column < ImageWidth && area.Y + row < ImageHeight;
                var index = ((((area.Y + row) * ImageWidth) + area.X + column) * image.Samples) + (image.Planar ? area.Plane : channel);
                values[(column * channels) + channel] = inside ? expected[index] : 0;
            }
        }
    }

    /// <summary>Packs one row of samples with the most significant bit first, or as whole words.</summary>
    /// <param name="values">The sample values.</param>
    /// <param name="image">The storage layout.</param>
    /// <param name="output">The row bytes.</param>
    private static void Pack(uint[] values, RawImage image, Span<byte> output)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (image.Bits == ByteBits)
            {
                output[index] = (byte)values[index];
            }
            else if (image.Bits == ByteBits * sizeof(ushort))
            {
                WriteWord(output[(index * sizeof(ushort))..], (ushort)values[index], image.BigEndian);
            }
            else if (image.Bits == DoubleWordBits)
            {
                WriteDoubleWord(output[(index * sizeof(uint))..], values[index], image.BigEndian);
            }
            else
            {
                PackBits(output, values[index], index * image.Bits, image.Bits);
            }
        }
    }

    /// <summary>Writes a two-byte sample.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="value">The sample.</param>
    /// <param name="bigEndian">Whether the file is big-endian.</param>
    private static void WriteWord(Span<byte> output, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(output, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(output, value);
        }
    }

    /// <summary>Writes a four-byte sample.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="value">The sample.</param>
    /// <param name="bigEndian">Whether the file is big-endian.</param>
    private static void WriteDoubleWord(Span<byte> output, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(output, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output, value);
        }
    }

    /// <summary>Writes the bits of one sample, most significant first.</summary>
    /// <param name="output">The row bytes.</param>
    /// <param name="value">The sample.</param>
    /// <param name="firstBit">The row bit position of the first bit.</param>
    /// <param name="bits">The sample precision.</param>
    private static void PackBits(Span<byte> output, uint value, int firstBit, int bits)
    {
        for (var bit = 0; bit < bits; bit++)
        {
            if (((value >> (bits - 1 - bit)) & 1) == 0)
            {
                continue;
            }

            var position = firstBit + bit;
            output[position / ByteBits] |= (byte)(0x80 >> (position % ByteBits));
        }
    }

    /// <summary>Builds a file whose raw strips use one-component lossless JPEG.</summary>
    /// <param name="samples">The samples per pixel.</param>
    /// <param name="declaredBits">The precision in the TIFF directory.</param>
    /// <param name="jpegBits">The precision in the JPEG frame.</param>
    /// <param name="widthChange">The amount added to the JPEG frame width.</param>
    /// <param name="frameMarker">The JPEG frame marker code.</param>
    /// <returns>The file.</returns>
    private static byte[] ComposeJpeg(int samples, int declaredBits, int jpegBits, int widthChange, byte frameMarker = 0xC3)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        var raw = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, 1, 0x04, 0, 0);
        composer.Pointers(root, DngComposer.SubImageFileDirectories, raw);
        composer.Long(raw, DngComposer.NewSubfileType, 0);
        composer.Long(raw, DngComposer.Width, JpegWidth);
        composer.Long(raw, DngComposer.Height, JpegHeight);
        composer.Short(raw, DngComposer.BitsPerSample, [.. Enumerable.Repeat((ushort)declaredBits, samples)]);
        composer.Short(raw, DngComposer.Compression, 0x07);
        composer.Short(raw, DngComposer.Photometric, samples == 1 ? ColorFilterArray : LinearRaw);
        composer.Short(raw, DngComposer.SamplesPerPixel, (ushort)samples);
        if (samples != 1)
        {
            composer.Short(raw, DngComposer.PlanarConfiguration, 0x02);
        }

        var blobs = new int[samples == 1 ? 1 : samples];
        for (var index = 0; index < blobs.Length; index++)
        {
            blobs[index] = composer.AddBlob(LosslessJpeg(JpegWidth + widthChange, JpegHeight, jpegBits, frameMarker));
        }

        composer.Segments(raw, DngComposer.StripOffsets, DngComposer.StripByteCounts, blobs);
        return composer.Build();
    }

    /// <summary>Writes a one-component lossless JPEG whose samples all decode to the precision midpoint.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="frameMarker">The frame marker code.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] LosslessJpeg(int width, int height, int precision, byte frameMarker)
    {
        List<byte> bytes = [0xFF, 0xD8, 0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01];
        bytes.AddRange(new byte[0x10]);
        bytes.AddRange([0xFF, frameMarker, 0x00, 0x0B, (byte)precision, (byte)(height >> ByteBits), (byte)height, (byte)(width >> ByteBits), (byte)width, 0x01, 0x01, 0x11, 0x00]);
        bytes.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x01, 0x00, 0x00]);
        var count = width * height;
        var entropy = new byte[((count - 1) / ByteBits) + 1];
        for (var bit = count; bit < entropy.Length * ByteBits; bit++)
        {
            entropy[bit / ByteBits] |= (byte)(0x80 >> (bit % ByteBits));
        }

        bytes.AddRange(entropy);
        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>Describes how raw samples are stored.</summary>
    /// <param name="Samples">The samples per pixel.</param>
    /// <param name="Bits">The sample precision.</param>
    /// <param name="Planar">Whether samples are stored in separate planes.</param>
    /// <param name="Tile">The tile edge, or zero for strips.</param>
    /// <param name="BigEndian">Whether integers are big-endian.</param>
    private readonly record struct RawImage(int Samples, int Bits, bool Planar, int Tile, bool BigEndian);

    /// <summary>A composed file with the samples it should decode to.</summary>
    /// <param name="Composer">The composer holding the directories.</param>
    /// <param name="Raw">The raw directory index.</param>
    /// <param name="Expected">The expected samples.</param>
    private readonly record struct RawFile(DngComposer Composer, int Raw, uint[] Expected);

    /// <summary>The bounds of one strip or tile.</summary>
    /// <param name="X">The first column.</param>
    /// <param name="Y">The first row.</param>
    /// <param name="Width">The stored width.</param>
    /// <param name="Height">The stored height.</param>
    /// <param name="Plane">The plane index.</param>
    private readonly record struct SegmentArea(int X, int Y, int Width, int Height, int Plane);
}
