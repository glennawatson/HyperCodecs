// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images.Ktx;

namespace HyperCodecs.Tests;

/// <summary>Checks KTX key/value metadata, orientation, swizzle, alpha handling and shapes.</summary>
public sealed class KtxMetadataTests
{
    /// <summary>The mask that rounds an entry up to four bytes.</summary>
    private const int AlignmentMask = 3;

    /// <summary>The key of the orientation entry.</summary>
    private const string OrientationKey = "KTXorientation";

    /// <summary>The key of the swizzle entry.</summary>
    private const string SwizzleKey = "KTXswizzle";

    /// <summary>A fully transparent pixel after unpremultiplying.</summary>
    private static readonly byte[] Transparent = [0, 0, 0, 0];

    /// <summary>An opaque pixel that premultiplying does not change.</summary>
    private static readonly byte[] Opaque = [0x11, 0x22, 0x33, 0xFF];

    /// <summary>The row after reversing and swizzling.</summary>
    private static readonly byte[] Swizzled = [0x07, 0x00, 0xFF, 0x08, 0x03, 0x00, 0xFF, 0x04];

    /// <summary>The pixel after swapping red and green.</summary>
    private static readonly byte[] GreenFirst = [0x02, 0x01, 0x03, 0x04];

    /// <summary>A two-dimensional texture.</summary>
    private static readonly KtxShape Flat = new(4, 4, 0, 0, 1, 1);

    /// <summary>A one-dimensional texture.</summary>
    private static readonly KtxShape Line = new(4, 0, 0, 0, 1, 1);

    /// <summary>A three-dimensional texture.</summary>
    private static readonly KtxShape Volume = new(4, 4, 4, 0, 1, 1);

    /// <summary>The metadata entries that must be rejected, keyed by name.</summary>
    private static readonly Dictionary<string, (byte[] Source, bool Legacy, int Dimensions)> InvalidCases = BuildInvalid();

    /// <summary>Gets the names of the invalid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidCases.Keys;

