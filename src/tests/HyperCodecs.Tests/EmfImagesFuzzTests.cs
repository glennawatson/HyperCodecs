// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.TestData;

namespace HyperCodecs.Tests;

/// <summary>Checks that altered and cut-short EMF and EMF+ files are rejected or drawn inside their output.</summary>
public sealed class EmfImagesFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 512;

    /// <summary>The largest page the fuzz tests allocate for.</summary>
    private const int MaximumDimension = 0x40;

    /// <summary>The marker written after the page in the output buffer.</summary>
    private const byte Canary = 0x5A;

    /// <summary>Changes one byte of a valid EMF and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_AlteredByte_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = EmfFixture.Create();
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => DecodesSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid EMF short and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_CutShort_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = EmfFixture.Create();
        Gen.Int[0, seed.Length - 1]
            .Sample(length => DecodesSafely(seed[..length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Changes one byte of a valid EMF+ file and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_AlteredByte_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = PlusSeed();
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => RendersSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid EMF+ file short and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_CutShort_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = PlusSeed();
        Gen.Int[0, seed.Length - 1]
            .Sample(length => RendersSafely(seed[..length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Builds an EMF+ file with a clear, fills and a transform.</summary>
    /// <returns>The file.</returns>
    private static byte[] PlusSeed() =>
        EmfPlusTestFile.Simple(
            EmfPlusTestFile.Record(EmfPlusTestFile.ClearType, 0, EmfPlusTestFile.Words(EmfPlusTestFile.BlueArgb)),
            EmfPlusTestFile.Record(EmfPlusTestFile.RotateWorldType, 0, EmfPlusTestFile.Floats(0x2D)),
            EmfPlusTestFile.Rectangle(EmfPlusTestFile.RedArgb, 1, 1, 0x03, 0x03),
            EmfPlusTestFile.Ellipse(0x80FF0000, 0x02, 0x02, 0x04, 0x04));

    /// <summary>Applies an alteration to a copy of the seed.</summary>
    /// <param name="seed">The valid file.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[] seed, Alteration alteration)
    {
        var copy = seed.ToArray();
        copy[alteration.Offset] = alteration.Value;
        return copy;
    }

    /// <summary>Decodes into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="source">The file.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <exception cref="InvalidOperationException">The decoder wrote outside the page.</exception>
    private static void DecodesSafely(byte[] source, CancellationToken cancellationToken)
    {
        var output = new byte[new ImageSize(MaximumDimension, MaximumDimension).RedGreenBlueAlphaByteCount + 1];
        output[^1] = Canary;
        try
        {
            var size = EmfImages.GetSize(source, cancellationToken);
            if (size.Width > MaximumDimension || size.Height > MaximumDimension)
            {
                return;
            }

            _ = EmfImages.Decode(source, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return;
        }

        if (output[^1] != Canary)
        {
            throw new InvalidOperationException("The decoder wrote past the page.");
        }
    }

    /// <summary>Renders into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="source">The file.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <exception cref="InvalidOperationException">The renderer wrote outside the page.</exception>
    private static void RendersSafely(byte[] source, CancellationToken cancellationToken)
    {
        var size = new ImageSize(EmfPlusTestFile.Side, EmfPlusTestFile.Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Canary;
        try
        {
            EmfPlusRenderer.Render(source, size, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return;
        }

        if (output[^1] != Canary)
        {
            throw new InvalidOperationException("The renderer wrote past the page.");
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Offset">The position.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Offset, byte Value);
}
