// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Eps;

namespace HyperCodecs.Tests;

/// <summary>Checks EPS positioning, preview encodings, and input bounds.</summary>
public sealed class EpsImagesTests
{
    /// <summary>The offset and length of the DOS header's PostScript range.</summary>
    private const int PostScriptOffset = 4;

    /// <summary>The offset and length of the DOS header's Windows metafile range.</summary>
    private const int MetafileOffset = 12;

    /// <summary>The offset and length of the DOS header's TIFF range.</summary>
    private const int TiffOffset = 20;

    /// <summary>The DOS checksum field offset.</summary>
    private const int ChecksumOffset = 28;

    /// <summary>The size of the DOS EPS header.</summary>
    private const int HeaderLength = ChecksumOffset + sizeof(ushort);

    /// <summary>The little-endian RGBA pixel for opaque red.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>The little-endian RGBA pixel for opaque blue.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>The little-endian RGBA pixel for opaque white.</summary>
    private const uint White = 0xFFFFFFFF;

    /// <summary>The deterministic seed for fixture mutation.</summary>
    private const int FuzzSeed = 8315;

    /// <summary>The maximum number of candidate files used by one fuzz test.</summary>
    private const int FuzzCases = 512;

    /// <summary>The suffix guard byte used to detect writes outside the output region.</summary>
    private const byte Guard = 0xB3;

    /// <summary>Gets a sample with an unaligned two-bit row ending and unsupported artwork before its EOF.</summary>
    private static ReadOnlySpan<byte> EpsiFixture =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: 0 0 50 20
        %%EndComments
        %%BeginPreview: 5 2 2 3
        % 1b
        % 4 ! 0
        % E480
        %%EndPreview
        /Uninterpreted { 1 add } def
        %%EOF
        """u8;

    /// <summary>Gets a sample large enough for multiple contiguous vector blocks.</summary>
    private static ReadOnlySpan<byte> Gray8Fixture =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: 0 0 17 1
        %%EndComments
        %%BeginPreview: 17 1 8 1
        %00Ff0180234A7e359b10ff1C2D7a807FaA
        %%EndPreview
        %%EOF
        """u8;

    /// <summary>Gets two disjoint coloured squares with a non-zero EPS origin.</summary>
    private static ReadOnlySpan<byte> VectorFixture =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: -2 -1 2 3
        %%EndComments
        -2 -1 translate
        gsave
        1 0 0 setrgbcolor
        0 2 2 2 rectfill% draw the upper half first
        grestore
        0 0 1 setrgbcolor
        newpath
        2 0 moveto 2 0 rlineto 0 2 rlineto -2 0 rlineto closepath fill
        showpage
        %%EOF
        """u8;

    /// <summary>Gets an EPS with opaque artwork that must not affect embedded preview rendering.</summary>
    private static ReadOnlySpan<byte> BinaryPostScript =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: 0 0 4 4
        %%EndComments
        /Uninterpreted { 1 add } def
        %%EOF
        """u8;

    /// <summary>Gets a standard WMF with a four-by-four logical window and a white rectangle.</summary>
    private static ReadOnlySpan<byte> MetafileFixture =>
        [
            0x01, 0x00, 0x09, 0x00, 0x00, 0x03, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x05, 0x00, 0x00, 0x00, 0x0B, 0x02, 0x00, 0x00, 0x00, 0x00,
            0x05, 0x00, 0x00, 0x00, 0x0C, 0x02, 0x04, 0x00, 0x04, 0x00,
            0x07, 0x00, 0x00, 0x00, 0x1B, 0x04, 0x04, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x03, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];

    /// <summary>Checks that trailer discovery ignores nested documents and counted data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetBoundingBox_DeferredCommentUsesOnlyOuterTrailer()
    {
        const int Right = 6;
        const int Top = 4;
        const int Left = -2;
        var source =
            """
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: (atend)
            %%EndComments
            %%BeginDocument: embedded.eps
            %%Trailer
            %%BoundingBox: 1 1 1 1
            %%EOF
            %%EndDocument
            %%BeginBinary: 13
            %%EndDocument
            %%BeginData: 2 ASCII Lines
            %%Trailer
            %%BoundingBox: 1 1 1 1
            %%EndData
            %%Trailer
            %%BoundingBox: -2 -1 6 4
            %%EOF
            %%BoundingBox: 1 1 1 1
            """u8;

        var bounds = EpsImages.GetBoundingBox(source, CancellationToken.None);
        await Assert.That(bounds).IsEqualTo(new(Left, -1, Right, Top));
    }

    /// <summary>Checks grayscale polarity, line padding and bottom-to-top EPSI row order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PackedEpsi_UsesPreviewDimensionsAndGrayscale()
    {
        const int Width = 5;
        const int Height = 2;
        const string Expected = "000000FF555555FFAAAAAAFFFFFFFFFF555555FF" + "FFFFFFFFAAAAAAFF555555FF000000FFAAAAAAFF";
        var token = CancellationToken.None;
        var source = EpsiFixture.ToArray();
        var size = EpsImages.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(EpsImages.Decode(source, output, token)).IsEqualTo(new(Width, Height));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(Expected);
    }

