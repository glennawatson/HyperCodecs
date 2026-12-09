// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks XBM decoding against ImageMagick and exercises the declaration grammar.</summary>
public sealed class XbmImagesTests
{
    /// <summary>The width of the X10 fixture, which requires padding in every row.</summary>
    private const int X10Width = 17;

    /// <summary>The height of the X10 fixture.</summary>
    private const int X10Height = 3;

    /// <summary>The width of the ImageMagick-encoded X11 bitmap.</summary>
    private const int X11Width = 131;

    /// <summary>The height of the ImageMagick-encoded X11 bitmap.</summary>
    private const int X11Height = 41;

    /// <summary>Gets a one-pixel bitmap whose unused bits must not spill into the next row.</summary>
    private static ReadOnlySpan<byte> SinglePixel => "# define a_width 1\n#define a_height 1\nstatic unsigned char a_bits[] = { 0xff };"u8;

    /// <summary>Checks the exact RGBA output and hotspot coordinates for each storage unit size.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="width">The expected number of columns.</param>
    /// <param name="height">The expected number of rows.</param>
    /// <param name="hotspotX">The expected horizontal hotspot.</param>
    /// <param name="hotspotY">The expected vertical hotspot.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-x11.xbm", X11Width, X11Height, -1, -1)]
    [Arguments("image-x10.xbm", X10Width, X10Height, X10Width - 1, X10Height - 1)]
    public async Task Decode_IndependentReference_MatchesRedGreenBlueAlpha(
        string name,
        int width,
        int height,
        int hotspotX,
        int hotspotY,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expectedChecksum = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var expected = new XbmImageInformation(new(width, height), hotspotX, hotspotY);
        var output = new byte[expected.Size.RedGreenBlueAlphaByteCount];
        await Assert.That(XbmImages.Matches(source, cancellationToken)).IsTrue();
        await Assert.That(XbmImages.GetInformation(source, cancellationToken)).IsEqualTo(expected);
        await Assert.That(XbmImages.Decode(source, output, cancellationToken)).IsEqualTo(expected);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expectedChecksum.Trim());
    }

    /// <summary>Reads C comments and literal bases without interpreting C constructs.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CommentsAndLiteralBases_ReadsPixelsAndOptionalHotspot(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const int Height = 2;
        var source = """
            /* #define misleading_width 9000 */
            # /* note */ define cursor_y_hot 0
            #define cursor_height 02
            #define cursor_width 0X02
            static const char cursor_bits[] = {
              -127, // Both a sign and unused padding bits.
              +2, 0377, /* A C array may include unused elements. */
            };
            """u8.ToArray();
        var expected = new XbmImageInformation(new(Width, Height), -1, 0);
        var output = new byte[expected.Size.RedGreenBlueAlphaByteCount];
        byte[] expectedPixels =
        [
            0, 0, 0, 0xff, 0xff, 0xff, 0xff, 0xff,
            0xff, 0xff, 0xff, 0xff, 0, 0, 0, 0xff,
        ];

        var decoded = XbmImages.Decode(source, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(expected);
        await Assert.That(output.AsSpan().SequenceEqual(expectedPixels)).IsTrue();
    }

    /// <summary>Rejects dimensions and declarations that do not describe one valid bitmap.</summary>
    /// <param name="source">The malformed XBM source.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("#define c_width 0\n#define c_height 1\nstatic char c_bits[] = { 0 };")]
    [Arguments("#define c_width 2147483648\n#define c_height 1\nstatic char c_bits[] = { 0 };")]
    [Arguments("#define c_width 2147483647\n#define c_height 1\nstatic char c_bits[] = { 0 };")]
    [Arguments("#define c_width 1\n#define c_width 1\n#define c_height 1\nstatic char c_bits[] = { 0 };")]
    [Arguments("#define c_width 1\n#define d_height 1\nstatic char c_bits[] = { 0 };")]
    [Arguments("#define c_width 1\n#define c_height 1\nstatic char d_bits[] = { 0 };")]
    public async Task GetInformation_InvalidDeclarations_ThrowsInvalidData(string source, CancellationToken cancellationToken)
    {
        var encoded = Encoding.UTF8.GetBytes(source);
        await Assert.That(() => XbmImages.GetInformation(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects truncated data, non-integer data, invalid tokens and executable expressions.</summary>
    /// <param name="initializer">The malformed initializer and trailer.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("}")]
    [Arguments("0xff,")]
    [Arguments("0x100 };")]
    [Arguments("0x };")]
    [Arguments("019 };")]
    [Arguments("0xff 0xff };")]
    [Arguments("0xff + 1 };")]
    [Arguments("run() };")]
    [Arguments("0 }; /*")]
    [Arguments("0 }; extra();")]
    public async Task Decode_InvalidInitializer_ThrowsInvalidData(string initializer, CancellationToken cancellationToken)
    {
        var source = Encoding.UTF8.GetBytes($"#define c_width 1\n#define c_height 1\nstatic char c_bits[] = {{ {initializer}");
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => XbmImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Leaves bytes after the packed output unchanged.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OversizedOutput_PreservesTrailingBytes(CancellationToken cancellationToken)
    {
        var output = new byte[ImageSize.PixelBytes + 1];
        var information = XbmImages.Decode(SinglePixel, output, cancellationToken);
        await Assert.That(information.Size).IsEqualTo(new(1, 1));
        await Assert.That(output[^1]).IsEqualTo((byte)0);
        await Assert.That(output[^sizeof(ushort)]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects a buffer that cannot hold the complete pixel output.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortOutput_ThrowsArgumentOutOfRangeException(CancellationToken cancellationToken)
    {
        var output = new byte[ImageSize.PixelBytes - 1];
        await Assert.That(() => XbmImages.Decode(SinglePixel, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Recognizes bitmap declarations through a UTF-8 BOM without treating XPM as XBM.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_BitmapAndPixmapPreambles_DistinguishesFormats(CancellationToken cancellationToken)
    {
        await Assert.That(XbmImages.Matches("\uFEFF// comment\n#define x_width 1"u8, cancellationToken)).IsTrue();
        await Assert.That(XbmImages.Matches("/* XPM */\nstatic char *x[] = {"u8, cancellationToken)).IsFalse();
        await Assert.That(XbmImages.Matches("/* XBM"u8, cancellationToken)).IsFalse();
    }

    /// <summary>Honors cancellation before reading declarations or writing pixels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Cancelled_ThrowsOperationCanceledException()
    {
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => XbmImages.Decode(SinglePixel, [], token)).Throws<OperationCanceledException>();
    }
}
