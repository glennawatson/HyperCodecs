// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks the Image I/O codecs.</summary>
public sealed class MacImageCodecsTests
{
    /// <summary>The width and height of the test picture.</summary>
    private const int Side = 4;

    /// <summary>The most bytes of a random file.</summary>
    private const int LongestRandomFile = 256;

    /// <summary>A picture written by Image I/O reads back with the same size and pixels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Png_RoundTrips()
    {
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        Array.Fill(pixels, byte.MaxValue);
        var writer = new ArrayBufferWriter<byte>();
        var back = new byte[pixels.Length];

        await Assert.That(PlatformImageCodecs.TryEncode(ImageFileFormat.Png, pixels, size, writer, out _, CancellationToken.None)).IsTrue();
        await Assert.That(PlatformImageCodecs.TryGetSize(writer.WrittenSpan, out var read, out _, CancellationToken.None)).IsTrue();
        await Assert.That(read).IsEqualTo(size);
        await Assert.That(PlatformImageCodecs.TryDecode(writer.WrittenSpan, back, out _, out _, CancellationToken.None)).IsTrue();
        await Assert.That(back.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Wrong arguments are refused before the system is asked.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WrongArguments_Throw()
    {
        var buffer = new byte[Side];

        await Assert.That(() => PlatformImageCodecs.TryDecode(buffer, buffer, out _, out _, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => PlatformImageCodecs.TryEncode(ImageFileFormat.Png, buffer, new(Side, Side), new ArrayBufferWriter<byte>(), out _, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PlatformImageCodecs.TryEncode(ImageFileFormat.Png, buffer, new(1, 1), null!, out _, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => PlatformImageCodecs.TryGetSize([], out _, out _, new(canceled: true))).Throws<OperationCanceledException>();
    }

    /// <summary>Random bytes are either read or refused with a reason.</summary>
    [Test]
    public void TryGetSize_RandomBytes_GivesASizeOrAReason() =>
        Gen.Byte.Array[0, LongestRandomFile]
            .Sample(static file => PlatformImageCodecs.TryGetSize(file, out _, out var reason, CancellationToken.None) || reason is not null);
}
