// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded EMF+ playback and RGBA output.</summary>
public sealed class EmfPlusRendererTests
{
    /// <summary>The hand-authored fixture width in device pixels.</summary>
    private const int Width = 10;

    /// <summary>The hand-authored fixture height in device pixels.</summary>
    private const int Height = 8;

    /// <summary>The length field of the first outer EMF comment.</summary>
    private const int CommentLengthOffset = 96;

    /// <summary>The length field of the first EMF+ fill record.</summary>
    private const int FillLengthOffset = 176;

    /// <summary>The brush ID of the first EMF+ fill record.</summary>
    private const int BrushIdentifierOffset = 184;

    /// <summary>The horizontal distance field of the world-space translation record.</summary>
    private const int TranslationXOffset = 256;

    /// <summary>The type field of the first EMF+ fill record.</summary>
    private const int FillTypeOffset = 172;

    /// <summary>The unsupported EmfPlusDrawRects record type.</summary>
    private const ushort DrawRects = 0x400B;

    /// <summary>The alternating high-bit pattern for each byte mutation.</summary>
    private const byte MutationMask = 0xA5;

    /// <summary>Compares every pixel with a hand-calculated grid independent of the renderer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RendersSolidFillsAcrossComments()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(FixturePath(), token);
        var expected = await File.ReadAllTextAsync($"{FixturePath()}.sha256", token);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;

        EmfPlusRenderer.Render(source, size, output, token);

        await Assert.That(Convert.ToHexString(SHA256.HashData(output.AsSpan(0, size.RedGreenBlueAlphaByteCount)))).IsEqualTo(expected.Trim());
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects a malformed size, missing brush, or non-finite transform before using it.</summary>
    /// <param name="offset">The byte offset of the invalid field.</param>
    /// <param name="value">The invalid field value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CommentLengthOffset, uint.MaxValue)]
    [Arguments(FillLengthOffset, 0U)]
    [Arguments(BrushIdentifierOffset, 0U)]
    [Arguments(TranslationXOffset, 0x7F800000U)]
    public async Task RejectsInvalidRecords(int offset, uint value)
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(FixturePath(), token);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(offset), value);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(() => EmfPlusRenderer.Render(source, size, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an unsupported drawing record instead of silently dropping it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsUnsupportedDrawingRecord()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(FixturePath(), token);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(FillTypeOffset), DrawRects);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(() => EmfPlusRenderer.Render(source, size, output, token)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that cancellation is observed before parsing or output writes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObservesCancellationBeforeReading()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(() => EmfPlusRenderer.Render([], default, [], cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks that bounded mutations either render safely or produce a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MutatedBytesRespectOutputBoundaries()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(FixturePath(), token);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;
        var rejected = 0;
        for (var offset = 0; offset < source.Length; offset++)
        {
            source[offset] ^= MutationMask;
            if (!TryRenderMutation(source, size, output, token))
            {
                rejected++;
            }

            source[offset] ^= MutationMask;
        }

        await Assert.That(rejected).IsGreaterThan(0);
        await Assert.That(rejected).IsLessThan(source.Length);
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects every truncated prefix of the fixture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsEveryTruncatedPrefix()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(FixturePath(), token);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var accepted = 0;
        for (var length = 0; length < source.Length; length++)
        {
            if (TryRenderMutation(source.AsSpan(0, length), size, output, token))
            {
                accepted++;
            }
        }

        await Assert.That(accepted).IsEqualTo(0);
    }

    /// <summary>Classifies normal rejection without hiding unexpected failures.</summary>
    /// <param name="source">The mutated fixture or prefix.</param>
    /// <param name="size">The bounded viewport.</param>
    /// <param name="output">The caller-owned output.</param>
    /// <param name="cancellationToken">Cancels parsing and drawing.</param>
    /// <returns>Whether the renderer accepted the input.</returns>
    private static bool TryRenderMutation(ReadOnlySpan<byte> source, ImageSize size, Span<byte> output, CancellationToken cancellationToken)
    {
        try
        {
            EmfPlusRenderer.Render(source, size, output, cancellationToken);
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Finds the hand-authored binary fixture next to the test assembly.</summary>
    /// <returns>The fixture path.</returns>
    private static string FixturePath() => Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-emfplus-solid.emf");
}
