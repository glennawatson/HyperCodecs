// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;

namespace HyperCodecs.Containers;

/// <summary>A RIFF/WAVE, RF64 or BW64 file: one track of uncompressed, a-law or mu-law sound.</summary>
[DebuggerDisplay("WaveContainer: {Tracks[0].Codec} {Tracks[0].SampleRate} Hz")]
internal sealed class WaveContainer : MediaContainer
{
    /// <summary>The frames in each packet.</summary>
    private const int FramesPerPacket = 4_096;

    /// <summary>The length of the name of a chunk.</summary>
    private const int TagLength = 4;

    /// <summary>The length a streaming writer leaves in a chunk when it does not know the length.</summary>
    private const uint UnknownLength = uint.MaxValue;

    /// <summary>The file.</summary>
    private readonly Stream _stream;

    /// <summary>Where the sound starts in the file.</summary>
    private readonly long _dataStart;

    /// <summary>The number of frames in the sound.</summary>
    private readonly long _frameCount;

    /// <summary>The bytes in one frame, which holds a sample for every channel.</summary>
    private readonly int _frameSize;

    /// <summary>The frames read so far.</summary>
    private long _position;

    /// <summary>Initializes a new instance of the <see cref="WaveContainer"/> class.</summary>
    /// <param name="stream">The file, which the container owns.</param>
    /// <param name="track">The sound track.</param>
    /// <param name="dataStart">Where the sound starts in the file.</param>
    /// <param name="frameCount">The number of frames in the sound.</param>
    private WaveContainer(Stream stream, MediaTrack track, long dataStart, long frameCount)
    {
        _stream = stream;
        Tracks = [track];
        _dataStart = dataStart;
        _frameCount = frameCount;
        _frameSize = track.Channels * (track.BitsPerSample / WaveFileHeader.ByteBits);
        Duration = TimeSpan.FromSeconds((double)frameCount / track.SampleRate);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<MediaTrack> Tracks { get; }

    /// <inheritdoc/>
    public override TimeSpan Duration { get; }

    /// <inheritdoc/>
    public override bool ReadPacket(MediaPacket packet)
    {
        var frames = (int)Math.Min(FramesPerPacket, _frameCount - _position);
        if (frames <= 0)
        {
            return false;
        }

        var track = Tracks[0];
        var buffer = packet.Begin(0, frames * _frameSize, (double)_position / track.SampleRate, (double)frames / track.SampleRate, true);
        var whole = _stream.ReadAtLeast(buffer, buffer.Length, false) / _frameSize;
        if (whole == 0)
        {
            _position = _frameCount;
            return false;
        }

        if (whole != frames)
        {
            // The file is shorter than its header says; what is there is played and the rest is not.
            _ = packet.Begin(0, whole * _frameSize, (double)_position / track.SampleRate, (double)whole / track.SampleRate, true);
            _position = _frameCount;
            return true;
        }

        _position += frames;
        return true;
    }

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        var frame = (long)(position.TotalSeconds * Tracks[0].SampleRate);
        _position = Math.Clamp(frame, 0, _frameCount);
        _stream.Position = _dataStart + (_position * _frameSize);
        return true;
    }

