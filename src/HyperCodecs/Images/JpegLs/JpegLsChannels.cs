// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>Maps scan components to their frame order and tracks which output channels they cover.</summary>
/// <param name="Ordered">The output positions packed as two bits per component.</param>
/// <param name="Mask">The channels present in the scan.</param>
/// <param name="Count">The number of channels present.</param>
internal readonly record struct JpegLsChannels(int Ordered, int Mask, int Count)
{
    /// <summary>The bits occupied by each encoded output position.</summary>
    private const int ComponentBits = 2;

    /// <summary>The mask for one packed component position.</summary>
    private const int ComponentMask = (1 << ComponentBits) - 1;

    /// <summary>Adds one component to the current scan order.</summary>
    /// <param name="index">The component's position in the scan.</param>
    /// <param name="channel">The component's position in the frame.</param>
    /// <returns>The updated channel mapping.</returns>
    internal JpegLsChannels Add(int index, int channel) =>
        new(Ordered | (channel << (index * ComponentBits)), Mask | (1 << channel), Count + 1);

    /// <summary>Finds the output offset of one scan component.</summary>
    /// <param name="index">The component index in scan order.</param>
    /// <returns>The component index in frame order.</returns>
    internal int GetChannel(int index) => (Ordered >> (index * ComponentBits)) & ComponentMask;
}
