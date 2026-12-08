// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the metadata paths used to plan native PDF image rendering without pixel decoding.</summary>
public class Jpeg2000MetadataBenchmarks
{
    /// <summary>Reuses the destination for the one-pixel JPX CIELab image.</summary>
    private readonly ArrayBufferWriter<byte> _labWriter = new();

    /// <summary>The unwrapped grayscale source.</summary>
    private byte[] _raw = [];

    /// <summary>The JP2 wrapper with enumerated colour and alpha.</summary>
    private byte[] _jp2 = [];

    /// <summary>The JP2 wrapper with a byte-indexed palette.</summary>
    private byte[] _indexed = [];

    /// <summary>The JPX wrapper with an ICC profile and alpha.</summary>
    private byte[] _jpx = [];

    /// <summary>The JPX wrapper with explicit CIELab parameters.</summary>
    private byte[] _lab = [];

    /// <summary>The JPX wrapper with adjacent fragments in one media box.</summary>
    private byte[] _adjacent = [];

    /// <summary>The JPX wrapper with fragments separated by media-box headers.</summary>
    private byte[] _scattered = [];

    /// <summary>The reused assembly buffer for scattered fragments.</summary>
    private byte[] _assembly = [];

    /// <summary>The caller-owned RGBA destination for the scattered input.</summary>
    private byte[] _fragmentPixels = [];

