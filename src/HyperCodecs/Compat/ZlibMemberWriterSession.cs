// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compat;

/// <summary>Retains the compressor or output adapter between members.</summary>
internal readonly record struct ZlibMemberWriterSession : IDisposable
{
#if NET11_0_OR_GREATER
    /// <summary>Leaves enough space for a zlib header or trailer without splitting it.</summary>
    private const int MinimumOutputBytes = 64;

    /// <summary>The writer receiving every compressed member.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>The reused span-based compressor.</summary>
    private readonly ZLibEncoder _encoder;
#else
    /// <summary>The stream adapter reused by each member's compressor.</summary>
    private readonly ZlibMemberOutputStream _output;
#endif

#if NET11_0_OR_GREATER
    /// <summary>Initializes a new instance of the <see cref="ZlibMemberWriterSession"/> struct.</summary>
    /// <param name="destination">The writer receiving every compressed member.</param>
    /// <param name="encoder">The operation-owned zlib encoder.</param>
    private ZlibMemberWriterSession(IBufferWriter<byte> destination, ZLibEncoder encoder)
    {
        _destination = destination;
        _encoder = encoder;
    }
#else
    /// <summary>Initializes a new instance of the <see cref="ZlibMemberWriterSession"/> struct.</summary>
    /// <param name="output">The operation-owned stream adapter.</param>
    private ZlibMemberWriterSession(ZlibMemberOutputStream output) => _output = output;
#endif

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
#if NET11_0_OR_GREATER
        _encoder.Dispose();
#else
        _output.Dispose();
#endif
    }

    /// <summary>Creates a session for all the members of one operation.</summary>
    /// <param name="destination">The compressed output.</param>
    /// <returns>The operation-owned compressor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ZlibMemberWriterSession Open(IBufferWriter<byte> destination) =>
#if NET11_0_OR_GREATER
        new(destination, new ZLibEncoder((int)CompressionLevel.Fastest));
#else
        new(new ZlibMemberOutputStream(destination));
#endif

    /// <summary>Starts a member after finishing the previous member.</summary>
    internal void Begin()
    {
#if NET11_0_OR_GREATER
        _encoder.Reset();
#else
        _output.Encoder = new(_output, CompressionLevel.Fastest, leaveOpen: true);
#endif
    }

    /// <summary>Writes a block and emits the trailer when the block ends the member.</summary>
    /// <param name="source">The source block.</param>
    /// <param name="final">Whether to end the member.</param>
    /// <param name="cancellationToken">Cancels compression between chunks.</param>
    /// <exception cref="InvalidOperationException">A member is not active or the compressor cannot make progress.</exception>
    internal void Write(ReadOnlySpan<byte> source, bool final, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        while (true)
        {
            var status = _encoder.Compress(source, _destination.GetSpan(MinimumOutputBytes), out var consumed, out var written, final);
            _destination.Advance(written);
            source = source[consumed..];
            if (source.IsEmpty && (status == OperationStatus.Done || (!final && status == OperationStatus.NeedMoreData)))
            {
                return;
            }

            if (status != OperationStatus.DestinationTooSmall || (consumed == 0 && written == 0))
            {
                throw new InvalidOperationException("The zlib encoder did not make progress.");
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
#else
        var encoder = _output.Encoder ?? throw new InvalidOperationException("No zlib member is active.");
        encoder.Write(source);
        if (!final)
        {
            return;
        }

        _output.Encoder = null;
        encoder.Dispose();
#endif
    }
}
