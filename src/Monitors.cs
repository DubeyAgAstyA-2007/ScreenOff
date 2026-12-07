// Lists the connected monitors and switches which ones Windows shows (laptop panel, virtual monitor, others).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

public class MonitorInfo
{
    public string Id;
    public string Name;
    public string GdiName;
    public bool BuiltIn;
    public bool Primary;
    public Rectangle Bounds;
}

public static class Monitors
{
    private const int PathSize = 72;
    private const int ModeSize = 64;
    private const int DisplayDeviceSize = 840;
    private const uint InvalidModeIdx = 0xFFFFFFFFu;
    private const uint InvalidPackedIdx = 0xFFFFu;

    private const uint QDC_ONLY_ACTIVE_PATHS = 2u;
    private const uint SDC_TOPOLOGY_EXTEND = 0x4u;
    private const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20u;
    private const uint SDC_APPLY = 0x80u;
    private const uint SDC_SAVE_TO_DATABASE = 0x200u;
    private const uint SDC_ALLOW_CHANGES = 0x400u;

    private const uint PathFlagActive = 0x1u;
    private const uint PathFlagVirtualMode = 0x8u;

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint numPathArrayElements,
        out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [In, Out] byte[] pathArray,
        ref uint numModeInfoArrayElements,
        [In, Out] byte[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(
        uint numPathArrayElements,
        byte[] pathArray,
        uint numModeInfoArrayElements,
        byte[] modeInfoArray,
        uint flags);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(
        [In, Out] byte[] requestPacket);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(
        string lpDevice,
        uint iDevNum,
        [In, Out] byte[] lpDisplayDevice,
        uint dwFlags);

    public static List<MonitorInfo> Active(string virtualAdapterName)
    {
        List<MonitorInfo> result = new List<MonitorInfo>();
        try
        {
            uint pathCount;
            byte[] paths;
            uint modeCount;
            byte[] modes;
            if (!QueryActiveConfig(out pathCount, out paths, out modeCount, out modes))
            {
                return result;
            }

            HashSet<string> virtualGdi = FindVirtualGdiNames(virtualAdapterName);
            for (int p = 0; p < (int)pathCount; p++)
            {
                int pathOff = p * PathSize;
                uint flags = BitConverter.ToUInt32(paths, pathOff + 68);
                if ((flags & PathFlagActive) == 0)
                {
                    continue;
                }

                string gdiName = GetSourceGdiName(paths, pathOff);
                if (!string.IsNullOrEmpty(gdiName) && virtualGdi.Contains(gdiName))
                {
                    continue;
                }

                string friendly;
                string devPath;
                GetTargetNames(paths, pathOff, out friendly, out devPath);
                string id = !string.IsNullOrEmpty(devPath)
                    ? devPath
                    : FormatTargetFallbackId(paths, pathOff);

                uint tech = BitConverter.ToUInt32(paths, pathOff + 36);
                bool builtIn = IsBuiltInTechnology(tech);

                uint srcModeIdx = GetSourceModeIndex(paths, pathOff, flags);
                Rectangle bounds = Rectangle.Empty;
                if (srcModeIdx < modeCount)
                {
                    ReadSourceBounds(modes, (int)srcModeIdx * ModeSize, out bounds);
                }

                MonitorInfo info = new MonitorInfo();
                info.Id = id;
                info.Name = friendly;
                info.GdiName = gdiName;
                info.BuiltIn = builtIn;
                info.Primary = (bounds.X == 0 && bounds.Y == 0);
                info.Bounds = bounds;
                result.Add(info);
            }

            result.Sort(delegate(MonitorInfo a, MonitorInfo b)
            {
                int cmp = a.Bounds.X.CompareTo(b.Bounds.X);
                if (cmp != 0)
                {
                    return cmp;
                }
                return a.Bounds.Y.CompareTo(b.Bounds.Y);
            });

            // Assign fallback display names after sorting by position.
            for (int i = 0; i < result.Count; i++)
            {
                if (string.IsNullOrEmpty(result[i].Name))
                {
                    result[i].Name = result[i].BuiltIn
                        ? "Built-in screen"
                        : "Display " + (i + 1);
                }
            }
        }
        catch
        {
            return new List<MonitorInfo>();
        }
        return result;
    }

    public static byte[] Capture()
    {
        try
        {
            uint pathCount;
            byte[] paths;
            uint modeCount;
            byte[] modes;
            if (!QueryActiveConfig(out pathCount, out paths, out modeCount, out modes))
            {
                return null;
            }

            int pBytes = (int)pathCount * PathSize;
            int mBytes = (int)modeCount * ModeSize;
            byte[] buf = new byte[8 + pBytes + mBytes];
            Buffer.BlockCopy(BitConverter.GetBytes((int)pathCount), 0, buf, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((int)modeCount), 0, buf, 4, 4);
            if (pBytes > 0)
            {
                Buffer.BlockCopy(paths, 0, buf, 8, pBytes);
            }
            if (mBytes > 0)
            {
                Buffer.BlockCopy(modes, 0, buf, 8 + pBytes, mBytes);
            }
            return buf;
        }
        catch
        {
            return null;
        }
    }

    public static bool Restore(byte[] layout)
    {
        try
        {
            if (layout == null || layout.Length < 8)
            {
                return false;
            }

            int pathCount = BitConverter.ToInt32(layout, 0);
            int modeCount = BitConverter.ToInt32(layout, 4);
            if (pathCount < 0 || modeCount < 0)
            {
                return false;
            }

            long expected = 8L + (long)pathCount * PathSize + (long)modeCount * ModeSize;
            if (layout.Length != expected)
            {
                return false;
            }

            int pBytes = pathCount * PathSize;
            int mBytes = modeCount * ModeSize;
            byte[] paths = new byte[pBytes];
            byte[] modes = new byte[mBytes];
            if (pBytes > 0)
            {
                Buffer.BlockCopy(layout, 8, paths, 0, pBytes);
            }
            if (mBytes > 0)
            {
                Buffer.BlockCopy(layout, 8 + pBytes, modes, 0, mBytes);
            }

            int rc = SetDisplayConfig(
                (uint)pathCount,
                paths,
                (uint)modeCount,
                modes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
            if (rc == 0)
            {
                return true;
            }

            rc = SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_TOPOLOGY_EXTEND);
            return rc == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool TurnOff(ICollection<string> offIds, string virtualAdapterName)
    {
        try
        {
            uint pathCount;
            byte[] paths;
            uint modeCount;
            byte[] modes;
            if (!QueryActiveConfig(out pathCount, out paths, out modeCount, out modes))
            {
                return false;
            }

            HashSet<string> offSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (offIds != null)
            {
                foreach (string id in offIds)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        offSet.Add(id);
                    }
                }
            }

            HashSet<string> virtualGdi = FindVirtualGdiNames(virtualAdapterName);
            List<int> keptPathOffsets = new List<int>();
            List<uint> keptSrcOldIndices = new List<uint>();
            List<Rectangle> keptRects = new List<Rectangle>();
            uint virtualSrcOldIdx = InvalidModeIdx;
            Size virtualSize = Size.Empty;

            for (int p = 0; p < (int)pathCount; p++)
            {
                int pathOff = p * PathSize;
                uint flags = BitConverter.ToUInt32(paths, pathOff + 68);
                if ((flags & PathFlagActive) == 0)
                {
                    continue;
                }

                string gdiName = GetSourceGdiName(paths, pathOff);
                bool isVirtual = !string.IsNullOrEmpty(gdiName) && virtualGdi.Contains(gdiName);
                uint srcModeIdx = GetSourceModeIndex(paths, pathOff, flags);

                if (isVirtual)
                {
                    Rectangle vRect;
                    if (srcModeIdx >= modeCount || !ReadSourceBounds(modes, (int)srcModeIdx * ModeSize, out vRect))
                    {
                        return false;
                    }
                    virtualSrcOldIdx = srcModeIdx;
                    virtualSize = new Size(vRect.Width, vRect.Height);
                    keptPathOffsets.Add(pathOff);
                    continue;
                }

                string friendly;
                string devPath;
                GetTargetNames(paths, pathOff, out friendly, out devPath);
                string id = !string.IsNullOrEmpty(devPath)
                    ? devPath
                    : FormatTargetFallbackId(paths, pathOff);
                if (offSet.Contains(id))
                {
                    continue;
                }

                Rectangle kRect;
                if (srcModeIdx >= modeCount || !ReadSourceBounds(modes, (int)srcModeIdx * ModeSize, out kRect))
                {
                    return false;
                }
                keptPathOffsets.Add(pathOff);
                keptSrcOldIndices.Add(srcModeIdx);
                keptRects.Add(kRect);
            }

            if (virtualSrcOldIdx == InvalidModeIdx)
            {
                return false;
            }

            Dictionary<uint, uint> modeMap = new Dictionary<uint, uint>();
            List<byte[]> newModesList = new List<byte[]>();
            byte[] newPaths = new byte[keptPathOffsets.Count * PathSize];

            for (int i = 0; i < keptPathOffsets.Count; i++)
            {
                int srcOff = keptPathOffsets[i];
                int dstOff = i * PathSize;
                Buffer.BlockCopy(paths, srcOff, newPaths, dstOff, PathSize);
                RemapPathModes(newPaths, dstOff, modes, modeCount, modeMap, newModesList);
            }

            byte[] newModes = new byte[newModesList.Count * ModeSize];
            for (int i = 0; i < newModesList.Count; i++)
            {
                Buffer.BlockCopy(newModesList[i], 0, newModes, i * ModeSize, ModeSize);
            }

            // Place virtual monitor at (0,0) and arrange kept monitors to its right.
            WriteSourcePosition(newModes, (int)modeMap[virtualSrcOldIdx] * ModeSize, 0, 0);
            Point[] arranged = Arrange(virtualSize, keptRects.ToArray());
            for (int i = 0; i < arranged.Length; i++)
            {
                int mOff = (int)modeMap[keptSrcOldIndices[i]] * ModeSize;
                WriteSourcePosition(newModes, mOff, arranged[i].X, arranged[i].Y);
            }

            int rc = SetDisplayConfig(
                (uint)keptPathOffsets.Count,
                newPaths,
                (uint)newModesList.Count,
                newModes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES);
            if (rc != 0)
            {
                return false;
            }

            return !AnyActive(offIds, virtualAdapterName);
        }
        catch
        {
            return false;
        }
    }

    public static bool AnyActive(ICollection<string> ids, string virtualAdapterName)
    {
        try
        {
            if (ids == null || ids.Count == 0)
            {
                return false;
            }

            HashSet<string> idSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in ids)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    idSet.Add(id);
                }
            }
            if (idSet.Count == 0)
            {
                return false;
            }

