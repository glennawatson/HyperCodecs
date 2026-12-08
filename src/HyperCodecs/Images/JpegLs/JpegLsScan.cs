// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The component positions, interleave and coding values carried by a scan.</summary>
/// <param name="Size">The scan's pixel dimensions.</param>
/// <param name="FrameComponents">The total number of frame components.</param>
/// <param name="Channels">The output positions of this scan.</param>
/// <param name="Interleave">The order in which the scan carries samples.</param>
/// <param name="Parameters">The effective coding parameters.</param>
/// <param name="RestartInterval">The rows between restart markers, or zero.</param>
/// <param name="OutputScale">How reconstructed sample values map to the frame's output range.</param>
internal readonly record struct JpegLsScan(
    ImageSize Size,
    int FrameComponents,
    JpegLsChannels Channels,
    JpegLsInterleave Interleave,
    JpegLsParameters Parameters,
    uint RestartInterval,
    JpegLsSampleScale OutputScale)
{
    /// <summary>The final NEAR, ILV, and point transform bytes in a scan header.</summary>
    private const int ParameterBytes = 3;

    /// <summary>The selector and mapping table bytes for each component.</summary>
    private const int ComponentBytes = 2;

    /// <summary>The low nibble of the scan parameter byte, excluding the ignored Ah field.</summary>
    private const byte PointTransformMask = 0x0F;

    /// <summary>Reads and validates a scan header.</summary>
    /// <param name="payload">The scan header payload.</param>
    /// <param name="frame">The frame containing the scan.</param>
    /// <param name="preset">The current preset parameters.</param>
    /// <param name="restartInterval">The current restart interval, in rows.</param>
    /// <returns>The scan's effective coding parameters and layout.</returns>
    /// <exception cref="InvalidDataException">The scan header fields have invalid size or values.</exception>
    internal static JpegLsScan Read(ReadOnlySpan<byte> payload, JpegLsFrame frame, JpegLsPreset preset, uint restartInterval)
    {
        if (payload.IsEmpty || payload[0] == 0 || payload[0] > frame.Count)
        {
            throw new InvalidDataException("The JPEG-LS scan component count is invalid.");
        }

        var count = payload[0];
        if (payload.Length != 1 + (ComponentBytes * count) + ParameterBytes)
        {
            throw new InvalidDataException("The JPEG-LS scan header has the wrong length.");
        }

        var scanParameters = payload[^ParameterBytes..];
        var interleave = (JpegLsInterleave)scanParameters[1];
        ValidateInterleave(count, interleave);
        var point = scanParameters[^1] & PointTransformMask;
        if (point >= frame.Precision)
        {
            throw new InvalidDataException("The JPEG-LS scan point transform exceeds its frame precision.");
        }

        var channels = ReadComponents(payload[1..], frame, count);
        var parameters = JpegLsParameters.Create(frame.Precision, scanParameters[0], preset);
        var outputMaximum = point == 0 ? parameters.MaximumValue : (1 << frame.Precision) - 1;
        return new(frame.Size, frame.Count, channels, interleave, parameters, restartInterval, new(outputMaximum, point));
    }

    /// <summary>Checks that the interleave mode is legal for the scan's component count.</summary>
    /// <param name="count">The number of components.</param>
    /// <param name="interleave">The signalled interleave.</param>
    /// <exception cref="InvalidDataException">The component count or interleave mode is invalid.</exception>
    private static void ValidateInterleave(int count, JpegLsInterleave interleave)
    {
        if (interleave > JpegLsInterleave.Sample || (count == 1) != (interleave == JpegLsInterleave.None))
        {
            throw new InvalidDataException("The JPEG-LS interleave mode does not match the scan components.");
        }
    }

    /// <summary>Resolves and encodes the scan component order.</summary>
    /// <param name="payload">The component selectors.</param>
    /// <param name="frame">The frame component descriptors.</param>
    /// <param name="count">The number of component selectors.</param>
    /// <returns>The ordered frame component positions.</returns>
    /// <exception cref="NotSupportedException">The scan uses a mapping table.</exception>
    /// <exception cref="InvalidDataException">A component is duplicated in a scan.</exception>
    private static JpegLsChannels ReadComponents(ReadOnlySpan<byte> payload, JpegLsFrame frame, int count)
    {
        JpegLsChannels channels = default;
        for (var index = 0; index < count; index++)
        {
            var selector = payload[(index * ComponentBytes)..];
            if (selector[1] != 0)
            {
                throw new NotSupportedException("JPEG-LS mapping tables are not supported.");
            }

            var channel = frame.FindComponent(selector[0]);
            if ((channels.Mask & (1 << channel)) != 0)
            {
                throw new InvalidDataException("A scan has a duplicate JPEG-LS component.");
            }

            channels = channels.Add(index, channel);
        }

        return channels;
    }
}
