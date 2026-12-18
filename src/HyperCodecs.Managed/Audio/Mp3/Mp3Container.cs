// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Containers;

namespace HyperCodecs.Mp3;

/// <summary>
/// A native MP3 file: an optional ID3 tag, then frames that each carry their own header. The first frame may be a Xing or Info tag with
/// the frame count and the encoder's delay, which the container reads and does not hand on as sound. Sync is trusted only when two
/// more frames follow it in the same stream, so junk and tags in the middle of the file are stepped over.
/// </summary>
[DebuggerDisplay("Mp3Container: {_first.SampleRate} Hz, {Duration}")]
internal sealed class Mp3Container : MediaContainer
{
    /// <summary>The bytes of an ID3v2 header.</summary>
    private const int Id3HeaderLength = 10;

    /// <summary>The bytes of the "ID3" marker.</summary>
    private const int Id3MarkerLength = 3;

    /// <summary>The index of the flags byte in an ID3v2 header.</summary>
    private const int Id3FlagsIndex = 5;

    /// <summary>The flag in an ID3v2 header that says a footer follows the tag.</summary>
    private const int Id3FooterFlag = 0x10;

    /// <summary>The bits that carry a number in each byte of an ID3 size.</summary>
    private const int SynchsafeBits = 7;

    /// <summary>The mask of the bits that carry a number in a byte of an ID3 size.</summary>
    private const int SynchsafeMask = 0x7F;

    /// <summary>The most bytes the search for the first frame goes through.</summary>
    private const int SearchLimit = 1 << 20;

    /// <summary>The frames that must follow a header, in the same stream, for it to count as sync.</summary>
    private const int ConfirmingFrames = 2;

    /// <summary>The frames to start decoding before a place the container seeks to, so the bit reservoir has what it needs.</summary>
    private const int PreRoll = 4;

    /// <summary>The bytes looked through for the end of the first free format frame, which is longer than any frame of a fixed bit rate.</summary>
    private const int FreeFormatSearchLength = 8_192;

    /// <summary>The value that asks for the length of a free format frame to be worked out from the file.</summary>
    private const int UnknownLength = -1;

    /// <summary>The first sync byte.</summary>
    private const byte SyncFirst = 0xFF;

    /// <summary>The file.</summary>
    private readonly FileWindow _window;

    /// <summary>The header of the first sound frame, which names the stream.</summary>
    private readonly Mp3FrameHeader _first;

    /// <summary>Where the first sound frame starts.</summary>
    private readonly long _audioStart;

    /// <summary>The bytes in a frame of a free format stream that is not padded, or 0 when the bit rate is not free.</summary>
    private readonly int _unpaddedLength;

    /// <summary>The offset of every frame, built when a seek or the duration needs it.</summary>
    private List<long>? _index;

    /// <summary>The file offset of the next frame.</summary>
    private long _position;

    /// <summary>The number of frames read since the start of the sound.</summary>
    private int _frameNumber;

    /// <summary>Initializes a new instance of the <see cref="Mp3Container"/> class.</summary>
    /// <param name="window">The file, which the container owns.</param>
    /// <param name="first">The header of the first sound frame.</param>
    /// <param name="audioStart">Where the first sound frame starts.</param>
    /// <param name="tag">The tag in front of the sound.</param>
    /// <param name="unpaddedLength">The bytes in a frame of a free format stream that is not padded, or 0 when the bit rate is not free.</param>
    private Mp3Container(FileWindow window, in Mp3FrameHeader first, long audioStart, in Mp3StreamTag tag, int unpaddedLength)
    {
        _window = window;
        _first = first;
        _audioStart = audioStart;
        _position = audioStart;
        _unpaddedLength = unpaddedLength;
        var codec = first.Layer == Mp3FrameHeader.Layer3 ? MediaCodec.Mp3 : MediaCodec.Mp2;
        Tracks = [new(0, MediaTrackKind.Audio, codec, first.SampleRate, first.Channels, 0, 0, 0, tag.ToConfiguration())];
        var frames = tag.Frames > 0 ? tag.Frames : EnsureIndex().Count;
        var samples = Math.Max(0L, ((long)frames * first.SamplesPerFrame) - tag.EncoderDelay - tag.EncoderPadding);
        Duration = TimeSpan.FromSeconds((double)samples / first.SampleRate);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<MediaTrack> Tracks { get; }

    /// <inheritdoc/>
    public override TimeSpan Duration { get; }

    /// <inheritdoc/>
    public override bool ReadPacket(MediaPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var offset = _position;
        if (!TryHeaderAt(_window, offset, _unpaddedLength, out var header) || !header.IsSameStream(_first))
        {
            offset = FindFrame(_window, offset + 1, SearchLimit, _unpaddedLength);
            if (offset < 0 || !TryHeaderAt(_window, offset, _unpaddedLength, out header))
            {
                return false;
            }
        }

        var frame = _window.Get(offset, header.FrameLength);
        if (frame.Length < header.FrameLength)
        {
            return false;
        }

        var seconds = (double)_frameNumber * _first.SamplesPerFrame / _first.SampleRate;
        frame[..header.FrameLength].CopyTo(packet.Begin(0, header.FrameLength, seconds, (double)header.SamplesPerFrame / header.SampleRate, true));
        _position = offset + header.FrameLength;
        _frameNumber++;
        return true;
    }

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        var index = EnsureIndex();
        var target = (int)Math.Clamp(position.TotalSeconds * _first.SampleRate / _first.SamplesPerFrame, 0, Math.Max(0, index.Count - 1));
        _frameNumber = Math.Max(0, target - PreRoll);
        _position = index.Count == 0 ? _audioStart : index[_frameNumber];
        return true;
    }

