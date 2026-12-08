// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.DjvuTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks which DjVu chunks form a raster, and which damaged combinations are refused.</summary>
public sealed class DjvuLayersTests
{
    /// <summary>Opaque white as packed bytes.</summary>
    private static readonly byte[] White = [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue];

    /// <summary>The chunk identifiers the page reader treats specially, as big-endian words.</summary>
    private static readonly uint[] KnownIdentifiers =
    [
        0x494E464F, 0x42476A70, 0x46476A70, 0x536D6D72, 0x42473434, 0x46473434, 0x536A627A, 0x4647627A, 0x494E434C,
    ];

    /// <summary>The bytes of a stand-in chunk body.</summary>
    private static readonly byte[] Body = [1, 2, 3, 4];

    /// <summary>Rejects pages whose INFO chunk is missing, short or empty.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_DamagedInformation_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var notInformation = Wrap(CreateForm("DJVU"u8, CreateChunk("ANTa"u8, new byte[10])));
        var shortInformation = Wrap(CreateForm("DJVU"u8, CreateChunk("INFO"u8, new byte[9])));
        var zeroWidth = Wrap(CreateForm("DJVU"u8, CreateInformation(0, 1)));
        var zeroHeight = Wrap(CreateForm("DJVU"u8, CreateInformation(1, 0)));

        await Assert.That(() => DjvuImages.GetSize(notInformation, 0, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetSize(shortInformation, 0, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetSize(zeroWidth, 0, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetSize(zeroHeight, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects pages that repeat, empty or omit a raster chunk.</summary>
    /// <param name="chunks">The identifiers of the chunks after INFO, with a trailing "empty" marker where noted.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("BGjp")]
    [Arguments("FGjp")]
    [Arguments("Smmr,Smmr")]
    [Arguments("BGjp,BGjp,Smmr")]
    [Arguments("BGjp,FGjp,FGjp,Smmr")]
    [Arguments("BGjp,FGjp")]
    [Arguments("Smmr!")]
    [Arguments("BGjp!,Smmr")]
    [Arguments("Smmr,INFO")]
    public async Task Decode_DamagedLayerSet_ThrowsInvalidData(string chunks, CancellationToken cancellationToken)
    {
        var source = Wrap(CreatePage(CreateChunks(chunks)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses codings the decoder does not implement.</summary>
    /// <param name="identifier">The chunk identifier.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("BG44")]
    [Arguments("FG44")]
    [Arguments("Sjbz")]
    [Arguments("FGbz")]
    [Arguments("INCL")]
    public async Task Decode_UnsupportedChunk_ThrowsNotSupported(string identifier, CancellationToken cancellationToken)
    {
        var source = Wrap(CreatePage(CreateChunk(System.Text.Encoding.ASCII.GetBytes(identifier), Body)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Ignores chunks such as text and annotations that carry no pixels.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AnnotationChunk_IsIgnored(CancellationToken cancellationToken)
    {
        var source = Wrap(CreatePage(CreateChunk("ANTa"u8, Body), CreateChunk("Smmr"u8, CreateStripedPayload(0x02))));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        _ = DjvuImages.Decode(source, 0, output, cancellationToken);

        await Assert.That(output[0]).IsEqualTo((byte)0);
    }

    /// <summary>Ignores identifiers on either side of every identifier the decoder knows.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NeighbouringIdentifiers_AreIgnored(CancellationToken cancellationToken)
    {
        var chunks = new List<byte[]>();
        foreach (var known in KnownIdentifiers)
        {
            foreach (var neighbour in new[] { known - 1, known + 1 })
            {
                var identifier = new byte[sizeof(uint)];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(identifier, neighbour);
                chunks.Add(CreateChunk(identifier, Body));
            }
        }

        chunks.Add(CreateChunk("Smmr"u8, CreateStripedPayload(0x02)));
        var source = Wrap(CreatePage([.. chunks]));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        _ = DjvuImages.Decode(source, 0, output, cancellationToken);

        await Assert.That(output[0]).IsEqualTo((byte)0);
    }

    /// <summary>Fills a page that has no background with opaque white.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MaskWithoutBackground_FillsWhiteUnderTheMask(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateStripedPage(0x02));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        _ = DjvuImages.Decode(source, 0, output, cancellationToken);

        await Assert.That(output.AsSpan(output.Length - ImageSize.PixelBytes).SequenceEqual(White)).IsTrue();
    }

    /// <summary>Rejects a background that is not a JPEG stream.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BackgroundNotJpeg_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Wrap(CreatePage(CreateChunk("BGjp"u8, Body)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a JPEG background whose size differs from INFO.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BackgroundOfOtherSize_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-baseline.jpg");
        var jpeg = await File.ReadAllBytesAsync(path, cancellationToken);
        var source = Wrap(CreatePage(CreateChunk("BGjp"u8, jpeg)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds the chunks named in a comma list, where a trailing bang makes the chunk empty.</summary>
    /// <param name="list">The comma-separated identifiers.</param>
    /// <returns>The chunks.</returns>
    private static byte[][] CreateChunks(string list)
    {
        var chunks = new List<byte[]>();
        foreach (var entry in list.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var empty = entry.EndsWith('!');
            var identifier = System.Text.Encoding.ASCII.GetBytes(entry.TrimEnd('!'));
            var payload = identifier.AsSpan().SequenceEqual("Smmr"u8) && !empty ? CreateStripedPayload(0x02) : Body;
            chunks.Add(identifier.AsSpan().SequenceEqual("INFO"u8) ? CreateInformation(MaskWidth, MaskRows) : CreateChunk(identifier, empty ? [] : payload));
        }

        return [.. chunks];
    }
}
