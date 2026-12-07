// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Owns intermediate region rentals until they are consumed by a refinement.</summary>
internal ref struct AuxiliaryRegions
{
    /// <summary>The lazily allocated index of intermediate regions waiting for refinement.</summary>
    private Dictionary<uint, RegionBitmap>? _bitmaps;

    /// <summary>Stores an intermediate region and takes ownership of its rental.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="bitmap">The rented bitmap.</param>
    /// <exception cref="InvalidDataException">The same intermediate segment number appears more than once.</exception>
    internal void Store(uint number, in RegionBitmap bitmap)
    {
        _bitmaps ??= [];
        if (_bitmaps.TryAdd(number, bitmap))
        {
            return;
        }

        bitmap.Release();
        throw new InvalidDataException("The JBIG2 page contains duplicate intermediate region numbers.");
    }

    /// <summary>Transfers a bitmap rental to the refinement that refers to it.</summary>
    /// <param name="number">The referenced intermediate segment number.</param>
    /// <returns>The intermediate bitmap.</returns>
    /// <exception cref="InvalidDataException">The referenced bitmap is not available for refinement.</exception>
    internal readonly RegionBitmap Take(uint number)
    {
        if (_bitmaps is null || !_bitmaps.Remove(number, out var bitmap))
        {
            throw new InvalidDataException("The JBIG2 refinement reference does not identify an available intermediate bitmap.");
        }

        return bitmap;
    }

    /// <summary>Checks that all intermediate segments were consumed before the page finished.</summary>
    /// <exception cref="InvalidDataException">The page has an unused intermediate bitmap.</exception>
    internal readonly void VerifyComplete()
    {
        if (_bitmaps is { Count: > 0 })
        {
            throw new InvalidDataException("The JBIG2 page has an intermediate region without a completing refinement.");
        }
    }

    /// <summary>Returns rented bitmaps still owned after an error or cancellation.</summary>
    internal readonly void Release()
    {
        if (_bitmaps is null)
        {
            return;
        }

        foreach (var bitmap in _bitmaps.Values)
        {
            bitmap.Release();
        }

        _bitmaps.Clear();
    }
}
