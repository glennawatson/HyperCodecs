// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Damages the JPEG fields that go into a QuickTime Motion JPEG sample, and checks that writing gives a sample or a clear error.</summary>
public sealed class QuickTimeMotionJpegFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the tests.</summary>
    private const string Seed = "7cRk4WyN2pHs";

    /// <summary>The number of examples.</summary>
    private const int Cases = 3_000;

    /// <summary>The width of the pictures.</summary>
    private const int Width = 23;

    /// <summary>The height of the pictures.</summary>
    private const int Height = 17;

    /// <summary>The colour channels of a source picture.</summary>
    private const int Channels = 3;

    /// <summary>The JPEG quality.</summary>
    private const int Quality = 90;

    /// <summary>The most bytes that are changed.</summary>
    private const int MostChanges = 4;

    /// <summary>The bytes at the start of a JPEG that hold its tables and headers.</summary>
    private const int HeaderBytes = 700;

    /// <summary>The kinds of damage.</summary>
    private const int Kinds = 4;

    /// <summary>The kind of damage that cuts the input short.</summary>
    private const int Truncate = 2;

    /// <summary>The kind of damage that changes one byte of a header.</summary>
    private const int Header = 3;

    /// <summary>The valid JPEG inputs.</summary>
    private static readonly byte[][] Inputs = BuildInputs();

    /// <summary>Checks that damaged input only ever gives a sample or a clear error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_DamagedFields_GiveASampleOrAClearError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, Gen.Bool, static (first, second, markerless) => new Damage(first, second, markerless)).Sample(
            damage =>
            {
                var outcome = Write(damage);
                rejected += outcome ? 0 : 1;
                return true;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Writes a sample from damaged fields.</summary>
    /// <param name="damage">The seeds of the damage.</param>
    /// <returns>Whether a sample was written, or false when the input was refused with a clear error.</returns>
    private static bool Write(Damage damage)
    {
        var firstRandom = new SeededRandom(damage.First);
        var secondRandom = new SeededRandom(damage.Second);
        var first = Damaged(Inputs[firstRandom.Next(Inputs.Length)], firstRandom);
        var second = secondRandom.Next(Kinds) == 0 ? [] : Damaged(Inputs[secondRandom.Next(Inputs.Length)], secondRandom);
        var output = new ArrayBufferWriter<byte>();
        try
        {
            if (damage.Markerless)
            {
                QuickTimeMotionJpeg.WriteB(first, second, output, CancellationToken.None);
            }
            else
            {
                QuickTimeMotionJpeg.WriteA(first, second, output, CancellationToken.None);
            }

            return true;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Damages a copy of an input.</summary>
    /// <param name="source">The input.</param>
    /// <param name="random">The source of the damage.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damaged(byte[] source, SeededRandom random)
    {
        var kind = random.Next(Kinds);
        if (kind == Truncate)
        {
            return source[..random.Next(source.Length)];
        }

        var copy = source.ToArray();
        var limit = kind == Header ? Math.Min(HeaderBytes, copy.Length) : copy.Length;
        var count = 1 + random.Next(MostChanges);
        for (var change = 0; change < count; change++)
        {
            copy[random.Next(limit)] = (byte)random.Next(byte.MaxValue + 1);
        }

        return copy;
    }

    /// <summary>Builds the valid inputs.</summary>
    /// <returns>Colour and gray JPEGs.</returns>
    private static byte[][] BuildInputs()
    {
        var colour = new byte[Width * Height * Channels];
        new SeededRandom(1).NextBytes(colour);
        var gray = new byte[Width * Height];
        new SeededRandom(1).NextBytes(gray);
        var color420 = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(colour, new(Width, Height), Quality, JpegChromaSubsampling.Yuv420, color420, CancellationToken.None);
        var color422 = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(colour, new(Width, Height), Quality, JpegChromaSubsampling.Yuv422, color422, CancellationToken.None);
        var grayscale = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(gray, new(Width, Height), Quality, grayscale, CancellationToken.None);
        return [color420.WrittenSpan.ToArray(), color422.WrittenSpan.ToArray(), grayscale.WrittenSpan.ToArray()];
    }

    /// <summary>The seeds of one piece of damage.</summary>
    /// <param name="First">The seed of the first field.</param>
    /// <param name="Second">The seed of the second field.</param>
    /// <param name="Markerless">Whether the B variant is written.</param>
    private readonly record struct Damage(int First, int Second, bool Markerless);
}