    /// <summary>Opens a stream as a WAVE file.</summary>
    /// <param name="stream">The file; it is left where it was when it is not a WAVE file.</param>
    /// <returns>The container, which owns the stream, or <see langword="null"/> when the stream is not a WAVE file this library reads.</returns>
    internal static WaveContainer? TryOpen(Stream stream)
    {
        var start = stream.Position;
        Span<byte> header = stackalloc byte[WaveFileHeader.FileSize];
        var opened = stream.ReadAtLeast(header, header.Length, false) == header.Length && header[WaveFileHeader.ChunkSize..].SequenceEqual("WAVE"u8)
            ? ScanForm(stream, header)
            : null;
        if (opened is null)
        {
            stream.Position = start;
        }

        return opened;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stream.Dispose();
        }
    }

    /// <summary>Resolves the size fields for the file variant before finding the audio.</summary>
    /// <param name="stream">The file after the initial form header.</param>
    /// <param name="header">The initial form header.</param>
    /// <returns>The WAVE container, if the form and track are recognized.</returns>
    private static WaveContainer? ScanForm(Stream stream, ReadOnlySpan<byte> header)
    {
        var tag = header[..TagLength];
        if (tag.SequenceEqual("RIFF"u8))
        {
            return Scan(stream, new(stream.Length, 0, 0, 0), false);
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(header[WaveFileHeader.LengthOffset..]);
        var extended = tag.SequenceEqual("RF64"u8) || tag.SequenceEqual("BW64"u8);
        return extended && WaveExtendedSizes.TryRead(stream, length, out var sizes) ? Scan(stream, sizes, true) : null;
    }

    /// <summary>Reads the chunks to find the format and the sound.</summary>
    /// <param name="stream">The file, just after the file header.</param>
    /// <param name="sizes">The end of the form and any RF64 size overrides.</param>
    /// <param name="extended">Whether the form uses RF64 sentinel lengths.</param>
    /// <returns>The container, or <see langword="null"/> when the file has no format and sound chunks or a format this library cannot read.</returns>
    private static WaveContainer? Scan(Stream stream, in WaveRf64Sizes sizes, bool extended)
    {
        MediaTrack? track = null;
        Span<byte> chunk = stackalloc byte[WaveFileHeader.ChunkSize];
        WaveExtendedSizesTableCursor cursor = default;
        while (ReadChunkHeader(stream, sizes.End, chunk))
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[WaveFileHeader.LengthOffset..]);
            var chunkName = chunk[..TagLength];
            if (chunkName.SequenceEqual("data"u8))
            {
                return track is null ? null : Open(stream, track, DataLength(length, sizes, extended), sizes.End);
            }

            var size = ChunkLength(stream, sizes, chunkName, length, extended, ref cursor);
            if (size < 0 || size > sizes.End - stream.Position - (size & 1))
            {
                return null;
            }

            if (chunkName.SequenceEqual("fmt "u8))
            {
                track = ReadFormat(stream, size);
            }
            else
            {
                stream.Position += size + (size & 1);
            }
        }

        return null;
    }

    /// <summary>Reads a complete chunk header within the form.</summary>
    /// <param name="stream">The input at the next chunk.</param>
    /// <param name="end">The form's bounded end.</param>
    /// <param name="chunk">Receives the chunk header.</param>
    /// <returns>Whether the header was read.</returns>
    private static bool ReadChunkHeader(Stream stream, long end, Span<byte> chunk) =>
        end - stream.Position >= chunk.Length && stream.ReadAtLeast(chunk, chunk.Length, false) == chunk.Length;

    /// <summary>Resolves the length of a non-data chunk from its header or the RF64 table.</summary>
    /// <param name="stream">The input at the chunk payload.</param>
    /// <param name="sizes">The RF64 size offsets.</param>
    /// <param name="name">The chunk's FOURCC bytes.</param>
    /// <param name="length">The chunk header's size.</param>
    /// <param name="extended">Whether the file is RF64.</param>
    /// <param name="cursor">The next RF64 table row.</param>
    /// <returns>The payload size, or -1 if an extended size could not be read.</returns>
    private static long ChunkLength(Stream stream, in WaveRf64Sizes sizes, ReadOnlySpan<byte> name, uint length, bool extended, ref WaveExtendedSizesTableCursor cursor) =>
        extended && length == UnknownLength ? WaveExtendedSizes.ReadChunkSize(stream, sizes, BinaryPrimitives.ReadUInt32LittleEndian(name), ref cursor) : length;

    /// <summary>Makes the container once the sound chunk is found.</summary>
    /// <param name="stream">The file, at the start of the sound.</param>
    /// <param name="track">The sound track.</param>
    /// <param name="length">The length of the sound chunk, or -1 when unknown.</param>
    /// <param name="end">The scan's end offset.</param>
    /// <returns>The container, or <see langword="null"/> when the track cannot be read.</returns>
    private static WaveContainer? Open(Stream stream, MediaTrack track, long length, long end)
    {
        if (track.Codec == MediaCodec.Unknown || track.Channels <= 0 || track.SampleRate <= 0 || (track.BitsPerSample % WaveFileHeader.ByteBits) != 0)
        {
            return null;
        }

        var frame = track.Channels * (track.BitsPerSample / WaveFileHeader.ByteBits);
        if (frame is <= 0 or > ushort.MaxValue)
        {
            return null;
        }

        var start = stream.Position;
        var available = end - start;
        var size = length < 0 ? available : Math.Min(length, available);
        var frames = size / frame;
        return (double)frames / track.SampleRate < TimeSpan.MaxValue.TotalSeconds ? new(stream, track, start, frames) : null;
    }

    /// <summary>Reads a format chunk.</summary>
    /// <param name="stream">The file, at the start of the chunk's content.</param>
    /// <param name="length">The length of the chunk.</param>
    /// <returns>The track, whose codec is <see cref="MediaCodec.Unknown"/> for a format this library cannot read; <see langword="null"/> when the chunk is too short.</returns>
    private static MediaTrack? ReadFormat(Stream stream, long length)
    {
        var end = stream.Position + length + (length & 1);
        Span<byte> buffer = stackalloc byte[WaveFileHeader.ExtendedSize];
        var format = buffer[..(int)Math.Min(length, buffer.Length)];
        var read = stream.ReadAtLeast(format, format.Length, false);
        stream.Position = end;
        if (read != format.Length || read < WaveFileHeader.PcmSize)
        {
            return null;
        }

        var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.ChannelsOffset..]);
        var rate = BinaryPrimitives.ReadInt32LittleEndian(format[WaveFileHeader.RateOffset..]);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.BitsOffset..]);
        return new(0, MediaTrackKind.Audio, CodecOf(format), rate, channels, bits, 0, 0, default);
    }

    /// <summary>Gets the codec a format code stands for.</summary>
    /// <param name="format">The supported prefix of the format body.</param>
    /// <returns>The codec.</returns>
    private static MediaCodec CodecOf(ReadOnlySpan<byte> format)
    {
        var code = BinaryPrimitives.ReadUInt16LittleEndian(format);
        if (code == WaveFileHeader.ExtensibleTag)
        {
            const int Suffix = WaveFileHeader.SubtypeOffset + sizeof(ushort);
            if (format.Length < WaveFileHeader.ExtendedSize || !format[Suffix..].SequenceEqual(WaveFileHeader.SubtypeSuffix))
            {
                return MediaCodec.Unknown;
            }

            code = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.SubtypeOffset..]);
        }

        return code switch
        {
            WaveFileHeader.PcmTag => MediaCodec.Pcm,
            WaveFileHeader.FloatTag => MediaCodec.PcmFloat,
            WaveFileHeader.ALawTag => MediaCodec.ALaw,
            WaveFileHeader.MuLawTag => MediaCodec.MuLaw,
            _ => MediaCodec.Unknown,
        };
    }

    /// <summary>Resolves the RF64 data size or the legacy unknown-length convention.</summary>
    /// <param name="size">The 32-bit data length.</param>
    /// <param name="sizes">The RF64 size overrides.</param>
    /// <param name="extended">Whether the file is RF64.</param>
    /// <returns>The data length, or -1 when unknown.</returns>
    private static long DataLength(uint size, in WaveRf64Sizes sizes, bool extended)
    {
        if (extended)
        {
            return size == UnknownLength ? sizes.Data : size;
        }

        return size is UnknownLength or 0 ? -1 : size;
    }
}
