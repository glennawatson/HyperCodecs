// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR average entropy decoder on hand-built macroblocks.</summary>
public sealed class JpegXrAverageEntropyTests
{
    /// <summary>The refinement width of a fresh model.</summary>
    private const int InitialBits = JpegXrTestMacroblocks.InitialBits;

    /// <summary>A short escape length field.</summary>
    private const uint ShortLength = 0;

    /// <summary>The escape length with no extension.</summary>
    private const int ShortEscape = 4;

    /// <summary>The escape length that carries only the first extension.</summary>
    private const int MediumEscape = 19;

    /// <summary>The escape length that carries both extensions.</summary>
    private const int LongEscape = 22;

    /// <summary>The offset every escaped level carries.</summary>
    private const int EscapeOffset = 1;

    /// <summary>Reads an escaped level whose length needs no extension.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ShortEscape_AddsTheLengthBits()
    {
        var bits = JpegXrTestMacroblocks.LumaEscape(ShortLength, 0, ShortEscape, false, false);
        var residual = Read(bits);
        await Assert.That(residual.Y).IsEqualTo(((1 << ShortEscape) + EscapeOffset) << InitialBits);
        await Assert.That(residual.U).IsEqualTo(0);
        await Assert.That(residual.V).IsEqualTo(0);
    }

    /// <summary>Reads an escaped level with the first extension.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_MediumEscape_AddsTheFirstExtension()
    {
        var bits = JpegXrTestMacroblocks.LumaEscape(JpegXrTestMacroblocks.SaturatedLength, 0, MediumEscape, false, false);
        await Assert.That(Read(bits).Y).IsEqualTo(((1 << MediumEscape) + EscapeOffset) << InitialBits);
    }

    /// <summary>Reads an escaped level with both extensions.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_LongEscape_AddsBothExtensions()
    {
        var bits = JpegXrTestMacroblocks.LumaEscape(JpegXrTestMacroblocks.SaturatedLength, JpegXrTestMacroblocks.SaturatedExtension, LongEscape, true, false);
        await Assert.That(Read(bits).Y).IsEqualTo(((1 << LongEscape) + EscapeOffset) << InitialBits);
    }

    /// <summary>Reads one color macroblock with fresh models.</summary>
    /// <param name="bits">The macroblock bits.</param>
    /// <returns>The residuals.</returns>
    private static JpegXrCoefficients Read(MostSignificantBitSequence bits)
    {
        var data = bits.ToArray();
        var reader = new MostSignificantBitReader(data);
        var luma = JpegXrAverageEntropy.CreateModel();
        var chroma = JpegXrAverageEntropy.CreateModel();
        return JpegXrAverageEntropy.Read(ref reader, ref luma, ref chroma, true);
    }
}
