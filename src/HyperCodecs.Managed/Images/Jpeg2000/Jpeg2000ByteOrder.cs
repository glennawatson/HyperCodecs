// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Chooses between little-endian vector code and portable code, taking the platform facts as arguments so both outcomes can be tested.</summary>
internal static class Jpeg2000ByteOrder
{
    /// <summary>Checks whether the little-endian vector path applies.</summary>
    /// <param name="littleEndian">Whether the platform stores the lowest byte first.</param>
    /// <param name="accelerated">Whether vector instructions are hardware accelerated.</param>
    /// <returns>Whether the vector path can be used.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool UsesVectors(bool littleEndian, bool accelerated) => littleEndian && accelerated;

    /// <summary>Converts a pixel packed with the lowest byte first to the platform byte order.</summary>
    /// <param name="pixel">The little-endian pixel.</param>
    /// <param name="littleEndian">Whether the platform stores the lowest byte first.</param>
    /// <returns>The pixel in platform byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Native(uint pixel, bool littleEndian) => littleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel);
}