    /// <summary>Gets original fixtures and builds a JPX image and an indexed JP2 image outside the timing window.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Components = 4;
        const int Sample = 128;
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _raw = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg2000.j2k"));
        _jp2 = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg2000-alpha.jp2"));
        _indexed = MakeIndexed(_raw);
        var profile = File.ReadAllBytes(Path.Combine(fixtures, "image-icc-srgb-v2-magic.icc"));
        var output = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(1, 1), Components, Jpeg2000SamplePrecision.ByteBits);
        var metadata = new Jpeg2000FileOptions(default, Jpeg2000AlphaAssociation.Straight, profile);
        Jpeg2000Encoder.EncodePackedJpx([Sample, Sample, Sample, byte.MaxValue], layout, Jpeg2000EncodingOptions.Default, metadata, output, CancellationToken.None);
        _jpx = output.WrittenSpan.ToArray();
        _lab = EncodeCieLabCore().ToArray();
        _adjacent = MakeFragmented(_raw, false);
        _scattered = MakeFragmented(_raw, true);
        _assembly = new byte[Jpeg2000Decoder.GetCodestreamScratchByteCount(_scattered, CancellationToken.None)];
        _fragmentPixels = new byte[ImageDecoders.GetSize(_scattered, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Inspects the geometry and implicit channels of a raw codestream.</summary>
    /// <returns>A checksum of the metadata.</returns>
    [Benchmark]
    public int ReadRaw() => ReadPresentation(_raw);

    /// <summary>Inspects a JP2 image's enumerated colour and alpha declarations.</summary>
    /// <returns>A checksum of the metadata.</returns>
    [Benchmark]
    public int ReadJp2() => ReadPresentation(_jp2);

    /// <summary>Inspects a JPX image's borrowed ICC profile and alpha declarations.</summary>
    /// <returns>A checksum of the metadata.</returns>
    [Benchmark]
    public int ReadJpx() => ReadPresentation(_jpx);

    /// <summary>Reads a JPX fragment table and borrows the adjacent fragments without copying.</summary>
    /// <returns>The borrowed codestream length.</returns>
    [Benchmark]
    public int ReadJpxAdjacentFragments() => Jpeg2000Decoder.GetFileMetadata(_adjacent, CancellationToken.None).Codestream.Length;

    /// <summary>Reads a JPX fragment table and assembles the scattered fragments into reused scratch space.</summary>
    /// <returns>The assembled codestream length.</returns>
    [Benchmark]
    public int ReadJpxScatteredFragments() => Jpeg2000Decoder.GetFileMetadata(_scattered, _assembly, CancellationToken.None).Codestream.Length;

    /// <summary>Validates the scattered fragment ranges and sizes the caller's scratch space.</summary>
    /// <returns>The size of the scratch buffer.</returns>
    [Benchmark]
    public int MeasureJpxScatteredFragments() => Jpeg2000Decoder.GetCodestreamScratchByteCount(_scattered, CancellationToken.None);

    /// <summary>Reads the image size without assembling the full codestream.</summary>
    /// <returns>The encoded image dimensions.</returns>
    [Benchmark]
    public ImageSize SizeJpxScatteredFragments() => ImageDecoders.GetSize(_scattered, CancellationToken.None);

    /// <summary>Assembles and decodes a fragmented JPX into the reused packed destination.</summary>
    /// <returns>The decoded image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeJpxScatteredFragments() => ImageDecoders.Decode(_scattered, _fragmentPixels, CancellationToken.None);

    /// <summary>Reads the JPX header and interprets the typed CIELab declaration.</summary>
    /// <returns>A checksum of the explicit ranges and illuminant.</returns>
    /// <exception cref="InvalidDataException">The benchmark input lacks its CIELab declaration.</exception>
    [Benchmark]
    public uint ReadCieLab()
    {
        var token = CancellationToken.None;
        var colors = Jpeg2000Decoder.GetFileMetadata(_lab, token).GetColorSpecifications(token);
        if (colors.MoveNext() && colors.Current.CieLabParameters is { } parameters)
        {
            return parameters.Lightness.Range + parameters.A.Range + parameters.B.Range + parameters.IlluminantCode;
        }

        throw new InvalidDataException("The benchmark image has no explicit CIELab declaration.");
    }

    /// <summary>Writes a JPX CIELab image into a reused destination.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeCieLab() => EncodeCieLabCore().Length;

    /// <summary>Reads and expands a native JP2 palette column into caller-owned memory.</summary>
    /// <returns>A checksum of the native palette data.</returns>
    [Benchmark]
    public long ReadIndexed()
    {
        var image = Jpeg2000Decoder.GetFileMetadata(_indexed, CancellationToken.None);
        Span<long> column = stackalloc long[byte.MaxValue + 1];
        var total = 0L;
        for (var index = 0; index < image.PaletteColumns; index++)
        {
            image.CopyPaletteColumn(index, column, CancellationToken.None);
            total += column[0] + column[^1];
        }

        return total;
    }

    /// <summary>Builds a three-column palette around the grayscale fixture's raw codestream.</summary>
    /// <param name="raw">The released grayscale codestream.</param>
    /// <returns>An indexed JP2 image.</returns>
    internal static byte[] MakeIndexed(ReadOnlySpan<byte> raw)
    {
        const int HeaderSize = 14;
        const int Columns = Jpeg2000Header.ColorComponents;
        const int Entries = byte.MaxValue + 1;
        var size = Jpeg2000Header.ReadSize(raw).Size;
        Span<byte> image = stackalloc byte[HeaderSize];
        image.Clear();
        BinaryPrimitives.WriteUInt32BigEndian(image, (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(image[sizeof(uint)..], (uint)size.Width);
        image[sizeof(ulong) + 1] = 1;
        image[sizeof(ulong) + sizeof(ushort)] = Jpeg2000SamplePrecision.ByteBits - 1;
        const byte Compression = 7;
        image[sizeof(ulong) + sizeof(ushort) + 1] = Compression;
        var palette = new byte[Jp2PaletteBoxes.HeaderBytes + Columns + (Entries * Columns)];
        BinaryPrimitives.WriteUInt16BigEndian(palette, Entries);
        palette[sizeof(ushort)] = Columns;
        palette.AsSpan(Jp2PaletteBoxes.HeaderBytes, Columns).Fill(Jpeg2000SamplePrecision.ByteBits - 1);
        for (var index = 0; index < Entries; index++)
        {
            var start = Jp2PaletteBoxes.HeaderBytes + Columns + (index * Columns);
            palette[start] = (byte)index;
            palette[start + 1] = (byte)(byte.MaxValue - index);
            palette[start + Columns - 1] = (byte)(index >> 1);
        }

        var header = new ArrayBufferWriter<byte>();
        WriteBox(header, "ihdr"u8, image);
        WriteBox(header, "colr"u8, [1, 0, 0, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        WriteBox(header, "pclr"u8, palette);
        WriteBox(header, "cmap"u8, [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x02]);
        var result = new ArrayBufferWriter<byte>();
        result.Write(Jpeg2000Image.Jp2Signature);
        WriteBox(result, "ftyp"u8, [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]);
        WriteBox(result, "jp2h"u8, header.WrittenSpan);
        WriteBox(result, "jp2c"u8, raw);
        return result.WrittenSpan.ToArray();
    }

    /// <summary>Appends a synthetic JP2 or JPX box with a short length.</summary>
    /// <param name="output">The accumulating metadata.</param>
    /// <param name="type">The four box type bytes.</param>
    /// <param name="payload">The content to append.</param>
    internal static void WriteBox(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var header = output.GetSpan(Jp2Boxes.HeaderSize);
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)(Jp2Boxes.HeaderSize + payload.Length));
        type.CopyTo(header[sizeof(uint)..]);
        output.Advance(Jp2Boxes.HeaderSize);
        output.Write(payload);
    }

    /// <summary>Wraps two fragments of the benchmark codestream in one or two media boxes.</summary>
    /// <param name="raw">The original codestream.</param>
    /// <param name="scattered">Whether to separate the fragments.</param>
    /// <returns>The JPX input.</returns>
    private static byte[] MakeFragmented(ReadOnlySpan<byte> raw, bool scattered)
    {
        const int FragmentCount = 2;
        const int EntryBytes = sizeof(ulong) + sizeof(uint) + sizeof(ushort);
        var split = raw.Length / FragmentCount;
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        var header = new ArrayBufferWriter<byte>();
        WriteBox(header, "colr"u8, [1, 0, 0, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        WriteBox(output, "jp2h"u8, header.WrittenSpan);
        var first = output.WrittenCount + Jp2Boxes.HeaderSize;
        WriteBox(output, "mdat"u8, scattered ? raw[..split] : raw);
        var next = first + split;
        if (scattered)
        {
            next = output.WrittenCount + Jp2Boxes.HeaderSize;
            WriteBox(output, "mdat"u8, raw[split..]);
        }

        Span<byte> list = stackalloc byte[sizeof(ushort) + (FragmentCount * EntryBytes)];
        list.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(list, FragmentCount);
        WriteFragment(list[sizeof(ushort)..], first, split);
        WriteFragment(list[(sizeof(ushort) + EntryBytes)..], next, raw.Length - split);
        var table = new ArrayBufferWriter<byte>();
        WriteBox(table, "flst"u8, list);
        WriteBox(output, "ftbl"u8, table.WrittenSpan);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes a local fragment offset and length to a zero-initialized entry.</summary>
    /// <param name="entry">The entry storage.</param>
    /// <param name="offset">The absolute file offset.</param>
    /// <param name="length">The fragment length.</param>
    private static void WriteFragment(Span<byte> entry, int offset, int length)
    {
        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], (uint)length);
    }

    /// <summary>Visits the colour declarations and resolves source precision for each logical channel.</summary>
    /// <param name="source">A warmed encoded input.</param>
    /// <returns>A deterministic sum of the inspected fields.</returns>
    private static int ReadPresentation(ReadOnlySpan<byte> source)
    {
        var image = Jpeg2000Decoder.GetFileMetadata(source, CancellationToken.None);
        var total = image.Size.Width + image.Size.Height + image.Components;
        foreach (var color in image.GetColorSpecifications(CancellationToken.None))
        {
            total += color.IccProfile.Length + (int)color.EnumeratedColorSpace;
        }

        for (var index = 0; index < image.Channels; index++)
        {
            total += image.GetChannelPrecision(index).Bits;
        }

        for (var index = 0; index < image.ChannelDefinitions; index++)
        {
            total += (int)image.GetChannelDefinition(index).Kind;
        }

        return total;
    }

    /// <summary>Writes one byte-packed CIELab pixel and its explicit colour parameters.</summary>
    /// <returns>The bytes in the reusable writer.</returns>
    private ReadOnlySpan<byte> EncodeCieLabCore()
    {
        const uint D50 = 0x00443530;
        const uint Lightness = 100;
        const uint GreenRedRange = 170;
        const uint BlueYellowRange = 200;
        const byte Midpoint = 128;
        const byte YellowNeutral = 96;
        var layout = new Jpeg2000PackedLayout(new(1, 1), Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits);
        var parameters = new Jpeg2000CieLabParameters(new(Lightness, 0), new(GreenRedRange, Midpoint), new(BlueYellowRange, YellowNeutral), D50);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { CieLabParameters = parameters };
        _labWriter.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedJpx([Midpoint, Midpoint, YellowNeutral], layout, Jpeg2000EncodingOptions.Default, file, _labWriter, CancellationToken.None);
        return _labWriter.WrittenSpan;
    }
}