    /// <summary>Rejects damaged metadata.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task Read_DamagedMetadata_Throws(string name, CancellationToken cancellationToken)
    {
        var (source, legacy, dimensions) = InvalidCases[name];
        var shape = dimensions switch
        {
            1 => Line,
            0x02 => Flat,
            _ => Volume,
        };
        await Assert.That(() => KtxMetadata.Read(source, shape, legacy, false, KtxAlphaMode.Straight, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads orientation for every texture rank in both syntaxes.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Orientation_FlipsEachAxis(CancellationToken cancellationToken)
    {
        var line = KtxMetadata.Read(Entry(OrientationKey, "l\0"), Line, false, false, KtxAlphaMode.Straight, cancellationToken);
        var flat = KtxMetadata.Read(Entry(OrientationKey, "lu\0"), Flat, false, false, KtxAlphaMode.Straight, cancellationToken);
        var volume = KtxMetadata.Read(Entry(OrientationKey, "rdo\0"), Volume, false, false, KtxAlphaMode.Straight, cancellationToken);
        var legacyLine = KtxMetadata.Read(Entry(OrientationKey, "S=l"), Line, true, false, KtxAlphaMode.Straight, cancellationToken);
        var legacyFlat = KtxMetadata.Read(Entry(OrientationKey, "S=r,T=u\0"), Flat, true, false, KtxAlphaMode.Straight, cancellationToken);
        var legacyVolume = KtxMetadata.Read(Entry(OrientationKey, "S=l,T=d,R=o\0"), Volume, true, false, KtxAlphaMode.Straight, cancellationToken);
        await Assert.That(line).IsEqualTo(new(true, false, false, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha));
        await Assert.That(flat).IsEqualTo(new(true, true, false, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha));
        await Assert.That(volume).IsEqualTo(new(false, false, true, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha));
        await Assert.That(legacyLine.FlipX).IsTrue();
        await Assert.That(legacyFlat).IsEqualTo(new(false, true, false, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha));
        await Assert.That(legacyVolume).IsEqualTo(new(true, false, true, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha));
    }

    /// <summary>Reads swizzle and ignores unknown entries and legacy swizzle.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SwizzleAndUnknownEntries_AreHandled(CancellationToken cancellationToken)
    {
        var swizzle = KtxMetadata.Read(Entry(SwizzleKey, "bgr1\0"), Flat, false, false, KtxAlphaMode.Straight, cancellationToken);
        var unknown = KtxMetadata.Read(Entry("KTXwriter", "tests\0"), Flat, false, false, KtxAlphaMode.Straight, cancellationToken);
        var legacy = KtxMetadata.Read(Entry(SwizzleKey, "bgr1\0"), Flat, true, false, KtxAlphaMode.Straight, cancellationToken);
        await Assert.That(swizzle.Swizzle).IsEqualTo(BinaryPrimitives.ReadUInt32LittleEndian("bgr1"u8));
        await Assert.That(unknown.Swizzle).IsEqualTo(KtxTransform.RedGreenBlueAlpha);
        await Assert.That(legacy.Swizzle).IsEqualTo(KtxTransform.RedGreenBlueAlpha);
    }

    /// <summary>Reads big-endian lengths.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_BigEndianLength_IsHonoured(CancellationToken cancellationToken)
    {
        var entry = Entry(OrientationKey, "S=r,T=u\0", bigEndian: true);
        var transform = KtxMetadata.Read(entry, Flat, true, true, KtxAlphaMode.Straight, cancellationToken);
        await Assert.That(transform.FlipY).IsTrue();
    }

    /// <summary>Selects a depth slice with and without reversed depth order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Select_DepthSlice_HonoursFlip()
    {
        await Assert.That(Volume.Select(new(0, 0, 0, 1), flipDepth: false)).IsEqualTo(1);
        await Assert.That(Volume.Select(new(0, 0, 0, 1), flipDepth: true)).IsEqualTo(0x02);
    }

    /// <summary>Rejects invalid texture shapes.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="faces">The face count.</param>
    /// <param name="levels">The level count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1U, 0U, 1U, 1U)]
    [Arguments(1U, 0U, 1U, 1U, 1U)]
    [Arguments(1U, 1U, 0U, 0x02U, 1U)]
    [Arguments(0x02U, 1U, 0U, 0x06U, 1U)]
    [Arguments(1U, 1U, 1U, 0x06U, 1U)]
    [Arguments(1U, 1U, 0U, 1U, 0x28U)]
    public async Task ReadShape_Invalid_Throws(uint width, uint height, uint depth, uint faces, uint levels) =>
        await Assert.That(() => KtxShape.Read(width, height, depth, 0, faces, levels)).Throws<InvalidDataException>();

    /// <summary>Rejects values that do not fit a span.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Index_OutsideSpan_Throws() =>
        await Assert.That(static () => KtxBounds.Index((ulong)int.MaxValue + 1)).Throws<InvalidDataException>();

    /// <summary>Copies a raster with and without a cancellable token.</summary>
    /// <param name="cancellable">Whether the token can be cancelled.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Copy_Raster_CopiesEveryByte(bool cancellable)
    {
        var source = new byte[KtxRasterCopy.ChunkLength + 0x11];
        new SeededRandom(0x5A).NextBytes(source);
        var destination = new byte[source.Length];
        using var cancellation = new CancellationTokenSource();
        KtxRasterCopy.Copy(source, destination, cancellable ? cancellation.Token : CancellationToken.None);
        await Assert.That(destination.AsSpan().SequenceEqual(source)).IsTrue();
    }

    /// <summary>Removes premultiplied alpha in sRGB and linear light and applies a swizzle.</summary>
    /// <param name="srgb">Whether the samples are sRGB encoded instead of linear.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Transform_Premultiplied_RestoresStraightColour(bool srgb)
    {
        var mode = srgb ? KtxAlphaMode.Srgb : KtxAlphaMode.Linear;
        byte[] row = [0x10, 0x20, 0x30, 0x00, 0x20, 0x40, 0x60, 0x80, 0x11, 0x22, 0x33, 0xFF];
        KtxPresentation.Transform(row, new(false, false, false, mode, KtxTransform.RedGreenBlueAlpha));
        await Assert.That(row.AsSpan(0, 0x04).SequenceEqual(Transparent)).IsTrue();
        await Assert.That(row[0x04]).IsGreaterThan((byte)0x20);
        await Assert.That(row.AsSpan(0x08, 0x04).SequenceEqual(Opaque)).IsTrue();
    }

    /// <summary>Applies swizzle selectors including constants, and reverses a row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Transform_SwizzleAndFlip_AppliesBoth()
    {
        byte[] row = [1, 2, 3, 4, 5, 6, 7, 8];
        KtxPresentation.Transform(row, new(true, false, false, KtxAlphaMode.Straight, BinaryPrimitives.ReadUInt32LittleEndian("b01a"u8)));
        await Assert.That(row.AsSpan().SequenceEqual(Swizzled)).IsTrue();
        byte[] second = [0x01, 0x02, 0x03, 0x04];
        KtxPresentation.Transform(second, new(false, false, false, KtxAlphaMode.Straight, BinaryPrimitives.ReadUInt32LittleEndian("grba"u8)));
        await Assert.That(second.AsSpan().SequenceEqual(GreenFirst)).IsTrue();
    }

    /// <summary>Builds the damaged metadata cases.</summary>
    /// <returns>The cases.</returns>
    private static Dictionary<string, (byte[] Source, bool Legacy, int Dimensions)> BuildInvalid()
    {
        var cases = new Dictionary<string, (byte[] Source, bool Legacy, int Dimensions)>(StringComparer.Ordinal);
        void Add(string name, byte[] source, bool legacy, int dimensions) => cases[name] = (source, legacy, dimensions);
        Add("legacy-empty", Entry(OrientationKey, string.Empty), true, 0x02);
        Add("no-key", Raw([0x00, 0x61]), false, 0x02);
        Add("no-terminator", Raw("KTXwriter"u8.ToArray()), false, 0x02);
        Add("unterminated-orientation", Entry(OrientationKey, "rd"), false, 0x02);
        Add("orientation-too-short", Entry(OrientationKey, "r\0"), false, 0x02);
        Add("orientation-too-long", Entry(OrientationKey, "rdo\0"), false, 0x02);
        Add("orientation-direction", Entry(OrientationKey, "rx\0"), false, 0x02);
        Add("legacy-too-short", Entry(OrientationKey, "S=r"), true, 0x02);
        Add("legacy-axis-name", Entry(OrientationKey, "X=r,T=d"), true, 0x02);
        Add("legacy-equals", Entry(OrientationKey, "S:r,T=d"), true, 0x02);
        Add("legacy-comma", Entry(OrientationKey, "S=r;T=d"), true, 0x02);
        Add("legacy-direction", Entry(OrientationKey, "S=x,T=d"), true, 0x02);
        Add("swizzle-length", Entry(SwizzleKey, "rgb\0"), false, 0x02);
        Add("swizzle-selector", Entry(SwizzleKey, "rgbx\0"), false, 0x02);
        Add("swizzle-unterminated", Entry(SwizzleKey, "rgba"), false, 0x02);
        Add("padding-not-zero", [0x08, 0x00, 0x00, 0x00, .. "KTXabc\0"u8, 0x01, 0x01, 0x00, 0x00, 0x00], false, 0x02);
        return cases;
    }

    /// <summary>Wraps raw entry bytes with their length and padding.</summary>
    /// <param name="content">The key and value bytes.</param>
    /// <returns>The padded entry.</returns>
    private static byte[] Raw(byte[] content)
    {
        var padded = new byte[sizeof(uint) + ((content.Length + AlignmentMask) & ~AlignmentMask)];
        BinaryPrimitives.WriteUInt32LittleEndian(padded, (uint)content.Length);
        content.CopyTo(padded, sizeof(uint));
        return padded;
    }

    /// <summary>Encodes one key/value entry.</summary>
    /// <param name="metadataName">The metadata name without its terminator.</param>
    /// <param name="value">The value text.</param>
    /// <param name="bigEndian">Whether the length is big-endian.</param>
    /// <returns>The padded entry.</returns>
    private static byte[] Entry(string metadataName, string value, bool bigEndian = false)
    {
        var content = Encoding.ASCII.GetBytes($"{metadataName}\0{value}");
        var padded = new byte[sizeof(uint) + ((content.Length + AlignmentMask) & ~AlignmentMask)];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(padded, (uint)content.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(padded, (uint)content.Length);
        }

        content.CopyTo(padded, sizeof(uint));
        return padded;
    }
}
