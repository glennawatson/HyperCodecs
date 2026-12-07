// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The PNG layout shared by every frame.</summary>
/// <param name="Header">The validated canvas dimensions and sample format.</param>
/// <param name="Data">The default IDAT image and its shared palette and transparency.</param>
/// <param name="Start">The chunk boundary immediately after IHDR.</param>
internal readonly record struct PngAnimationInput(PngHeader Header, PngData Data, int Start)
{
    /// <summary>Validates PNG framing and CRCs before any frame traversal.</summary>
    /// <param name="source">The input image.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The canvas layout and shared pixel data.</returns>
    /// <exception cref="InvalidDataException">The input is not a valid PNG datastream.</exception>
    internal static PngAnimationInput Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!PngImage.Matches(source))
        {
            throw new InvalidDataException("Invalid PNG signature.");
        }

        var start = PngImage.SignatureLength;
        var header = PngImage.ReadHeader(source, ref start, cancellationToken);
        var data = PngData.Read(source, start, header, cancellationToken);
        if (data.CompressedLength == 0)
        {
            throw new InvalidDataException("The PNG default image has no compressed data.");
        }

        return new(header, data, start);
    }
}
