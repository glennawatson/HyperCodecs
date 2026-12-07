// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Platform;

/// <summary>Reports that the cross-platform build does not link a native image codec.</summary>
internal static class SystemImageCodecs
{
    /// <summary>The reason no native image codec can run from a plain target.</summary>
    private const string Unavailable = "This HyperCodecs.Platform build does not contain a system image codec.";

    /// <inheritdoc cref="Images.PlatformImageCodecs.TryGetSize"/>
    internal static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        _ = source;
        cancellationToken.ThrowIfCancellationRequested();
        size = default;
        reason = Unavailable;
        return false;
    }

    /// <inheritdoc cref="Images.PlatformImageCodecs.TryDecode"/>
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        _ = destination;
        return TryGetSize(source, out size, out reason, cancellationToken);
    }

    /// <inheritdoc cref="Images.PlatformImageCodecs.TryEncode"/>
    internal static bool TryEncode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        _ = format;
        _ = pixels;
        _ = size;
        _ = destination;
        cancellationToken.ThrowIfCancellationRequested();
        reason = Unavailable;
        return false;
    }
}
