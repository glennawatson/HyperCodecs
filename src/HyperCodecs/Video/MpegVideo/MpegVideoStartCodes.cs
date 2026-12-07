// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Enumerates bounded MPEG video units separated by a start-code prefix.</summary>
/// <param name="source">The video access unit.</param>
internal ref struct MpegVideoStartCodes(ReadOnlySpan<byte> source)
{
    /// <summary>The picture header start code.</summary>
    internal const byte Picture = 0;

    /// <summary>The first slice start code.</summary>
    internal const byte FirstSlice = 1;

    /// <summary>The largest slice start code.</summary>
    internal const byte LastSlice = 0xAF;

    /// <summary>The sequence header start code.</summary>
    internal const byte Sequence = 0xB3;

    /// <summary>The extension start code.</summary>
    internal const byte Extension = 0xB5;

    /// <summary>The group of pictures start code.</summary>
    internal const byte Group = 0xB8;

    /// <summary>The bytes not yet scanned.</summary>
    private ReadOnlySpan<byte> _remaining = source;

    /// <summary>Gets the type of the current unit.</summary>
    internal byte Marker { readonly get; private set; }

    /// <summary>Gets the current unit's bytes after its start code.</summary>
    internal ReadOnlySpan<byte> Payload { readonly get; private set; }

    /// <summary>Finds the next bounded unit in sequence order.</summary>
    /// <param name="cancellationToken">Cancels before scanning the next unit.</param>
    /// <returns>Whether an entire start code was present.</returns>
    /// <exception cref="InvalidDataException">The packet ends between a start prefix and its marker byte.</exception>
    internal bool MoveNext(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> prefix = [0, 0, 1];
        var position = _remaining.IndexOf(prefix);
        if (position < 0)
        {
            return false;
        }

        var marker = position + prefix.Length;
        if (marker == _remaining.Length)
        {
            throw new InvalidDataException("The MPEG picture ends inside a start code.");
        }

        Marker = _remaining[marker];
        var data = _remaining[(marker + 1)..];
        var next = data.IndexOf(prefix);
        Payload = next < 0 ? data : data[..next];
        _remaining = next < 0 ? [] : data[next..];
        return true;
    }
}
