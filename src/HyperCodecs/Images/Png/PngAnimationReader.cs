// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Png;

/// <summary>Traverses animation chunks in a PNG with validated framing (PNG Third Edition §§4.9.2 and 11.3.6).</summary>
/// <param name="source">The PNG after structural and CRC checks.</param>
/// <param name="start">The first chunk after IHDR.</param>
/// <param name="canvas">The dimensions from IHDR.</param>
internal ref struct PngAnimationReader(ReadOnlySpan<byte> source, int start, ImageSize canvas)
{
    /// <summary>The acTL chunk type.</summary>
    internal const uint AnimationControl = 0x6163544C;

    /// <summary>The fcTL chunk type.</summary>
    internal const uint FrameControl = 0x6663544C;

    /// <summary>The fdAT chunk type.</summary>
    internal const uint FrameData = 0x66644154;

    /// <summary>The length of the acTL payload.</summary>
    private const int AnimationControlLength = sizeof(ulong);

    /// <summary>The complete source held for the duration of the traversal.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>The width and height of the canvas from IHDR.</summary>
    private readonly ImageSize _canvas = canvas;

    /// <summary>The next chunk boundary.</summary>
    private int _position = start;

    /// <summary>The next shared fcTL/fdAT sequence number.</summary>
    private uint _sequence;

    /// <summary>The number of frames declared by acTL, or zero for a still image.</summary>
    private int _declared;

    /// <summary>The number of frames traversed.</summary>
    private int _frames;

    /// <summary>Whether traversal has encountered IDAT.</summary>
    private bool _seenDefault;

    /// <summary>Reads the next frame or verifies the final count at IEND.</summary>
    /// <param name="frame">Receives the frame when present.</param>
    /// <param name="cancellationToken">Cancels chunk traversal.</param>
    /// <returns>Whether there is a subsequent animation frame.</returns>
    /// <exception cref="InvalidDataException">A frame is missing or an animation chunk is misplaced.</exception>
    internal bool TryRead(out PngAnimationFrame frame, CancellationToken cancellationToken)
    {
        while (true)
        {
            var chunk = PngChunk.ReadValidated(_source, ref _position, cancellationToken);
            switch (chunk.Type)
            {
                case AnimationControl:
                {
                    ReadAnimationControl(chunk.Data(_source));
                    break;
                }

                case PngChunk.ImageData:
                {
                    _seenDefault = true;
                    break;
                }

                case FrameControl:
                {
                    frame = ReadFrame(chunk.Data(_source), cancellationToken);
                    _frames++;
                    return true;
                }

                case FrameData:
                {
                    throw new InvalidDataException("APNG frame data appears before its frame control.");
                }

                case PngChunk.End:
                {
                    if (_frames != _declared)
                    {
                        throw new InvalidDataException("The APNG frame count does not match acTL.");
                    }

                    frame = default;
                    return false;
                }
            }
        }
    }

    /// <summary>Validates acTL before any frame or IDAT.</summary>
    /// <param name="data">The animation control payload.</param>
    /// <exception cref="InvalidDataException">acTL is duplicated, misplaced or malformed.</exception>
    private void ReadAnimationControl(ReadOnlySpan<byte> data)
    {
        if (_declared != 0 || _seenDefault || data.Length != AnimationControlLength)
        {
            throw new InvalidDataException("Invalid or misplaced APNG animation control.");
        }

        _declared = BinaryPrimitives.ReadInt32BigEndian(data);
        if (_declared <= 0 || BinaryPrimitives.ReadInt32BigEndian(data[sizeof(uint)..]) < 0)
        {
            throw new InvalidDataException("Invalid APNG frame or play count.");
        }
    }

    /// <summary>Checks the frame control and bounds its compressed datastream.</summary>
    /// <param name="data">The frame control payload.</param>
    /// <param name="cancellationToken">Cancels chunk traversal.</param>
    /// <returns>The frame's layout and data positions.</returns>
    /// <exception cref="InvalidDataException">The frame control or its data is missing, misplaced or invalid.</exception>
    private PngAnimationFrame ReadFrame(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        ReadSequence(data);
        var control = PngFrameControl.Read(data, _canvas);
        var usesDefault = !_seenDefault;
        if (usesDefault && control.Size != _canvas)
        {
            throw new InvalidDataException("The default APNG frame must cover the canvas.");
        }

        var first = default(PngChunk);
        var length = 0;
        while (true)
        {
            var next = _position;
            var chunk = PngChunk.ReadValidated(_source, ref next, cancellationToken);
            if (chunk.Type is FrameControl or PngChunk.End)
            {
                break;
            }

            _position = next;
            var payload = ReadPayload(chunk, usesDefault);
            if (length == 0)
            {
                first = payload;
            }

            length += payload.Length;
        }

        if (_frames >= _declared || length == 0)
        {
            throw new InvalidDataException("An APNG frame has no matching animation control or image data.");
        }

        return new(control, first, length);
    }

    /// <summary>Verifies an image-data chunk belongs to the current frame.</summary>
    /// <param name="chunk">The next validated chunk.</param>
    /// <param name="usesDefault">Whether the current frame uses IDAT.</param>
    /// <returns>The compressed payload position, or an empty chunk for other ancillary data.</returns>
    /// <exception cref="InvalidDataException">An animation chunk is out of order.</exception>
    private PngChunk ReadPayload(PngChunk chunk, bool usesDefault)
    {
        switch (chunk.Type)
        {
            case AnimationControl when usesDefault:
            {
                // §5.6 allows acTL and the default image's fcTL in either order before IDAT.
                ReadAnimationControl(chunk.Data(_source));
                return default;
            }

            case PngChunk.ImageData when usesDefault:
            {
                _seenDefault = true;
                return chunk;
            }

            case FrameData when !usesDefault:
            {
                ReadSequence(chunk.Data(_source));
                return chunk with { Offset = chunk.Offset + sizeof(uint), Length = chunk.Length - sizeof(uint) };
            }

            case PngChunk.ImageData or FrameData or AnimationControl:
            {
                throw new InvalidDataException("An APNG chunk appears in the wrong frame.");
            }

            default:
            {
                return default;
            }
        }
    }

    /// <summary>Checks the shared fcTL/fdAT sequence without permitting gaps or duplicates.</summary>
    /// <param name="data">The chunk payload including its sequence number.</param>
    /// <exception cref="InvalidDataException">The sequence number is missing or out of order.</exception>
    private void ReadSequence(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(uint) || BinaryPrimitives.ReadUInt32BigEndian(data) != _sequence)
        {
            throw new InvalidDataException("Invalid APNG sequence number.");
        }

        _sequence++;
    }
}
