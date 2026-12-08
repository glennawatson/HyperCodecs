// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>The media object of a stream whose payloads are still arriving.</summary>
/// <param name="ObjectNumber">The number the payloads give the object.</param>
/// <param name="ObjectIndex">The object's index in the object list, or -1 when the stream has no open object.</param>
/// <param name="Received">The bytes of the object found so far.</param>
/// <param name="LastFragment">The index of the object's latest fragment, or -1 before the first.</param>
internal readonly record struct AsfOpenObject(uint ObjectNumber, int ObjectIndex, int Received, int LastFragment)
{
    /// <summary>Gets the state of a stream with no open object.</summary>
    internal static AsfOpenObject None => new(0, -1, 0, -1);
}
