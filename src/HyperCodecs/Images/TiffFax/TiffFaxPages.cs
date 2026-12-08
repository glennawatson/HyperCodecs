// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Traverses the main TIFF-FX page chain with constant space.</summary>
internal ref struct TiffFaxPages
{
    /// <summary>The factor by which the cycle detection window increases.</summary>
    private const ulong WindowGrowth = 2;

    /// <summary>The file containing the page directories.</summary>
    private readonly TiffFaxInput _input;

    /// <summary>The next directory offset, or zero at the end of the chain.</summary>
    private uint _next;

    /// <summary>The offset at the start of the current cycle detection window.</summary>
    private uint _checkpoint;

    /// <summary>The maximum length of the current cycle detection window.</summary>
    private ulong _period;

    /// <summary>The number of links since the checkpoint.</summary>
    private ulong _links;

    /// <summary>Initializes a new instance of the <see cref="TiffFaxPages"/> struct.</summary>
    /// <param name="source">The complete classic TIFF-FX file.</param>
    /// <exception cref="InvalidDataException">The file has no first page.</exception>
    internal TiffFaxPages(ReadOnlySpan<byte> source)
    {
        _input = new(source);
        _next = _input.FirstDirectory;
        if (_next == 0)
        {
            throw new InvalidDataException("The TIFF-FX file contains no pages.");
        }

        _checkpoint = _next;
        _period = 1;
    }

    /// <summary>Gets the image directory at the current page.</summary>
    internal TiffFaxDirectory Current { get; private set; }

    /// <summary>Gets the global fallback fields for the current page.</summary>
    internal TiffFaxDirectory GlobalParameters { get; private set; }

    /// <summary>Advances to the next page directory.</summary>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <returns>True if the page chain has another directory.</returns>
    /// <exception cref="InvalidDataException">A directory or the main page chain is invalid.</exception>
    internal bool MoveNext(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_next == 0)
        {
            return false;
        }

        Current = new(_input, _next);
        GlobalParameters = ReadGlobalParameters(Current);
        _next = Current.NextOffset;
        CheckCycle();
        return true;
    }

    /// <summary>Uses the current page's global directory if it supplies one.</summary>
    /// <param name="page">The main directory for the page.</param>
    /// <returns>The shared parameters to use for this page and later pages.</returns>
    private TiffFaxDirectory ReadGlobalParameters(TiffFaxDirectory page)
    {
        var offset = page.ReadScalar(TiffFaxTag.GlobalParametersImageFileDirectory, TiffFaxField.ImageFileDirectory);
        return offset is uint value ? new(_input, value) : GlobalParameters;
    }

    /// <summary>Rejects a repeated directory in the current cycle detection window.</summary>
    /// <exception cref="InvalidDataException">The directory chain contains a cycle.</exception>
    private void CheckCycle()
    {
        // Brent's algorithm detects cycles without retaining page offsets.
        if (_next == _checkpoint)
        {
            throw new InvalidDataException("The TIFF-FX page chain is cyclic.");
        }

        _links++;
        if (_links != _period)
        {
            return;
        }

        _checkpoint = _next;
        _period *= WindowGrowth;
        _links = 0;
    }
}
