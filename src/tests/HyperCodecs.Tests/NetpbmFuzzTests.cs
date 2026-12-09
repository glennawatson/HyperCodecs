// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded deterministic mutations and SIMD expansion of Netpbm input.</summary>
public sealed class NetpbmFuzzTests
{
    /// <summary>The repeatable mutation seed.</summary>
    private const int Seed = 0x19412E;

    /// <summary>The maximum number of mutations per fixture.</summary>
    private const int Cases = 64;

    /// <summary>The number of bytes a mutation can leave in the output.</summary>
    private const int OutputCapacity = 4096;

    /// <summary>The marker beyond the supplied output span.</summary>
    private const byte Canary = 0xE3;

    /// <summary>The number of values a byte holds.</summary>
    private const int ByteValues = byte.MaxValue + 1;

    /// <summary>Mutates each layout without allocating output based on untrusted dimensions.</summary>
    /// <param name="name">The independently encoded Netpbm fixture.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-netpbm-p1.pbm")]
    [Arguments("image-netpbm-p2.pgm")]
    [Arguments("image-netpbm-p3.ppm")]
    [Arguments("image-netpbm-p4.pbm")]
    [Arguments("image-netpbm-p5.pgm")]
    [Arguments("image-netpbm-p6.ppm")]
    [Arguments("image-netpbm-p7.pam")]
    public async Task Decode_MutatedFixtures_RejectsInvalidDataOrDecodesWithinBuffer(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var fixture = await File.ReadAllBytesAsync(path, cancellationToken);
        var destination = new byte[OutputCapacity + 1];
        destination[^1] = Canary;
        var random = new SeededRandom(Seed);
        for (var pass = 0; pass < Cases; pass++)
        {
            var length = (pass & 1) == 0 ? fixture.Length : random.Next(fixture.Length + 1);
            var source = fixture.AsSpan(0, length).ToArray();
            if (source.Length > 0)
            {
                source[random.Next(source.Length)] = (byte)random.Next(ByteValues);
            }

            DecodeBounded(source, destination.AsSpan(0, OutputCapacity), cancellationToken);
        }

        await Assert.That(destination[^1]).IsEqualTo(Canary);
    }

    /// <summary>Verifies that grayscale SIMD and scalar kernels agree across vector boundaries.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_GrayByteRasters_VectorAndScalarOutputAgree(CancellationToken cancellationToken)
    {
        for (var width = 1; width <= Cases; width++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var grayscale = RandomData.Bytes(Seed + width, width);
            var length = new ImageSize(width, 1).RedGreenBlueAlphaByteCount;
            var scalar = new byte[length];
            var vector = new byte[length];
            NetpbmByteRaster.ExpandGray(grayscale, scalar, vectorize: false);
            NetpbmByteRaster.ExpandGray(grayscale, vector, vectorize: Vector128.IsHardwareAccelerated);
            await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
        }
    }

    /// <summary>Verifies that SIMD bitmap expansion preserves bit order, polarity and row padding.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PackedBitmapRows_VectorAndScalarOutputAgree(CancellationToken cancellationToken)
    {
        const int BitsPerByte = 8;
        for (var width = 1; width <= Cases; width++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packed = RandomData.Bytes(Seed + width, (width + BitsPerByte - 1) / BitsPerByte);
            var length = new ImageSize(width, 1).RedGreenBlueAlphaByteCount;
            var scalar = new byte[length];
            var vector = new byte[length];
            NetpbmBitmap.DecodePackedRow(packed, scalar, width, vectorize: false);
            NetpbmBitmap.DecodePackedRow(packed, vector, width, vectorize: Vector128.IsHardwareAccelerated);
            await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
        }
    }

    /// <summary>Allows only documented rejection paths, so broken bounds checks fail the test.</summary>
    /// <param name="source">The mutated bytes.</param>
    /// <param name="destination">The bounded caller-owned output.</param>
    /// <param name="cancellationToken">Cancels parsing or decoding.</param>
    private static void DecodeBounded(byte[] source, Span<byte> destination, CancellationToken cancellationToken)
    {
        try
        {
            _ = ImageDecoders.Decode(source, destination, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // The mutation may corrupt the header or raster.
        }
        catch (NotSupportedException)
        {
            // The mutation may remove the recognized format or an interpretable PAM tuple.
        }
        catch (ArgumentException error) when (error.ParamName == nameof(destination))
        {
            // The mutation may declare an image larger than the bounded buffer.
        }
    }
}
