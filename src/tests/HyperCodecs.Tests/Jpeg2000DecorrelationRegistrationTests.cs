// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks CRG handling when array decorrelation changes the component count.</summary>
public sealed class Jpeg2000DecorrelationRegistrationTests
{
    /// <summary>The first registration offset.</summary>
    private const ushort Near = 0x4000;

    /// <summary>The second registration offset.</summary>
    private const ushort Far = 0xC000;

    /// <summary>The collection marker code.</summary>
    private const ushort CollectionMarker = 0xFF75;

    /// <summary>The unsigned eight-bit descriptor.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>The number of coded and reconstructed components.</summary>
    private const int Components = 2;

    /// <summary>Copies a registration shared by every coded component to each reconstructed component.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyComponentRegistrations_SharedOffset_FillsEveryComponent(CancellationToken token)
    {
        var offset = new Jpeg2000ComponentRegistration(Near, Near);
        var destination = new Jpeg2000ComponentRegistration[Components];

        var found = Copy(Build([offset, offset], token), destination, token);

        await Assert.That(found && Array.TrueForAll(destination, entry => entry == offset)).IsTrue();
    }

    /// <summary>Rejects coded components whose offsets differ, which array decorrelation cannot represent.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyComponentRegistrations_DifferentOffsets_Throws(CancellationToken token)
    {
        var source = Build([new(Near, Near), new(Far, Far)], token);
        var destination = new Jpeg2000ComponentRegistration[Components];

        await Assert.That(() => Copy(source, destination, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a destination that overlaps the codestream.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyComponentRegistrations_DestinationOverlapsCodestream_Throws(CancellationToken token)
    {
        var source = Build([new(Near, Near), new(Near, Near)], token);

        await Assert.That(() => CopyOverlapping(source, token)).Throws<ArgumentException>();
    }

    /// <summary>Gets the precision of a channel in a decorrelated stream from the declared depths.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetChannelPrecision_DecorrelatedStream_UsesDeclaredDepth(CancellationToken token)
    {
        var precision = Precision(Build([], token), token);

        await Assert.That(precision).IsEqualTo(new(Jpeg2000SamplePrecision.ByteBits, false));
    }

    /// <summary>Copies the registrations of a stream.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="destination">Receives the offsets.</param>
    /// <param name="token">Cancels the copy.</param>
    /// <returns>Whether the stream declared registrations.</returns>
    private static bool Copy(byte[] source, Jpeg2000ComponentRegistration[] destination, CancellationToken token) =>
        Jpeg2000Decoder.GetFileMetadata(source, token).CopyComponentRegistrations(destination, token);

    /// <summary>Gets the precision of the first channel.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The channel precision.</returns>
    private static Jpeg2000SamplePrecision Precision(byte[] source, CancellationToken token) =>
        Jpeg2000Decoder.GetFileMetadata(source, token).GetChannelPrecision(0);

    /// <summary>Calls the copy with a destination that aliases the source bytes.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels the copy.</param>
    private static void CopyOverlapping(byte[] source, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        var destination = MemoryMarshal.Cast<byte, Jpeg2000ComponentRegistration>(source.AsSpan(0, Components * sizeof(uint)));
        _ = metadata.CopyComponentRegistrations(destination, token);
    }

    /// <summary>Encodes two components and adds identity array decorrelation markers.</summary>
    /// <param name="registrations">The coded component registrations, or none.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Build(Jpeg2000ComponentRegistration[] registrations, CancellationToken token)
    {
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = registrations };
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(new int[Components], new(1, 1), Components, options, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, Components, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, Jpeg2000DecorrelationInput.CollectionPayload([0, 1], [0, 1], 0, 0));
        return Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
    }
}
