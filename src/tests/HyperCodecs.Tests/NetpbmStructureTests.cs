// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Netpbm headers, tuple types and raster layouts at their boundaries.</summary>
public sealed class NetpbmStructureTests
{
    /// <summary>Rejects classic and PAM streams that are malformed.</summary>
    /// <param name="text">The header and raster as Latin-1 text.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("P5\n0 1 255\nA")]
    [Arguments("P5\n1 0 255\nA")]
    [Arguments("P5\n1 1 0\nA")]
    [Arguments("P5\n1 1\n255")]
    [Arguments("P5\n1 1\n255X")]
    [Arguments("P5\n1 1\n255#")]
    [Arguments("P1\n1 1\n")]
    [Arguments("P2\n1 1\n255\n   ")]
    [Arguments("P2\n1 1\n255\n# trailing comment")]
    [Arguments("P7 junk\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nMAXVAL 255\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nENDHDR\nA")]
    [Arguments("P7\nHEIGHT 1\nDEPTH 1\nMAXVAL 255\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nDEPTH 1\nMAXVAL 255\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nMAXVAL 255\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nMAXVAL 255")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nMAXVAL 255\nTUPLTYPE BLACKANDWHITE\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 2\nMAXVAL 255\nTUPLTYPE RGB\nENDHDR\nAB")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nMAXVAL 255\nBOGUS 1\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 1\nMAXVAL 255\nBOGUS\nENDHDR\nA")]
    public async Task Decode_MalformedStream_Throws(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects PAM images whose tuple has no visual interpretation.</summary>
    /// <param name="text">The header and raster.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 5\nMAXVAL 255\nENDHDR\nABCDE")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nDEPTH 3\nMAXVAL 255\nTUPLTYPE RGB\nTUPLTYPE ALPHA\nENDHDR\nABC")]
    public async Task Decode_UnknownTuple_Throws(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes PAM tuple types, with and without a declared tuple, at several depths and sample ranges.</summary>
    /// <param name="tuple">The declared tuple, or empty to infer it from the depth.</param>
    /// <param name="depth">The samples per pixel.</param>
    /// <param name="maximum">The maximum sample value.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", 1, 255)]
    [Arguments("", 2, 255)]
    [Arguments("", 3, 255)]
    [Arguments("", 4, 255)]
    [Arguments("BLACKANDWHITE", 1, 1)]
    [Arguments("BLACKANDWHITE_ALPHA", 2, 1)]
    [Arguments("GRAYSCALE", 1, 100)]
    [Arguments("GRAYSCALE", 2, 255)]
    [Arguments("GRAYSCALE_ALPHA", 2, 255)]
    [Arguments("GRAYSCALE_ALPHA", 2, 100)]
    [Arguments("RGB", 4, 255)]
    [Arguments("RGB", 3, 100)]
    [Arguments("RGB_ALPHA", 5, 255)]
    [Arguments("RGB_ALPHA", 4, 100)]
    public async Task Decode_PamTuple_Succeeds(string tuple, int depth, int maximum, CancellationToken cancellationToken)
    {
        var tupleLine = tuple.Length == 0 ? string.Empty : $"TUPLTYPE {tuple}\n";
        var header = $"P7\n# comment\n\nWIDTH 1\nHEIGHT 1\nDEPTH {depth}\nMAXVAL {maximum}\n{tupleLine}ENDHDR\n";
        byte[] source = [.. Encoding.Latin1.GetBytes(header), .. new byte[depth]];
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(new(1, 1));
    }

    /// <summary>Decodes raw and plain grayscale rasters whose maximum sample is not 255.</summary>
    /// <param name="text">The header and raster.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("P5\n2 1\n100\n2d")]
    [Arguments("P2\n2 1\n100\n50 100")]
    [Arguments("P3\n1 1\n100\n1 2 3")]
    public async Task Decode_ScaledSamples_Succeeds(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(size);
    }
}
