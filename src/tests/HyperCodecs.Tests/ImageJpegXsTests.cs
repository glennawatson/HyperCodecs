// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XS images against an independent encoder and decoder.</summary>
public sealed class ImageJpegXsTests
{
    /// <summary>The independently encoded reversible RGB image.</summary>
    private const string LosslessFile = "image-jpeg-xs-rgb-lossless.jxs";

    /// <summary>The independently encoded uniform-quantized image.</summary>
    private const string LossyFile = "image-jpeg-xs-rgb-lossy.jxs";

    /// <summary>The encoded width.</summary>
    private const int Width = 63;

    /// <summary>The encoded height.</summary>
    private const int Height = 25;

    /// <summary>The number of deterministic test mutations per image.</summary>
    private const int MutationCount = 96;

    /// <summary>The starting state of the deterministic byte mutator.</summary>
    private const uint MutationSeed = 0x9E3779B9;

    /// <summary>The byte containing the lossless fixture's reversible colour transform identifier.</summary>
    private const int TransformOffset = 33;

    /// <summary>Matches packed pixels from the SVT-JPEG-XS 0.11 reference decode.</summary>
    /// <param name="name">The encoded image.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(LosslessFile)]
    [Arguments(LossyFile)]
    public async Task Decode_ReferenceCodestream_MatchesRedGreenBlueAlphaChecksum(string name, CancellationToken cancellationToken)
    {
        var path = GetPath(name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var hash = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hash.Trim());
    }

    /// <summary>Rejects a codestream without the complete end marker.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TruncatedEndMarker_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(GetPath(LosslessFile), cancellationToken);
        var output = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source.AsMemory(0, source.Length - 1), output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads the dimensions without treating unsignalled colour components as RGB.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_UnknownComponentColourSpace_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(GetPath(LosslessFile), cancellationToken);
        source[TransformOffset] = 0;
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes bounded byte mutations or rejects them with the documented exceptions.</summary>
    /// <param name="name">The encoded image.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(LosslessFile)]
    [Arguments(LossyFile)]
    public async Task Decode_DeterministicMutations_ContainFailures(string name, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(GetPath(name), cancellationToken);
        var output = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        var state = MutationSeed;
        for (var attempt = 0; attempt < MutationCount; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state = NextState(state);
            var position = sizeof(ushort) + (int)(state % (uint)(source.Length - sizeof(ushort)));
            var saved = source[position];
            source[position] ^= (byte)(1 + (NextState(state) % byte.MaxValue));
            var decoded = TryDecode(source, output, cancellationToken);
            source[position] = saved;
            if (decoded is { } size)
            {
                await Assert.That(size.RedGreenBlueAlphaByteCount).IsLessThanOrEqualTo(output.Length);
            }
        }
    }

    /// <summary>Returns decoded dimensions or null when a mutation is rejected.</summary>
    /// <param name="source">The mutated codestream.</param>
    /// <param name="output">The bounded output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions, if accepted.</returns>
    private static ImageSize? TryDecode(byte[] source, byte[] output, CancellationToken cancellationToken)
    {
        try
        {
            var size = ImageDecoders.GetSize(source, cancellationToken);
            return size.RedGreenBlueAlphaByteCount > output.Length ? null : ImageDecoders.Decode(source, output, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Advances the deterministic byte selection state.</summary>
    /// <param name="state">The current state.</param>
    /// <returns>The next state.</returns>
    private static uint NextState(uint state)
    {
        const int FirstShift = 13;
        const int SecondShift = 17;
        const int ThirdShift = 5;
        state ^= state << FirstShift;
        state ^= state >> SecondShift;
        return state ^ (state << ThirdShift);
    }

    /// <summary>Finds a fixture alongside the test assembly.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The fixture path.</returns>
    private static string GetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
