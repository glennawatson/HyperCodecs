// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks XPM image pixels, metadata, and validation.</summary>
public sealed class XpmImagesTests
{
    /// <summary>The C-array fixture encoded and decoded by ImageMagick.</summary>
    private const string CStringFixture = "image-palette.xpm";

    /// <summary>The plain XPM2 fixture with fixed-width symbols and a hotspot.</summary>
    private const string TextFixture = "image-hotspot.xpm2";

    /// <summary>The width and height of the ImageMagick sample.</summary>
    private const int PaletteSize = 16;

    /// <summary>The width of the plain XPM2 sample.</summary>
    private const int TextWidth = 3;

    /// <summary>The height of the plain XPM2 sample.</summary>
    private const int TextHeight = 2;

    /// <summary>The maximum number of mutations per fixture.</summary>
    private const int Mutations = 128;

    /// <summary>The seed used to select mutations.</summary>
    private const int MutationSeed = 0x58504D;

    /// <summary>Compares the C-array fixture against an independent decode.</summary>
    /// <param name="cancellationToken">Cancels the file reads and decode.</param>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Decode_CStringFixture_MatchesIndependentPixels(CancellationToken cancellationToken)
    {
        var fixture = Fixture(CStringFixture);
        var input = await File.ReadAllBytesAsync(fixture, cancellationToken);
        var hash = await File.ReadAllTextAsync($"{fixture}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(input, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = ImageDecoders.Decode(input, pixels, cancellationToken);
        await Assert.That(actual).IsEqualTo(new(PaletteSize, PaletteSize));
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(hash.Trim());
        await Assert.That(XpmImages.GetHotspot(input, cancellationToken)).IsNull();
    }

    /// <summary>Checks fixed-width symbols, color key priority, transparency, and hotspot metadata in plain XPM2.</summary>
    /// <param name="cancellationToken">Cancels the file read and decode.</param>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Decode_NaturalXpm2_ReturnsPaletteAndHotspot(CancellationToken cancellationToken)
    {
        var input = await File.ReadAllBytesAsync(Fixture(TextFixture), cancellationToken);
        var size = ImageDecoders.GetSize(input, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = ImageDecoders.Decode(input, pixels, cancellationToken);
        var expected = Convert.FromHexString("0000000087CEFAFF112233FF112233FF000000006B6B6BFF");
        await Assert.That(actual).IsEqualTo(new(TextWidth, TextHeight));
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(XpmImages.GetHotspot(input, cancellationToken)).IsEqualTo((XpmHotspot?)new XpmHotspot(1, 0));
    }

    /// <summary>Checks escaped C delimiters, short hexadecimal precision and RGB device syntax.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Decode_CStringEscapes_UsesLiteralSymbols(CancellationToken cancellationToken)
    {
        var input = """
            /* XPM2 C */
            static const char *const fixture[] = {
            // A quote and a backslash are stored in escaped form.
            "2 1 2 1",
            "\" c #1AF",
            "\\ c rgb:a/2233/4",
            "\"\\",
            };
            """u8.ToArray();
        var pixels = new byte[ImageDecoders.GetSize(input, cancellationToken).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(input, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(Convert.FromHexString("10A0F0FFAA2244FF"))).IsTrue();
    }

    /// <summary>Rejects malformed values, rows, and palette symbols as invalid data.</summary>
    /// <param name="data">The text following the XPM2 signature.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("1 1 1 1 0\na c red\na")]
    [Arguments("1 1 2 1\na c red\na c blue\na")]
    [Arguments("1 1 1 1\na c red\nb")]
    [Arguments("1 1 1 1\na c red\naa")]
    [Arguments("1 1 1 1\na s no-pixel-color\na")]
    [Arguments("1 1 1 1 XPMEXT\na c red\na\nXPMEXT no-end")]
    [Arguments("2147483647 1 1 1\na c red\na")]
    public async Task Decode_InvalidXpm_ThrowsInvalidData(string data, CancellationToken cancellationToken)
    {
        var input = Encoding.ASCII.GetBytes($"! XPM2\n{data}");
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(input, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects corrupted files or decodes them within the validated output span.</summary>
    /// <param name="fixture">The source image to mutate.</param>
    /// <param name="cancellationToken">Cancels the file read and decode.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(CStringFixture)]
    [Arguments(TextFixture)]
    public async Task Decode_BoundedMutations_RejectsInvalidDataOrStaysWithinOutput(string fixture, CancellationToken cancellationToken)
    {
        var input = await File.ReadAllBytesAsync(Fixture(fixture), cancellationToken);
        var firstMutable = Array.IndexOf(input, (byte)'\n') + 1;
        var random = new SeededRandom(MutationSeed);
        var rejects = 0;
        for (var iteration = 0; iteration < Mutations; iteration++)
        {
            var altered = input.ToArray();
            altered[random.Next(firstMutable, input.Length)] = (byte)random.Next(byte.MaxValue + 1);
            if (!TryDecodeMutation(altered, cancellationToken))
            {
                rejects++;
            }
        }

        await Assert.That(rejects).IsGreaterThan(0);
    }

    /// <summary>Confirms that rejection is well-formed and that decoded images respect the output extent.</summary>
    /// <param name="encoded">The corrupted image.</param>
    /// <param name="cancellationToken">Cancels decode.</param>
    /// <returns>Whether the decoder accepted the bytes.</returns>
    /// <exception cref="InvalidOperationException">A decode reports a wrong size or touches the sentinel byte.</exception>
    private static bool TryDecodeMutation(byte[] encoded, CancellationToken cancellationToken)
    {
        const byte Sentinel = 0xC7;
        try
        {
            var size = ImageDecoders.GetSize(encoded, cancellationToken);
            var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
            pixels[^1] = Sentinel;
            if (ImageDecoders.Decode(encoded, pixels, cancellationToken) != size || pixels[^1] != Sentinel)
            {
                throw new InvalidOperationException("The XPM decoder did not respect the measured output extent.");
            }

            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Finds a fixture beside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
