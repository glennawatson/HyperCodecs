// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if NET11_0_OR_GREATER
using System.Buffers;
#endif
using System.IO.Compression;
using HyperCodecs.Compression;

namespace HyperCodecs.Compat;

/// <summary>Owns one inflater for successive independent members of a single image operation.</summary>
internal readonly record struct BoundedZlibSession : IDisposable
{
    /// <summary>Whether to decode members using only caller storage and the managed inflater.</summary>
    private readonly bool _managed;

#if NET11_0_OR_GREATER
    /// <summary>The resettable .NET 11 inflater.</summary>
    private readonly ZLibDecoder? _inflater;
#endif

    /// <summary>Initializes a new instance of the <see cref="BoundedZlibSession"/> struct.</summary>
    /// <param name="enabled">Whether the image contains zlib members.</param>
    internal BoundedZlibSession(bool enabled)
        : this(enabled, false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="BoundedZlibSession"/> struct.</summary>
    /// <param name="enabled">Whether the image contains zlib members.</param>
    /// <param name="managed">Whether to use the allocation-free managed inflater.</param>
    internal BoundedZlibSession(bool enabled, bool managed)
    {
        _managed = enabled && managed;
#if NET11_0_OR_GREATER
        _inflater = enabled && !_managed ? new() : null;
#endif
    }

    /// <summary>Releases the framework inflater, if present.</summary>
#if NET11_0_OR_GREATER
    public void Dispose() => _inflater?.Dispose();
#else
    public void Dispose()
    {
        // The .NET 10 compatibility path disposes each decoder as it finishes.
    }
#endif

    /// <summary>Decodes one member using the session or the .NET 10 compatibility path.</summary>
    /// <param name="session">The image operation's inflater storage.</param>
    /// <param name="source">The encoded member.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    internal static void Decode(BoundedZlibSession session, ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (session._managed)
        {
            Zlib.Decode(source, destination, cancellationToken);
            return;
        }

#if NET11_0_OR_GREATER
        if (session.TryDecode(source, destination, cancellationToken))
        {
            return;
        }
#endif
        BoundedZlib.Decode(source, destination, cancellationToken);
    }

    /// <summary>Decodes one member with the framework on both targets.</summary>
    /// <param name="session">The image operation's inflater storage.</param>
    /// <param name="source">The encoded member.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    internal static void DecodeFramework(BoundedZlibSession session, ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
#if NET11_0_OR_GREATER
        Decode(session, source.Span, destination, cancellationToken);
#else
        _ = session;
        BoundedZlib.DecodeFramework(source, destination, cancellationToken);
#endif
    }

#if NET11_0_OR_GREATER
    /// <summary>Resets and uses the image's inflater when available.</summary>
    /// <param name="source">One encoded member.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>True when the session decoded the member.</returns>
    private bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (_inflater is not { } inflater)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        inflater.Reset();
        BoundedZlib.DecodeMember(inflater, source, destination);
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }
#endif
}
