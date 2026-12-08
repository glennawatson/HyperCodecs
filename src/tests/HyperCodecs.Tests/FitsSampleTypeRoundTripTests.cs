// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Round-trips every FITS sample type through every codec that supports it.</summary>
public sealed class FitsSampleTypeRoundTripTests
{
    /// <summary>The side of the square test image.</summary>
    private const int Side = 16;

    /// <summary>The number of samples.</summary>
    private const int Count = Side * Side;

    /// <summary>The value written as BLANK.</summary>
    private const long Blank = 3;

    /// <summary>The number of distinct sample values.</summary>
    private const int Period = Count / 0x02;

    /// <summary>The largest accepted difference between physical values.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The distance between generated sample values.</summary>
    private const int Spread = 7;

    /// <summary>Round-trips byte samples through the codecs that accept them.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    [Arguments(FitsTileCompression.Rice)]
    [Arguments(FitsTileCompression.Plio)]
    public async Task Tiled_Bytes_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<byte>(compression, token)).IsTrue();

    /// <summary>Round-trips 16-bit samples through the codecs that accept them.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    [Arguments(FitsTileCompression.Rice)]
    [Arguments(FitsTileCompression.Plio)]
    [Arguments(FitsTileCompression.HCompress)]
    public async Task Tiled_Int16_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<short>(compression, token)).IsTrue();

    /// <summary>Round-trips 32-bit samples through the codecs that accept them.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    [Arguments(FitsTileCompression.Rice)]
    [Arguments(FitsTileCompression.Plio)]
    [Arguments(FitsTileCompression.HCompress)]
    public async Task Tiled_Int32_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<int>(compression, token)).IsTrue();

    /// <summary>Round-trips 64-bit samples through the codecs that accept them.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    [Arguments(FitsTileCompression.Plio)]
    public async Task Tiled_Int64_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<long>(compression, token)).IsTrue();

    /// <summary>Round-trips single-precision samples through the lossless codecs.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    public async Task Tiled_Single_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<float>(compression, token)).IsTrue();

    /// <summary>Round-trips double-precision samples through the lossless codecs.</summary>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FitsTileCompression.Gzip)]
    [Arguments(FitsTileCompression.ShuffledGzip)]
    public async Task Tiled_Double_RoundTrip(FitsTileCompression compression, CancellationToken token) =>
        await Assert.That(Tiled<double>(compression, token)).IsTrue();

    /// <summary>Reads every untiled sample type as physical values, with and without BLANK.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Physical_EveryType_ReadsBack(CancellationToken token)
    {
        await Assert.That(Physical<byte>(token)).IsTrue();
        await Assert.That(Physical<short>(token)).IsTrue();
        await Assert.That(Physical<int>(token)).IsTrue();
        await Assert.That(Physical<long>(token)).IsTrue();
        await Assert.That(Physical<float>(token)).IsTrue();
        await Assert.That(Physical<double>(token)).IsTrue();
    }

    /// <summary>Rejects a BLANK value outside the integer type.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task EncodeSamples_BlankOutsideType_Throws(CancellationToken token)
    {
        var file = new ArrayBufferWriter<byte>();
        FitsScaling scaling = new(1, 0, long.MaxValue);
        await Assert.That(() => FitsImages.EncodeSamples(new byte[Count], [Side, Side], scaling, file, token)).Throws<ArgumentException>();
        await Assert.That(() => FitsImages.EncodeSamples(new short[Count], [Side, Side], scaling, file, token)).Throws<ArgumentException>();
        await Assert.That(() => FitsImages.EncodeSamples(new int[Count], [Side, Side], scaling, file, token)).Throws<ArgumentException>();
        await Assert.That(() => FitsImages.EncodeSamples(new float[Count], [Side, Side], scaling, file, token)).Throws<ArgumentException>();
    }

    /// <summary>Builds a deterministic sample pattern.</summary>
    /// <typeparam name="T">The sample type.</typeparam>
    /// <returns>The samples.</returns>
    private static T[] Pattern<T>()
        where T : unmanaged, INumber<T>
    {
        var samples = new T[Count];
        for (var index = 0; index < Count; index++)
        {
            samples[index] = T.CreateTruncating((index * Spread) % Period);
        }

        return samples;
    }

    /// <summary>Writes a tiled image and compares the raw read.</summary>
    /// <typeparam name="T">The sample type.</typeparam>
    /// <param name="compression">The codec.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool Tiled<T>(FitsTileCompression compression, CancellationToken token)
        where T : unmanaged, INumber<T>
    {
        var samples = Pattern<T>();
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(samples, [Side, Side], FitsScaling.Identity, compression, file, token);
        var decoded = new T[Count];
        _ = FitsImages.ReadRaw(file.WrittenSpan, decoded, token);
        return decoded.AsSpan().SequenceEqual(samples);
    }

    /// <summary>Writes an untiled image with BLANK where allowed and reads physical values.</summary>
    /// <typeparam name="T">The sample type.</typeparam>
    /// <param name="token">Cancels the work.</param>
    /// <returns>Whether the physical values match the raw ones.</returns>
    private static bool Physical<T>(CancellationToken token)
        where T : unmanaged, INumber<T>
    {
        var samples = Pattern<T>();
        var file = new ArrayBufferWriter<byte>();
        var integer = typeof(T) != typeof(float) && typeof(T) != typeof(double);
        FitsScaling scaling = new(1, 0, integer ? Blank : null);
        FitsImages.EncodeSamples(samples, [Side, Side], scaling, file, token);
        var physical = new double[Count];
        _ = FitsImages.ReadPhysical(file.WrittenSpan, physical, token);
        for (var index = 0; index < Count; index++)
        {
            var expected = double.CreateTruncating(samples[index]);
            if (!double.IsNaN(physical[index]) && Math.Abs(physical[index] - expected) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
