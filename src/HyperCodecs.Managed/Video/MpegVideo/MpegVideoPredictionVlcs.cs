// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Prefix-sorted macroblock and prediction symbols from H.262 Annex B.</summary>
internal static class MpegVideoPredictionVlcs
{
    /// <summary>Gets the macroblock mode flags for P-pictures (Table B.3).</summary>
    internal static ReadOnlySpan<uint> ForwardMacroblocks =>
    [0x04005011, 0x08004009, 0x1000400B, 0x18004010, 0x20002002, 0x40001008, 0x8000000A];

    /// <summary>Gets the macroblock mode flags for B-pictures (Table B.4).</summary>
    internal static ReadOnlySpan<uint> BidirectionalMacroblocks =>
    [0x04005011, 0x0800500D, 0x0C00500B, 0x1000400F, 0x18004010, 0x20003002, 0x3000300A, 0x40002004, 0x6000200C, 0x80001006, 0xC000100E];

    /// <summary>Gets the coded block patterns for the first six blocks (Table B.9).</summary>
    internal static ReadOnlySpan<uint> CodedBlockPattern =>
    [
        0x00808000, 0x01008027, 0x0180801B, 0x0200803B, 0x02808037, 0x0300802F, 0x0380801F, 0x0400703A,
        0x05007036, 0x0600702E, 0x0700701E, 0x08007039, 0x09007035, 0x0A00702D, 0x0B00701D, 0x0C007026,
        0x0D00701A, 0x0E007025, 0x0F007019, 0x1000702B, 0x11007017, 0x12007033, 0x1300700F, 0x1400702A,
        0x15007016, 0x16007032, 0x1700700E, 0x18007029, 0x19007015, 0x1A007031, 0x1B00700D, 0x1C007023,
        0x1D007013, 0x1E00700B, 0x1F007007, 0x20006022, 0x22006012, 0x2400600A, 0x26006006, 0x28006021,
        0x2A006011, 0x2C006009, 0x2E006005, 0x3000503F, 0x34005003, 0x38005024, 0x3C005018, 0x4000403E,
        0x48004002, 0x5000403D, 0x58004001, 0x60004038, 0x68004034, 0x7000402C, 0x7800401C, 0x80004028,
        0x88004014, 0x90004030, 0x9800400C, 0xA0003020, 0xB0003010, 0xC0003008, 0xD0003004, 0xE000203C,
    ];

    /// <summary>Gets the signed motion codes with a bias of sixteen (Table B.10).</summary>
    internal static ReadOnlySpan<uint> MotionCode =>
    [
        0x0300A020, 0x0320A000, 0x0340A01F, 0x0360A001, 0x0380A01E, 0x03A0A002, 0x03C0A01D, 0x03E0A003,
        0x0400A01C, 0x0420A004, 0x0440A01B, 0x0460A005, 0x0480901A, 0x04C09006, 0x05009019, 0x05409007,
        0x05809018, 0x05C09008, 0x06007017, 0x07007009, 0x08007016, 0x0900700A, 0x0A007015, 0x0B00700B,
        0x0C006014, 0x0E00600C, 0x10004013, 0x1800400D, 0x20003012, 0x3000300E, 0x40002011, 0x6000200F,
        0x80000010,
    ];
}
