using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FastNodes.Demo
{
    /// <summary>DWM_TIMING_INFO, which dwmapi.h packs to 1 byte (292 bytes).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct DwmTimingInfo
    {
        public uint Size;
        public uint RateRefreshNum, RateRefreshDen;
        public ulong QpcRefreshPeriod;
        public uint RateComposeNum, RateComposeDen;
        public ulong QpcVBlank;
        public ulong CRefresh;
        public uint CDXRefresh;
        public ulong QpcCompose;
        public ulong CFrame;
        public uint CDXPresent;
        public ulong CRefreshFrame;
        public ulong CFrameSubmitted;
        public uint CDXPresentSubmitted;
        public ulong CFrameConfirmed;
        public uint CDXPresentConfirmed;
        public ulong CRefreshConfirmed;
        public uint CDXRefreshConfirmed;
        public ulong CFramesLate;
        public uint CFramesOutstanding;
        public ulong CFrameDisplayed;
        public ulong QpcFrameDisplayed;
        public ulong CRefreshFrameDisplayed;
        public ulong CFrameComplete;
        public ulong QpcFrameComplete;
        public ulong CFramePending;
        public ulong QpcFramePending;
        public ulong CFramesDisplayed;
        public ulong CFramesComplete;
        public ulong CFramesPending;
        public ulong CFramesAvailable;
        public ulong CFramesDropped;
        public ulong CFramesMissed;
        public ulong CRefreshNextDisplayed;
        public ulong CRefreshNextPresented;
        public ulong CRefreshesDisplayed;
        public ulong CRefreshesPresented;
        public ulong CRefreshStarted;
        public ulong CPixelsReceived;
        public ulong CPixelsDrawn;
        public ulong CBuffersEmpty;
    }
}
