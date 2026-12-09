// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Containers;

namespace HyperCodecs.Video.H263;

/// <summary>Opens an elementary stream of H.263 pictures as one video track.</summary>
internal sealed class H263ElementaryContainer : MediaContainer
{
    /// <summary>The number of fixed bytes available for prefix checks.</summary>
    private const int ProbeBytes = sizeof(uint);

    /// <summary>The stream, released when the container is disposed.</summary>
    private readonly Stream _source;

    /// <summary>The indexed picture packets.</summary>
    private readonly List<H263FilePicture> _pictures;

    /// <summary>The index of the next picture to read.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="H263ElementaryContainer"/> class.</summary>
    /// <param name="source">The seekable file containing the pictures.</param>
    /// <param name="first">The first picture's header.</param>
    /// <param name="pictures">The complete picture index.</param>
    private H263ElementaryContainer(Stream source, in H263PictureHeader first, List<H263FilePicture> pictures)
    {
        _source = source;
        _pictures = pictures;
        Tracks =
        [
            new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, first.Format.Width, first.Format.Height, default) { SampleAspectRatio = first.Options.Source.SampleAspectRatio },
        ];
        var last = pictures[^1];
        Duration = ContainerDuration.FromSeconds((last.Clock + last.Duration) / H263ExtendedOptions.ClockRate);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<MediaTrack> Tracks { get; }

    /// <inheritdoc/>
    public override TimeSpan Duration { get; }