            List<MonitorInfo> active = Active(virtualAdapterName);
            for (int i = 0; i < active.Count; i++)
            {
                if (idSet.Contains(active[i].Id))
                {
                    return true;
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static Point[] Arrange(Size virtualSize, Rectangle[] kept)
    {
        if (kept == null || kept.Length == 0)
        {
            return new Point[0];
        }

        int minX = kept[0].X;
        int minY = kept[0].Y;
        for (int i = 1; i < kept.Length; i++)
        {
            if (kept[i].X < minX)
            {
                minX = kept[i].X;
            }
            if (kept[i].Y < minY)
            {
                minY = kept[i].Y;
            }
        }

        Point[] result = new Point[kept.Length];
        for (int i = 0; i < kept.Length; i++)
        {
            result[i] = new Point(
                virtualSize.Width + (kept[i].X - minX),
                kept[i].Y - minY);
        }
        return result;
    }

    private static bool QueryActiveConfig(out uint pathCount, out byte[] paths, out uint modeCount, out byte[] modes)
    {
        pathCount = 0;
        modeCount = 0;
        paths = null;
        modes = null;

        // Retry when display config changes between buffer sizing and query.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            int rc = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pathCount, out modeCount);
            if (rc != 0)
            {
                return false;
            }

            paths = new byte[(int)pathCount * PathSize];
            modes = new byte[(int)modeCount * ModeSize];
            rc = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (rc == 0)
            {
                return true;
            }
            if (rc != 122)
            {
                return false;
            }
        }
        return false;
    }

    private static HashSet<string> FindVirtualGdiNames(string virtualAdapterName)
    {
        HashSet<string> result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(virtualAdapterName))
        {
            return result;
        }

        byte[] dd = new byte[DisplayDeviceSize];
        byte[] cbBytes = BitConverter.GetBytes(DisplayDeviceSize);
        for (uint i = 0; i < 256; i++)
        {
            Array.Clear(dd, 0, dd.Length);
            Buffer.BlockCopy(cbBytes, 0, dd, 0, 4);
            if (!EnumDisplayDevices(null, i, dd, 0))
            {
                break;
            }

            string devString = ReadUtf16Z(dd, 68, 128);
            if (string.Equals(devString, virtualAdapterName, StringComparison.OrdinalIgnoreCase))
            {
                string devName = ReadUtf16Z(dd, 4, 32);
                if (!string.IsNullOrEmpty(devName))
                {
                    result.Add(devName);
                }
            }
        }
        return result;
    }

