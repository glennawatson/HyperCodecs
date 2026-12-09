// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks WebP decoding against frames decoded by libwebp.</summary>
public sealed class WebpReferenceTests
{
    /// <summary>The prefix of animated file names.</summary>
    private const string AnimationPrefix = "an-";

    /// <summary>Gets the names of the still images.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> StillNames() => WebpReferenceFiles.Names().Where(static name => !name.StartsWith(AnimationPrefix, StringComparison.Ordinal));

    /// <summary>Gets the names of the animations.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> AnimationNames() => WebpReferenceFiles.Names().Where(static name => name.StartsWith(AnimationPrefix, StringComparison.Ordinal));

    /// <summary>Decodes a still image and compares it with libwebp's pixels.</summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(StillNames))]
    public async Task Decode_StillImage_MatchesLibwebp(string name, CancellationToken cancellationToken)
    {
        var file = WebpReferenceFiles.Get(name);
        var bytes = file.Bytes;
        var size = ImageDecoders.GetSize(bytes, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(bytes, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(size).IsEqualTo(new(file.Width, file.Height));
        await Assert.That(Hash(file, pixels)).IsEqualTo(file.FrameHashes[0]);
    }

    /// <summary>Decodes every frame of an animation and compares it with libwebp's coalesced frames.</summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(AnimationNames))]
    public async Task Decode_AnimationFrames_MatchLibwebp(string name, CancellationToken cancellationToken)
    {
        var file = WebpReferenceFiles.Get(name);
        var bytes = file.Bytes;
        await Assert.That(ImageFrames.GetCount(bytes, cancellationToken)).IsEqualTo(file.FrameHashes.Length);
        var pixels = new byte[file.Width * file.Height * ImageSize.PixelBytes];
        for (var frame = 0; frame < file.FrameHashes.Length; frame++)
        {
            _ = ImageFrames.Decode(bytes, frame, pixels, cancellationToken);
            await Assert.That(Hash(file, pixels)).IsEqualTo(file.FrameHashes[frame]);
        }
    }

    /// <summary>Hashes the pixels, or only their alpha plane for lossy files.</summary>
    /// <param name="file">The reference file.</param>
    /// <param name="pixels">The decoded RGBA pixels.</param>
    /// <returns>The upper-case hexadecimal hash.</returns>
    private static string Hash(WebpReferenceFile file, byte[] pixels)
    {
        if (!file.Lossy)
        {
            // The colour of a fully transparent pixel is not visible, and decoders differ in what they keep.
            var visible = pixels.ToArray();
            for (var index = 0; index < visible.Length; index += ImageSize.PixelBytes)
            {
                if (visible[index + ImageSize.PixelBytes - 1] == 0)
                {
                    visible.AsSpan(index, ImageSize.PixelBytes - 1).Clear();
                }
            }

            return Convert.ToHexString(SHA256.HashData(visible));
        }

        var alpha = new byte[pixels.Length / ImageSize.PixelBytes];
        for (var index = 0; index < alpha.Length; index++)
        {
            alpha[index] = pixels[(index * ImageSize.PixelBytes) + ImageSize.PixelBytes - 1];
        }

        return Convert.ToHexString(SHA256.HashData(alpha));
    }
}