    /// <summary>Opens a stream as an MPEG audio file of layer 1, 2 or 3.</summary>
    /// <param name="stream">The file; it is left where it was when it is not an MPEG audio file.</param>
    /// <returns>The container, which owns the stream, or <see langword="null"/> when the stream is not an MPEG audio file.</returns>
    internal static Mp3Container? TryOpen(Stream stream)
    {
        var start = stream.Position;
        var window = new FileWindow(stream);
        var offset = FindFirstFrame(window, SkipTags(window, start), out var unpaddedLength);
        if (offset < 0 || !TryHeaderAt(window, offset, unpaddedLength, out var header))
        {
            window.Release();
            stream.Position = start;
            return null;
        }

        var tag = default(Mp3StreamTag);
        var audioStart = offset;
        if (TryReadTag(window, offset, header, out tag))
        {
            audioStart = offset + header.FrameLength;
            if (!TryHeaderAt(window, audioStart, unpaddedLength, out var after))
            {
                window.Release();
                stream.Position = start;
                return null;
            }

            header = after;
        }

        return new(window, header, audioStart, tag, unpaddedLength);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The window does not own the stream; the container does, through it. The window gives its buffer back to the pool.
        if (disposing)
        {
            _window.Release();
        }
    }

    /// <summary>Moves past the ID3v2 tags at the start of the file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">Where to look.</param>
    /// <returns>The offset after the tags.</returns>
    private static long SkipTags(FileWindow window, long start)
    {
        var offset = start;
        while (true)
        {
            var header = window.Get(offset, Id3HeaderLength);
            if (header.Length < Id3HeaderLength || !header[..Id3MarkerLength].SequenceEqual("ID3"u8))
            {
                return offset;
            }

            var size = 0;
            for (var index = Id3HeaderLength - Mp3FrameHeader.Length; index < Id3HeaderLength; index++)
            {
                size = (size << SynchsafeBits) | (header[index] & SynchsafeMask);
            }

            var footer = (header[Id3FlagsIndex] & Id3FooterFlag) != 0 ? Id3HeaderLength : 0;
            offset += Id3HeaderLength + size + footer;
        }
    }

    /// <summary>Reads the header at an offset.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The file offset.</param>
    /// <param name="unpaddedLength">The bytes in a frame of a free format stream that is not padded, or 0 when the bit rate is not free.</param>
    /// <param name="header">Receives the header.</param>
    /// <returns>Whether a header is there.</returns>
    private static bool TryHeaderAt(FileWindow window, long offset, int unpaddedLength, out Mp3FrameHeader header)
    {
        var bytes = window.Get(offset, Mp3FrameHeader.Length);
        header = default;
        if (bytes.Length < Mp3FrameHeader.Length)
        {
            return false;
        }

        if (unpaddedLength == 0)
        {
            return Mp3FrameHeader.TryParse(bytes, out header);
        }

        var isFree = Mp3FrameHeader.TryParseFreeFormat(bytes, out header) && header.IsFreeFormat;
        if (isFree)
        {
            header = Mp3FreeFormat.WithLength(header, unpaddedLength);
        }

        return isFree;
    }

    /// <summary>Finds the first frame of the sound, which is a free format frame when no frame has a bit rate in its header.</summary>
    /// <param name="window">The file.</param>
    /// <param name="from">Where to start looking.</param>
    /// <param name="unpaddedLength">Receives the bytes in a free format frame that is not padded, or 0 when the frame found is not free format.</param>
    /// <returns>The offset of the frame, or -1.</returns>
    private static long FindFirstFrame(FileWindow window, long from, out int unpaddedLength)
    {
        unpaddedLength = 0;
        var offset = FindFrame(window, from, SearchLimit, 0);
        if (offset >= 0)
        {
            return offset;
        }

        offset = FindFrame(window, from, SearchLimit, UnknownLength);
        unpaddedLength = offset < 0 ? 0 : FreeFormatLengthAt(window, offset);
        return offset;
    }