    /// <inheritdoc/>
    public override bool ReadPacket(MediaPacket packet) => ReadPacket(packet, CancellationToken.None);

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        var target = position.TotalSeconds;
        var first = 0;
        var end = _pictures.Count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_pictures[middle].Clock / H263ExtendedOptions.ClockRate <= target)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        _next = _pictures[Math.Max(first - 1, 0)].KeyPictureIndex;
        return true;
    }

    /// <summary>Tries to index an H.263 elementary stream beginning with an intra picture.</summary>
    /// <param name="source">The seekable input positioned at a recognized start code.</param>
    /// <returns>The container or null if the stream is not supported.</returns>
    internal static H263ElementaryContainer? TryOpen(Stream source)
    {
        var start = source.Position;
        var window = new FileWindow(source);
        try
        {
            var first = ReadHeader(window, start, default);
            return first.IsPredictive ? null : ReadIndex(source, window, start, first, CancellationToken.None);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }
        finally
        {
            window.Release();
            source.Position = start;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _source.Dispose();
        }
    }

    /// <summary>Indexes picture boundaries and unwraps temporal references without reading their coefficients.</summary>
    /// <param name="source">The stream to own on success.</param>
    /// <param name="window">The buffered view of the stream.</param>
    /// <param name="offset">The start of the first picture.</param>
    /// <param name="first">The header of the first picture.</param>
    /// <param name="cancellationToken">Cancels between scans of the input.</param>
    /// <returns>The indexed elementary video.</returns>
    /// <exception cref="InvalidDataException">A picture header or coded size is inconsistent with the stream.</exception>
    private static H263ElementaryContainer ReadIndex(Stream source, FileWindow window, long offset, in H263PictureHeader first, CancellationToken cancellationToken)
    {
        List<H263FilePicture> pictures = [];
        var previous = first;
        var clock = 0L;
        var keyPictureIndex = 0;
        var next = FindPicture(window, offset + ProbeBytes, cancellationToken);
        while (next < window.Length)
        {
            var header = ReadHeader(window, next, previous.ExtendedOptions);
            if (header.IsPredictive && header.Format != previous.Format && !header.CanResampleReference)
            {
                throw new InvalidDataException("A predicted H.263 picture needs an extended header to change size.");
            }

            var duration = PictureDuration(previous, header);
            keyPictureIndex = AddPicture(pictures, previous, offset, next, clock, duration, keyPictureIndex);
            clock += duration;
            previous = header;
            offset = next;
            next = FindPicture(window, offset + ProbeBytes, cancellationToken);
        }

        _ = AddPicture(pictures, previous, offset, window.Length, clock, previous.ExtendedOptions.ClockTicks, keyPictureIndex);
        return new(source, first, pictures);
    }

    /// <summary>Uses the preceding clock frequency for the next temporal reference, even at a frequency change.</summary>
    /// <param name="previous">The picture whose duration is being calculated.</param>
    /// <param name="next">The following picture.</param>
    /// <returns>The duration in common time-base ticks.</returns>
    private static int PictureDuration(in H263PictureHeader previous, in H263PictureHeader next)
    {
        const int CustomClockMask = 0x3FF;
        var mask = previous.ExtendedOptions.CustomClockTicks != 0 && next.ExtendedOptions.CustomClockTicks != 0 ? CustomClockMask : byte.MaxValue;
        var count = (next.TemporalReference - previous.TemporalReference) & mask;
        return previous.ExtendedOptions.ClockTicks * (count == 0 ? mask + 1 : count);
    }

    /// <summary>Adds a completed picture extent and records its key status.</summary>
    /// <param name="pictures">The index of all coded pictures.</param>
    /// <param name="header">The completed picture header.</param>
    /// <param name="offset">The start of the coded picture.</param>
    /// <param name="end">The exclusive end of the coded picture.</param>
    /// <param name="clock">The picture time in common time-base ticks.</param>
    /// <param name="duration">The duration in common time-base ticks.</param>
    /// <param name="keyPictureIndex">The preceding intra picture index.</param>
    /// <returns>The intra picture index to use for this picture and subsequent predicted pictures.</returns>
    /// <exception cref="InvalidDataException">The coded picture cannot fit in a packet.</exception>
    private static int AddPicture(List<H263FilePicture> pictures, in H263PictureHeader header, long offset, long end, long clock, int duration, int keyPictureIndex)
    {
        var length = end - offset;
        if (length > Array.MaxLength)
        {
            throw new InvalidDataException("An H.263 picture is too large for one packet.");
        }

        keyPictureIndex = header.IsPredictive ? keyPictureIndex : pictures.Count;
        pictures.Add(new(offset, (int)length, clock, duration, keyPictureIndex));
        return keyPictureIndex;
    }

    /// <summary>Reads the picture header fields needed to build the index.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="offset">The first byte of the picture start code.</param>
    /// <param name="previous">The options inherited from the preceding picture.</param>
    /// <returns>The picture header.</returns>
    private static H263PictureHeader ReadHeader(FileWindow window, long offset, in H263ExtendedOptions previous)
    {
        var bits = new MostSignificantBitReader(window.Get(offset, H263ExtendedHeader.MaximumHeaderBytes));
        return H263PictureHeader.ReadFixed(ref bits, previous);
    }

    /// <summary>Finds the next byte-aligned picture code without interpreting group start codes as pictures.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="offset">The first possible start position.</param>
    /// <param name="cancellationToken">Cancels between buffered windows.</param>
    /// <returns>The picture offset, or the end of the stream.</returns>
    private static long FindPicture(FileWindow window, long offset, CancellationToken cancellationToken)
    {
        while (offset < window.Length - (ProbeBytes - 1))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = window.Get(offset, ProbeBytes);
            if (data.Length < ProbeBytes)
            {
                break;
            }

            var index = FindInWindow(data);
            if (index >= 0)
            {
                return offset + index;
            }

            offset += data.Length - (ProbeBytes - 1);
        }

        return window.Length;
    }

    /// <summary>Uses the common zero prefix to skip payload bytes in the current window.</summary>
    /// <param name="data">The input bytes, including any trailing partial start code.</param>
    /// <returns>The index of a complete picture marker, or minus one.</returns>
    private static int FindInWindow(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> prefix = [0, 0];
        var start = 0;
        var last = data.Length - ProbeBytes;
        while (start <= last)
        {
            var next = data[start..].IndexOf(prefix);
            if (next < 0 || next > last - start)
            {
                break;
            }

            start += next;
            if (H263PictureHeader.HasStartPrefix(BinaryPrimitives.ReadUInt32BigEndian(data[start..])))
            {
                return start;
            }

            start++;
        }

        return -1;
    }

    /// <summary>Reads one indexed picture, advancing only when the full packet is available.</summary>
    /// <param name="packet">Receives the coded data and presentation time.</param>
    /// <param name="cancellationToken">Cancels before reading more packet data.</param>
    /// <returns>Whether a complete picture was read.</returns>
    private bool ReadPacket(MediaPacket packet, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        cancellationToken.ThrowIfCancellationRequested();
        if (_next >= _pictures.Count)
        {
            return false;
        }

        var picture = _pictures[_next];
        _source.Position = picture.Offset;
        var output = packet.Begin(
            0,
            picture.Length,
            picture.Clock / H263ExtendedOptions.ClockRate,
            picture.Duration / H263ExtendedOptions.ClockRate,
            _next == picture.KeyPictureIndex);
        while (!output.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = _source.Read(output);
            if (read == 0)
            {
                packet.Clear();
                return false;
            }

            output = output[read..];
        }

        _next++;
        return true;
    }
}
