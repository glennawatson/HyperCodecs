// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.H265;

/// <summary>Writes standalone HEVC Annex B pictures using lossless PCM rather than transform compression.</summary>
public static class H265PcmEncoder
{
    /// <summary>The luma side of a fixed PCM coding unit.</summary>
    private const int LumaSide = H265PcmLayout.BlockSide;

    /// <summary>The chroma side of one 4:2:0 PCM coding unit.</summary>
    private const int ChromaSide = LumaSide / H265PcmLayout.ChromaFactor;

    /// <summary>The number of bytes for the luma block.</summary>
    private const int LumaBytes = LumaSide * LumaSide;

    /// <summary>The number of bytes for one chroma block.</summary>
    private const int ChromaBytes = ChromaSide * ChromaSide;

    /// <summary>The raw bytes of all three planes and two bytes of aligned CABAC decisions.</summary>
    private const int BlockBytes = sizeof(ushort) + LumaBytes + ChromaBytes + ChromaBytes;

    /// <summary>The bound on one parameter set with this fixed profile and geometry.</summary>
    private const int HeaderCapacity = 64;

    /// <summary>The initial range in clause 9.3.2.5.</summary>
    private const int InitialRange = 510;

    /// <summary>The seven unused lower bits after the nine-bit initial offset.</summary>
    private const int OffsetPadding = 7;

    /// <summary>The upper subinterval width for termination by one.</summary>
    private const int TerminateRange = 2;

    /// <summary>The rightmost range column of the CABAC LPS table.</summary>
    private const int LargestRangeIndex = 3;

    /// <summary>The number of range columns in each row of the CABAC LPS table.</summary>
    private const int RangeColumns = 4;

    /// <summary>Appends one independent Main-profile IDR picture with its VPS, SPS and PPS.</summary>
    /// <param name="frame">The source 8-bit Y, Cb and Cr sample planes with even dimensions. The stream does not carry a timestamp or color-range metadata.</param>
    /// <param name="destination">The forward-only Annex B byte stream.</param>
    /// <param name="cancellationToken">Cancels encoding; partial output may remain if cancellation occurs after writing begins.</param>
    /// <exception cref="ArgumentNullException">The frame or destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame is not 8-bit, an axis is odd or unsupported, or the padded picture is too large.</exception>
    public static void Encode(VideoFrame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.BitsPerSample, VideoFrame.ByteSampleBits, nameof(frame));
        cancellationToken.ThrowIfCancellationRequested();
        var layout = H265PcmLayout.Create(frame);
        var output = new H265AnnexBWriter(destination);
        WriteParameterSets(ref output, layout);
        StartSlice(ref output);
        WriteSlice(ref output, frame, layout, cancellationToken);
    }

    /// <summary>Appends the three independent parameter sets in Annex B order.</summary>
    /// <param name="output">The Annex B byte stream.</param>
    /// <param name="layout">The padded picture layout.</param>
    private static void WriteParameterSets(ref H265AnnexBWriter output, H265PcmLayout layout)
    {
        Span<byte> scratch = stackalloc byte[HeaderCapacity];
        var bits = new H265PcmHeaderBits(scratch);
        H265PcmParameterSets.Video(ref bits);
        output.Start(H265NetworkAbstractionLayer.VideoParameterSet);
        output.Write(bits.Written);

        bits = new(scratch);
        H265PcmParameterSets.Sequence(ref bits, layout);
        output.Start(H265NetworkAbstractionLayer.SequenceParameterSet);
        output.Write(bits.Written);

        bits = new(scratch);
        H265PcmParameterSets.Picture(ref bits);
        output.Start(H265NetworkAbstractionLayer.PictureParameterSet);
        output.Write(bits.Written);
    }

    /// <summary>Writes a clause 7.3.6 header for the only slice of an IDR picture.</summary>
    /// <param name="output">The Annex B byte stream.</param>
    private static void StartSlice(ref H265AnnexBWriter output)
    {
        const int SliceTypeIntra = 2;
        Span<byte> scratch = stackalloc byte[sizeof(uint)];
        var bits = new H265PcmHeaderBits(scratch);
        bits.Fixed(1, 1); // first_slice_segment_in_pic_flag
        bits.Fixed(0, 1); // no_output_of_prior_pics_flag
        bits.Unsigned(0); // slice_pic_parameter_set_id
        bits.Unsigned(SliceTypeIntra);
        bits.Unsigned(0); // slice_qp_delta, leaving SliceQpY at 26
        bits.StopAndAlign();
        output.Start(H265NetworkAbstractionLayer.InstantaneousDecodingRefreshNoLeadingPictures);
        output.Write(bits.Written);
    }

    /// <summary>Writes the raster-ordered coding units of clause 7.3.8.</summary>
    /// <param name="output">The open IDR NAL unit.</param>
    /// <param name="frame">The original YUV420 samples.</param>
    /// <param name="layout">The complete coded blocks.</param>
    /// <param name="cancellationToken">Cancels between rows of coding blocks.</param>
    private static void WriteSlice(ref H265AnnexBWriter output, VideoFrame frame, H265PcmLayout layout, CancellationToken cancellationToken)
    {
        Span<byte> block = stackalloc byte[BlockBytes];

        // At QP 26, clause 9.3.2.2 and Table 9-11 initialise intra part_mode to MPS=1, pStateIdx=0.
        var probabilityState = 0;
        var startingRange = InitialRange;
        for (var y = 0; y < layout.CodedHeight; y += LumaSide)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < layout.CodedWidth; x += LumaSide)
            {
                var leastProbableSymbolRange = CabacTables.RangeLeastProbableSymbol[(probabilityState * RangeColumns) + LargestRangeIndex];
                probabilityState = CabacTables.TransitionMostProbableSymbol[probabilityState];

                // PART_2Nx2N is the MPS. Its subinterval is at least 268 wide, so it needs no renormalisation.
                // Select the odd offset in the last two positions: 9.3.4.3.5 requires the last bit to be one.
                var offset = (startingRange - leastProbableSymbolRange - TerminateRange) | 1;
                BinaryPrimitives.WriteUInt16BigEndian(block, (ushort)(offset << OffsetPadding));
                H265PcmSamples.CopyBlock(frame, new(x, y, LumaSide, LumaSide), block[sizeof(ushort)..], LumaBytes);
                output.Write(block);

                // PCM restarts CABAC without resetting the probability state. The next non-final
                // end_of_slice_segment_flag=0 selects the lower interval [0, 508) without renormalising.
                startingRange = InitialRange - TerminateRange;
            }
        }

        // The last bit of this offset doubles as rbsp_stop_one_bit.
        const int EndOfSlice = (InitialRange - 1) << OffsetPadding;
        BinaryPrimitives.WriteUInt16BigEndian(block, EndOfSlice);
        output.Write(block[..sizeof(ushort)]);
    }
}