    /// <summary>Works out the frame length of a free format frame that may start at an offset.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The bytes in a frame that is not padded, or 0 when no free format frame of layer 1 or 2 starts there.</returns>
    private static int FreeFormatLengthAt(FileWindow window, long offset)
    {
        var bytes = window.Get(offset, FreeFormatSearchLength);
        var isFree = Mp3FrameHeader.TryParseFreeFormat(bytes, out var header) && header.IsFreeFormat && header.Layer != Mp3FrameHeader.Layer3;
        return isFree ? Math.Max(0, Mp3FreeFormat.FindUnpaddedLength(bytes, header)) : 0;
    }

    /// <summary>Reads the Xing or Info tag a layer 3 file starts with.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the first frame.</param>
    /// <param name="header">The header of the first frame.</param>
    /// <param name="tag">Receives the tag.</param>
    /// <returns>Whether the first frame is a tag rather than sound.</returns>
    private static bool TryReadTag(FileWindow window, long offset, in Mp3FrameHeader header, out Mp3StreamTag tag)
    {
        tag = default;
        if (header.Layer != Mp3FrameHeader.Layer3)
        {
            return false;
        }

        var frame = window.Get(offset, header.FrameLength);
        return frame.Length >= header.FrameLength && Mp3StreamTag.TryParse(frame[..header.FrameLength], header, out tag);
    }

    /// <summary>Finds the next frame that is followed by two more in the same stream.</summary>
    /// <param name="window">The file.</param>
    /// <param name="from">Where to start looking.</param>
    /// <param name="limit">How many bytes to look through.</param>
    /// <param name="unpaddedLength">The bytes in a frame of a free format stream that is not padded, or 0 when the bit rate is not free.</param>
    /// <returns>The offset of the frame, or -1.</returns>
    private static long FindFrame(FileWindow window, long from, int limit, int unpaddedLength)
    {
        var end = Math.Min(window.Length, from + limit);
        var offset = from;
        while (offset < end)
        {
            var bytes = window.Get(offset, Mp3FrameHeader.Length);
            if (bytes.Length < Mp3FrameHeader.Length)
            {
                return -1;
            }

            var at = bytes.IndexOf(SyncFirst);
            if (at < 0)
            {
                offset += bytes.Length;
                continue;
            }

            offset += at;
            if (IsConfirmed(window, offset, unpaddedLength))
            {
                return offset;
            }

            offset++;
        }

        return -1;
    }

    /// <summary>Tells whether a header is followed by more frames of the same stream, or by the end of the file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the header.</param>
    /// <param name="unpaddedLength">The unpadded bytes of a free format frame, 0 when the bit rate is not free, or <see cref="UnknownLength"/> to work the length out.</param>
    /// <returns>Whether the frame is real.</returns>
    private static bool IsConfirmed(FileWindow window, long offset, int unpaddedLength)
    {
        var length = unpaddedLength == UnknownLength ? FreeFormatLengthAt(window, offset) : unpaddedLength;
        if ((unpaddedLength == UnknownLength && length == 0) || !TryHeaderAt(window, offset, length, out var header))
        {
            return false;
        }

        var next = offset;
        for (var step = 0; step < ConfirmingFrames; step++)
        {
            next += header.FrameLength;
            if (next >= window.Length)
            {
                return true;
            }

            if (!TryHeaderAt(window, next, length, out var following) || !following.IsSameStream(header))
            {
                return false;
            }

            header = following;
        }

        return true;
    }

    /// <summary>Gets the offset of every frame, scanning the file once.</summary>
    /// <returns>The offsets, in order.</returns>
    private List<long> EnsureIndex()
    {
        if (_index is not null)
        {
            return _index;
        }

        var index = new List<long>();
        var offset = _audioStart;
        while (offset >= 0 && TryHeaderAt(_window, offset, _unpaddedLength, out var header) && header.IsSameStream(_first) && offset + header.FrameLength <= _window.Length)
        {
            index.Add(offset);
            var next = offset + header.FrameLength;
            var isNextFrame = TryHeaderAt(_window, next, _unpaddedLength, out var following) && following.IsSameStream(_first);
            offset = isNextFrame ? next : FindFrame(_window, next, SearchLimit, _unpaddedLength);
        }

        _index = index;
        return index;
    }
}