    private static string GetSourceGdiName(byte[] paths, int pathOff)
    {
        byte[] pkt = new byte[84];
        Buffer.BlockCopy(BitConverter.GetBytes(1), 0, pkt, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(84), 0, pkt, 4, 4);
        Buffer.BlockCopy(paths, pathOff, pkt, 8, 8);
        Buffer.BlockCopy(paths, pathOff + 8, pkt, 16, 4);
        if (DisplayConfigGetDeviceInfo(pkt) != 0)
        {
            return string.Empty;
        }
        return ReadUtf16Z(pkt, 20, 32);
    }

    private static void GetTargetNames(byte[] paths, int pathOff, out string friendlyName, out string devicePath)
    {
        friendlyName = string.Empty;
        devicePath = string.Empty;

        byte[] pkt = new byte[420];
        Buffer.BlockCopy(BitConverter.GetBytes(2), 0, pkt, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(420), 0, pkt, 4, 4);
        Buffer.BlockCopy(paths, pathOff + 20, pkt, 8, 8);
        Buffer.BlockCopy(paths, pathOff + 28, pkt, 16, 4);
        if (DisplayConfigGetDeviceInfo(pkt) != 0)
        {
            return;
        }

        friendlyName = ReadUtf16Z(pkt, 36, 64);
        devicePath = ReadUtf16Z(pkt, 164, 128);
    }