    /// <summary>Checks mixed-case eight-bit samples on vector and scalar hosts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Gray8Epsi_MatchesEveryRedGreenBlueAlphaChannel()
    {
        const string Expected = "FFFFFFFF000000FFFEFEFEFF7F7F7FFFDCDCDCFFB5B5B5FF818181FFCACACAFF646464FF"
            + "EFEFEFFF000000FFE3E3E3FFD2D2D2FF858585FF7F7F7FFF808080FF555555FF";
        var token = CancellationToken.None;
        var source = Gray8Fixture.ToArray();
        var size = EpsImages.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        _ = EpsImages.Decode(source, output, token);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(Expected);
    }

    /// <summary>Checks the upward PostScript y-axis, bounding-box origin, relative lines, and transparent background.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LiteralArtwork_MapsDrawingToBoundingBox()
    {
        const int Side = 4;
        var token = CancellationToken.None;
        var source = VectorFixture.ToArray();
        var size = new ImageSize(Side, Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        uint[] expected = [Red, Red, 0, 0, Red, Red, 0, 0, 0, 0, Blue, Blue, 0, 0, Blue, Blue];

        await Assert.That(EpsImages.Decode(source, output, token)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(Convert.ToHexString(WritePixels(expected)));
    }

    /// <summary>Renders the stroked square from the EPS 3.0 specification with an open interior.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StrokedArtwork_PaintsOnlyTheOutline()
    {
        const uint Black = 0xFF000000;
        const int Centre = 50;
        var source =
            """
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: 5 5 105 105
            10 setlinewidth
            10 10 moveto
            0 90 rlineto 90 0 rlineto 0 -90 rlineto closepath
            stroke
            """u8.ToArray();
        var token = CancellationToken.None;
        var size = EpsImages.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var middleRow = Centre * size.Width * ImageSize.PixelBytes;
        _ = EpsImages.Decode(source, output, token);

        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(middleRow))).IsEqualTo(Black);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(middleRow + (Centre * ImageSize.PixelBytes)))).IsEqualTo(0U);
    }

    /// <summary>Checks DOS TIFF preview decoding against the independent TIFF fixture checksum.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DosTiffPreview_MatchesReference()
    {
        var token = CancellationToken.None;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-lzw-le.tif");
        var tiff = await File.ReadAllBytesAsync(path, token);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", token);
        var source = WrapPreview(tiff, TiffOffset);
        var size = EpsImages.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(EpsImages.Decode(source, output, token)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Checks that a named DOS Metafile preview is rendered instead of unsupported PostScript.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DosMetafilePreview_RendersThePreview()
    {
        const int Side = 4;
        const int InteriorPixel = (Side + 1) * ImageSize.PixelBytes;
        var source = WrapPreview(MetafileFixture, MetafileOffset);
        var size = new ImageSize(Side, Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(EpsImages.Decode(source, output, CancellationToken.None)).IsEqualTo(size);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(InteriorPixel))).IsEqualTo(White);
    }

    /// <summary>Rejects a short EPS output buffer before writing any pixels.</summary>
    /// <param name="cancellationToken">Cancels parsing and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_ThrowsBeforeWriting(CancellationToken cancellationToken)
    {
        var source = VectorFixture.ToArray();
        var size = EpsImages.GetSize(source, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount - 1];
        output[0] = Guard;

        await Assert.That(() => EpsImages.Decode(source, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => EpsImages.Render(source, size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output[0]).IsEqualTo(Guard);
    }

    /// <summary>Rejects an invalid DOS header checksum before reading its interior data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_DosChecksumMismatch_RejectsFile()
    {
        var source = WrapPreview(MetafileFixture, MetafileOffset);
        source[ChecksumOffset] ^= 1;

        await Assert.That(() => EpsImages.GetSize(source, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects procedure definitions rather than executing arbitrary PostScript.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ProcedureIsOutsideDrawingSubset_RejectsFile()
    {
        var source = EpsiFixture.ToArray();
        var size = EpsImages.GetSize(source, CancellationToken.None);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(() => EpsImages.Render(source, size, output, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a UTF-8 operator that starts with a valid ASCII operator name.</summary>
    /// <param name="token">Cancels rendering.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Render_OperatorRequiresAnExactAsciiMatch(CancellationToken token)
    {
        var source = """
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: 0 0 1 1
            %%EndComments
            showpageé
            %%EOF
            """u8.ToArray();
        var size = new ImageSize(1, 1);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => EpsImages.Render(source, size, output, token)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that restoring a path discards the edges appended after gsave.</summary>
    /// <param name="cancellationToken">Cancels interpretation and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EditsToSavedPath_AreDiscardedOnRestore(CancellationToken cancellationToken)
    {
        const int Side = 4;
        var source = """
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: 0 0 4 4
            %%EndComments
            0 0 moveto 2 0 lineto 2 2 lineto 0 2 lineto
            gsave 4 2 lineto 4 4 lineto grestore
            1 setgray fill
            %%EOF
            """u8;
        var size = new ImageSize(Side, Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        EpsImages.Render(source, size, output, cancellationToken);

        var topRight = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan((Side - 1) * ImageSize.PixelBytes));
        var bottomLeft = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(Side * (Side - 1) * ImageSize.PixelBytes));
        await Assert.That(topRight).IsEqualTo(0U);
        await Assert.That(bottomLeft).IsEqualTo(White);
    }

    /// <summary>Rejects decoding promptly when the operation is cancelled before parsing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PreCancelled_ThrowsCancellation()
    {
        var source = EpsiFixture.ToArray();
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => EpsImages.Decode(source, [], token)).Throws<OperationCanceledException>();
    }

    /// <summary>Mutates bounded EPSI and DOS fixtures without allowing unexpected exceptions or writes beyond the target.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeededMutationsStayWithinBounds()
    {
        const int OutputSide = 17;
        var random = new SeededRandom(FuzzSeed);
        var ascii = EpsiFixture.ToArray();
        var binary = WrapPreview(MetafileFixture, MetafileOffset);
        var target = new byte[new ImageSize(OutputSide, OutputSide).RedGreenBlueAlphaByteCount + 1];
        var intact = true;
        for (var index = 0; index < FuzzCases; index++)
        {
            var candidate = Mutate((index & 1) == 0 ? ascii : binary, random);
            target[^1] = Guard;
            TryDecode(candidate, target.AsSpan(0, target.Length - 1));
            intact &= target[^1] == Guard;
        }

        await Assert.That(intact).IsTrue();
    }

    /// <summary>Runs EPS detection and decode against one bounded mutation.</summary>
    /// <param name="source">The candidate EPS bytes.</param>
    /// <param name="target">The fixed-size destination that also limits raster work.</param>
    private static void TryDecode(ReadOnlyMemory<byte> source, Span<byte> target)
    {
        if (!EpsContainer.Matches(source.Span))
        {
            return;
        }

        try
        {
            _ = EpsImages.Decode(source, target, CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentException { ParamName: "destination" })
        {
            // A mutation can damage either encoding or require more pixels than the fixed buffer holds.
        }
    }

    /// <summary>Creates a truncated or byte-mutated copy of a small fixture.</summary>
    /// <param name="source">The valid starting bytes.</param>
    /// <param name="random">The deterministic mutation generator.</param>
    /// <returns>The next candidate input.</returns>
    private static byte[] Mutate(ReadOnlySpan<byte> source, SeededRandom random)
    {
        const int ByteValues = byte.MaxValue + 1;
        const int MaximumChanges = 5;
        var length = random.Next(0, MaximumChanges) == 0 ? random.Next(source.Length) : source.Length;
        var result = source[..length].ToArray();
        var changes = random.Next(1, MaximumChanges);
        for (var index = 0; index < changes && result.Length != 0; index++)
        {
            result[random.Next(result.Length)] = (byte)random.Next(ByteValues);
        }

        return result;
    }

    /// <summary>Wraps the selected preview in a DOS EPS header and calculates its checksum.</summary>
    /// <param name="preview">The exact TIFF or WMF section bytes.</param>
    /// <param name="previewField">The header offset of this preview's range.</param>
    /// <returns>The complete DOS EPS fixture.</returns>
    private static byte[] WrapPreview(ReadOnlySpan<byte> preview, int previewField)
    {
        const uint Signature = 0xC5D0D3C6;
        var previewStart = HeaderLength + BinaryPostScript.Length;
        var source = new byte[previewStart + preview.Length];
        BinaryPrimitives.WriteUInt32BigEndian(source, Signature);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(PostScriptOffset), HeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(PostScriptOffset + sizeof(uint)), BinaryPostScript.Length);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(previewField), previewStart);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(previewField + sizeof(uint)), preview.Length);
        ushort checksum = 0;
        for (var offset = 0; offset < ChecksumOffset; offset += sizeof(ushort))
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(offset));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(ChecksumOffset), checksum);
        BinaryPostScript.CopyTo(source.AsSpan(HeaderLength));
        preview.CopyTo(source.AsSpan(previewStart));
        return source;
    }

    /// <summary>Serializes independently specified pixels in RGBA byte order.</summary>
    /// <param name="pixels">The expected little-endian RGBA values.</param>
    /// <returns>The expected raster bytes.</returns>
    private static byte[] WritePixels(ReadOnlySpan<uint> pixels)
    {
        var output = new byte[pixels.Length * ImageSize.PixelBytes];
        for (var index = 0; index < pixels.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(index * ImageSize.PixelBytes), pixels[index]);
        }

        return output;
    }
}
