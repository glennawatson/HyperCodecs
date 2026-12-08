// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.TestData;

namespace HyperCodecs.Tests;

/// <summary>Checks managed EMF replay against independently specified pixels and malformed inputs.</summary>
public sealed class EmfImagesTests
{
    /// <summary>The header length used by the fixture.</summary>
    private const int HeaderBytes = 88;

    /// <summary>The number of byte mutations applied to the fixture.</summary>
    private const int MutationCount = 1024;

    /// <summary>The seed for a deterministic sequence of mutations.</summary>
    private const int MutationSeed = 0x45AF;

    /// <summary>The pixel size of one packed RGBA sample.</summary>
    private const int PixelBytes = 4;

    /// <summary>Verifies every pixel of the multilayer fixture, including the transparent background.</summary>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RecordedPrimitives_MatchExpectedPixels(CancellationToken cancellationToken)
    {
        var source = EmfFixture.Create();
        var size = EmfImages.GetSize(source, cancellationToken);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        actual.AsSpan().Fill(byte.MaxValue);
        var decoded = EmfImages.Decode(source, actual, cancellationToken);
        await Assert.That(size).IsEqualTo(EmfFixture.Size);
        await Assert.That(decoded).IsEqualTo(size);
        var expected = ExpectedPixels(size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies the BGRX transfer, including the SIMD tail and the bitmap's origin convention.</summary>
    /// <param name="topDown">Whether the first encoded row is the top row.</param>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_EmbeddedDib_ProducesOpaqueTopDownRedGreenBlueAlpha(bool topDown, CancellationToken cancellationToken)
    {
        const int DeviceIndependentBitmapWidth = 17;
        const int DeviceIndependentBitmapHeight = 7;
        var size = new ImageSize(DeviceIndependentBitmapWidth, DeviceIndependentBitmapHeight);
        var source = EmfFixture.CreateDeviceIndependentBitmap(size, topDown);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = EmfImages.Decode(source, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        var expected = ExpectedDeviceIndependentBitmap(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects an undersized record before it can read a following record's data.</summary>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortRecord_ThrowsInvalidDataException(CancellationToken cancellationToken)
    {
        const int RecordPrefixLength = 8;
        var source = EmfFixture.Create();
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(HeaderBytes + sizeof(uint)), RecordPrefixLength);
        var destination = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => EmfImages.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file whose terminal size field does not describe the EOF record.</summary>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadEndSize_ThrowsInvalidDataException(CancellationToken cancellationToken)
    {
        var source = EmfFixture.Create();
        source[^1] = 1;
        var destination = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => EmfImages.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a DIB offset that addresses the next metafile record.</summary>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DibDataOutsideRecord_ThrowsInvalidDataException(CancellationToken cancellationToken)
    {
        const int DeviceIndependentBitmapBitsOffset = 56;
        var size = EmfFixture.Size;
        var source = EmfFixture.CreateDeviceIndependentBitmap(size, topDown: false);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(HeaderBytes + DeviceIndependentBitmapBitsOffset), source.Length - HeaderBytes);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => EmfImages.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Stops before replay when cancellation has already been requested.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Cancelled_ThrowsOperationCanceledException()
    {
        var source = EmfFixture.Create();
        var destination = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount];
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => EmfImages.Decode(source, destination, cancelled)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects any strict prefix of the complete metafile.</summary>
    /// <param name="cancellationToken">Cancels fixture replay.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedFile_ThrowsInvalidDataException(CancellationToken cancellationToken)
    {
        var source = EmfFixture.Create();
        var destination = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount];
        for (var length = 0; length < source.Length; length++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Assert.That(() => EmfImages.Decode(source.AsSpan(0, length), destination, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that bounded single-bit mutations either replay or fail with the documented format exceptions.</summary>
    /// <param name="deviceIndependentBitmap">Whether to mutate a bitmap transfer instead of a vector drawing.</param>
    /// <param name="cancellationToken">Cancels the mutation loop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_MutatedRecords_RemainBounded(bool deviceIndependentBitmap, CancellationToken cancellationToken)
    {
        const int BitsPerByte = 8;
        var size = new ImageSize(0x11, 0x07);
        var source = deviceIndependentBitmap ? EmfFixture.CreateDeviceIndependentBitmap(size, topDown: false) : EmfFixture.Create();
        var random = new SeededRandom(MutationSeed);
        var guard = new byte[EmfFixture.Size.RedGreenBlueAlphaByteCount + sizeof(uint)];
        ReadOnlySpan<byte> expectedGuard = [0xFF, 0xFF, 0xFF, 0xFF];
        var length = guard.Length - sizeof(uint);
        guard.AsSpan(length).Fill(byte.MaxValue);
        for (var iteration = 0; iteration < MutationCount; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = random.Next(source.Length);
            var mask = (byte)(1 << random.Next(BitsPerByte));
            source[index] ^= mask;
            ReplayMutation(source, guard, length, cancellationToken);
            source[index] ^= mask;
        }

        await Assert.That(guard.AsSpan(length).SequenceEqual(expectedGuard)).IsTrue();
    }

    /// <summary>Attempts a mutated decode without allocating a destination from the mutated dimensions.</summary>
    /// <param name="source">The mutated file.</param>
    /// <param name="destination">The fixed-size output.</param>
    /// <param name="maximumBytes">The output limit before sentinel bytes.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReplayMutation(byte[] source, Span<byte> destination, int maximumBytes, CancellationToken token)
    {
        try
        {
            var size = EmfImages.GetSize(source, token);
            if (size.RedGreenBlueAlphaByteCount <= maximumBytes)
            {
                _ = EmfImages.Decode(source, destination, token);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // Format errors are a successful outcome for mutated input.
        }
    }

    /// <summary>Constructs the expected reference image from the fixture's hand-calculated device coordinates.</summary>
    /// <param name="size">The exact reference dimensions.</param>
    /// <returns>The expected transparent RGBA image.</returns>
    private static byte[] ExpectedPixels(ImageSize size)
    {
        const int LineY = 100;
        const int LineEnd = 181;
        const int PixelX = 200;
        const int PixelY = 150;
        ReadOnlySpan<byte> black = [0, 0, 0, 0xFF];
        ReadOnlySpan<byte> blue = [0x19, 0x42, 0xA7, 0xFF];
        ReadOnlySpan<byte> green = [0x51, 0xCC, 0x6C, 0xFF];
        ReadOnlySpan<byte> red = [0xD3, 0x41, 0x1D, 0xFF];
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        FillRectangle(expected, size.Width, new(0x14, 0x0A, 0x78, 0x50), blue);
        FillRectangle(expected, size.Width, new(0x20, 0x24, 0x58, 0x3B), green);
        FillRectangle(expected, size.Width, new(0, LineY, LineEnd, LineY + 1), black);
        FillRectangle(expected, size.Width, new(PixelX, PixelY, PixelX + 1, PixelY + 1), red);
        FillTriangle(expected, size.Width, blue);
        return expected;
    }

    /// <summary>Constructs canonical opaque RGBA without consulting the input stride or row order.</summary>
    /// <param name="size">The exact reference dimensions.</param>
    /// <returns>The expected packed pixels.</returns>
    private static byte[] ExpectedDeviceIndependentBitmap(ImageSize size)
    {
        const int Blue = 2;
        const int Alpha = 3;
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var offset = ((y * size.Width) + x) * PixelBytes;
                expected[offset] = (byte)x;
                expected[offset + 1] = (byte)y;
                expected[offset + Blue] = EmfFixture.DeviceIndependentBitmapBlue;
                expected[offset + Alpha] = byte.MaxValue;
            }
        }

        return expected;
    }

    /// <summary>Fills the half-open rectangle in the reference image.</summary>
    /// <param name="pixels">The packed reference buffer.</param>
    /// <param name="stride">The row width in pixels.</param>
    /// <param name="bounds">The expected bounds.</param>
    /// <param name="color">The expected RGBA sample.</param>
    private static void FillRectangle(Span<byte> pixels, int stride, Box bounds, ReadOnlySpan<byte> color)
    {
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                color.CopyTo(pixels[(((y * stride) + x) * PixelBytes)..]);
            }
        }
    }

    /// <summary>Fills the compact triangle, excluding centres lying on the descending edge.</summary>
    /// <param name="pixels">The packed reference buffer.</param>
    /// <param name="stride">The row width in pixels.</param>
    /// <param name="color">The expected RGBA sample.</param>
    private static void FillTriangle(Span<byte> pixels, int stride, ReadOnlySpan<byte> color)
    {
        const int Left = 150;
        const int Top = 120;
        const int PixelsAtTop = 19;
        for (var row = 0; row < PixelsAtTop; row++)
        {
            FillRectangle(pixels, stride, new(Left, Top + row, Left + PixelsAtTop - row, Top + row + 1), color);
        }
    }

    /// <summary>A half-open box in the expected image.</summary>
    /// <param name="Left">The inclusive first column.</param>
    /// <param name="Top">The inclusive first row.</param>
    /// <param name="Right">The exclusive column limit.</param>
    /// <param name="Bottom">The exclusive row limit.</param>
    private readonly record struct Box(int Left, int Top, int Right, int Bottom);
}