    private static string FormatTargetFallbackId(byte[] paths, int pathOff)
    {
        ulong adapter = BitConverter.ToUInt64(paths, pathOff + 20);
        uint targetId = BitConverter.ToUInt32(paths, pathOff + 28);
        return string.Format("{0:X16}:{1:X8}", adapter, targetId);
    }

    private static bool IsBuiltInTechnology(uint tech)
    {
        return tech == 0x80000000u || tech == 6u || tech == 11u || tech == 13u;
    }

    private static uint GetSourceModeIndex(byte[] paths, int pathOff, uint flags)
    {
        uint raw = BitConverter.ToUInt32(paths, pathOff + 12);
        if ((flags & PathFlagVirtualMode) != 0)
        {
            uint idx = (raw >> 16) & InvalidPackedIdx;
            return idx == InvalidPackedIdx ? InvalidModeIdx : idx;
        }
        return raw;
    }

    private static bool ReadSourceBounds(byte[] modes, int modeOff, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        int infoType = BitConverter.ToInt32(modes, modeOff);
        if (infoType != 1)
        {
            return false;
        }

        int width = BitConverter.ToInt32(modes, modeOff + 16);
        int height = BitConverter.ToInt32(modes, modeOff + 20);
        int x = BitConverter.ToInt32(modes, modeOff + 28);
        int y = BitConverter.ToInt32(modes, modeOff + 32);
        bounds = new Rectangle(x, y, width, height);
        return true;
    }

