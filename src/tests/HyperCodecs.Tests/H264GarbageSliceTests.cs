// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that slice data that is not a valid stream is refused with the check that fits the first thing wrong with it, in both engines and both entropy coders.</summary>
public sealed class H264GarbageSliceTests
{
    /// <summary>Checks that the slice data is refused with the message of the check it trips first.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="sliceType">The slice type: 0 for P, 1 for B, 2 for I and 4 for SI.</param>
    /// <param name="arithmeticCoding">Whether the slice data is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <param name="message">The message of the exception.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 1, true, 5633, "An H.264 coefficient level is too large.")]
    [Arguments(true, 2, true, 5641, "An H.264 quantiser change is not valid.")]
    [Arguments(true, 0, true, 355, "An H.264 slice is cut short.")]
    [Arguments(true, 4, true, 0, "An H.264 slice is cut short.")]
    public async Task Decode_Garbage_IsRefusedByTheCheckItTrips(bool interlaced, int sliceType, bool arithmeticCoding, int seed, string message)
    {
        var exception = await Assert.That(() => Decode(new(interlaced, false, true, false, 0), sliceType, arithmeticCoding, seed)).Throws<InvalidDataException>();
        await Assert.That(exception?.Message).IsEqualTo(message);
    }

    /// <summary>Decodes reference pictures and then a slice of garbage.</summary>
    /// <param name="shape">The kind of stream.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="arithmeticCoding">Whether the slice data is arithmetic coded.</param>
    /// <param name="seed">The seed of the garbage.</param>
    /// <param name="data">The slice data to decode instead of garbage, or <see langword="null"/>.</param>
    internal static void Decode(H264GarbageShape shape, int sliceType, bool arithmeticCoding, int seed, byte[]? data = null)
    {
        using var decoder = new H264GarbageSliceDecoder(shape, sliceType, arithmeticCoding);
        decoder.Decode(seed, data);
    }
}