    private static void WriteSourcePosition(byte[] modes, int modeOff, int x, int y)
    {
        Buffer.BlockCopy(BitConverter.GetBytes(x), 0, modes, modeOff + 28, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(y), 0, modes, modeOff + 32, 4);
    }

    private static void RemapPathModes(
        byte[] newPaths,
        int pathOff,
        byte[] oldModes,
        uint modeCount,
        Dictionary<uint, uint> modeMap,
        List<byte[]> newModesList)
    {
        uint flags = BitConverter.ToUInt32(newPaths, pathOff + 68);
        uint rawSrc = BitConverter.ToUInt32(newPaths, pathOff + 12);
        uint rawTgt = BitConverter.ToUInt32(newPaths, pathOff + 32);

        if ((flags & PathFlagVirtualMode) != 0)
        {
            uint cloneGroup = rawSrc & InvalidPackedIdx;
            uint srcIdx = (rawSrc >> 16) & InvalidPackedIdx;
            if (srcIdx != InvalidPackedIdx && srcIdx < modeCount)
            {
                srcIdx = RemapMode(srcIdx, oldModes, modeMap, newModesList);
            }
            uint packedSrc = (srcIdx << 16) | cloneGroup;
            Buffer.BlockCopy(BitConverter.GetBytes(packedSrc), 0, newPaths, pathOff + 12, 4);

            uint desktopIdx = rawTgt & InvalidPackedIdx;
            uint tgtIdx = (rawTgt >> 16) & InvalidPackedIdx;
            if (desktopIdx != InvalidPackedIdx && desktopIdx < modeCount)
            {
                desktopIdx = RemapMode(desktopIdx, oldModes, modeMap, newModesList);
            }
            if (tgtIdx != InvalidPackedIdx && tgtIdx < modeCount)
            {
                tgtIdx = RemapMode(tgtIdx, oldModes, modeMap, newModesList);
            }
            uint packedTgt = (tgtIdx << 16) | desktopIdx;
            Buffer.BlockCopy(BitConverter.GetBytes(packedTgt), 0, newPaths, pathOff + 32, 4);
        }
        else
        {
            if (rawSrc != InvalidModeIdx && rawSrc < modeCount)
            {
                uint newSrc = RemapMode(rawSrc, oldModes, modeMap, newModesList);
                Buffer.BlockCopy(BitConverter.GetBytes(newSrc), 0, newPaths, pathOff + 12, 4);
            }
            if (rawTgt != InvalidModeIdx && rawTgt < modeCount)
            {
                uint newTgt = RemapMode(rawTgt, oldModes, modeMap, newModesList);
                Buffer.BlockCopy(BitConverter.GetBytes(newTgt), 0, newPaths, pathOff + 32, 4);
            }
        }
    }

    private static uint RemapMode(
        uint oldIdx,
        byte[] oldModes,
        Dictionary<uint, uint> modeMap,
        List<byte[]> newModesList)
    {
        uint newIdx;
        if (!modeMap.TryGetValue(oldIdx, out newIdx))
        {
            newIdx = (uint)newModesList.Count;
            modeMap[oldIdx] = newIdx;
            byte[] copy = new byte[ModeSize];
            Buffer.BlockCopy(oldModes, (int)oldIdx * ModeSize, copy, 0, ModeSize);
            newModesList.Add(copy);
        }
        return newIdx;
    }

    private static string ReadUtf16Z(byte[] buf, int offset, int maxChars)
    {
        string s = Encoding.Unicode.GetString(buf, offset, maxChars * 2);
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s.Substring(0, nul) : s;
    }
}
