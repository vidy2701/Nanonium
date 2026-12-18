// Nanonium Launcher: what this PC has, read from Windows itself (registry and two kernel calls, nothing
// installed), and what that means for Nanonium. Suggestions are only applied when the player presses Apply.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Nanonium
{
    public class Check
    {
        public int Level;       // 0 good, 1 worth knowing, 2 a problem
        public string Title;
        public string Detail;
    }

    public class PcInfo
    {
        public string Gpu = "";
        public string Vendor = "";       // AMD, NVIDIA, Intel or ""
        public long VramMB;
        public string Driver = "";
        public string Adrenalin = "";
        public string Cpu = "";
        public int Threads;
        public long RamMB;
        public int WinBuild;
        public string WinName = "";
        public bool Avx2;
        public long FreeGB;
        public string Screen = "";

        [StructLayout(LayoutKind.Sequential)]
        class MemoryStatus
        {
            public uint Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
            public uint Load;
            public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus m);
        [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(uint feature);

        static string S(RegistryKey k, string name) { var v = k == null ? null : k.GetValue(name); return v == null ? "" : v.ToString(); }

        public static PcInfo Read(Install install)
        {
            var p = new PcInfo();
            try
            {
                // Graphics: the adapter with the most memory among the real cards (an iGPU reports little).
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames().Where(x => x.All(char.IsDigit)))
                            using (var s = k.OpenSubKey(n))
                            {
                                if (s == null) continue;
                                string desc = S(s, "DriverDesc");
                                if (desc.Length == 0 || desc.Contains("Microsoft") || desc.Contains("Virtual")) continue;
                                long mem = 0;
                                var q = s.GetValue("HardwareInformation.qwMemorySize");
                                if (q is long) mem = (long)q;
                                else if (q is byte[] && ((byte[])q).Length >= 8) mem = BitConverter.ToInt64((byte[])q, 0);
                                if (mem == 0)
                                {
                                    var m = s.GetValue("HardwareInformation.MemorySize");
                                    if (m is int) mem = (uint)(int)m;
                                    else if (m is byte[] && ((byte[])m).Length >= 4) mem = BitConverter.ToUInt32((byte[])m, 0);
                                }
                                long mb = mem / (1024 * 1024);
                                if (mb <= p.VramMB) continue;
                                p.VramMB = mb;
                                p.Gpu = desc.Replace("AMD ", "").Replace("(TM)", "").Trim();
                                p.Vendor = desc.Contains("Radeon") || desc.Contains("AMD") ? "AMD" : desc.Contains("NVIDIA") ? "NVIDIA" : desc.Contains("Intel") ? "Intel" : "";
                                p.Driver = S(s, "DriverVersion");
                                p.Adrenalin = S(s, "RadeonSoftwareVersion");
                            }
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    p.Cpu = S(k, "ProcessorNameString").Trim();
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b; int.TryParse(S(k, "CurrentBuild"), out b); p.WinBuild = b;
                    p.WinName = (b >= 22000 ? "Windows 11 " : "Windows 10 ") + S(k, "DisplayVersion");
                }
            }
            catch { }
            p.Threads = Environment.ProcessorCount;
            try { var m = new MemoryStatus(); if (GlobalMemoryStatusEx(m)) p.RamMB = (long)(m.TotalPhys / (1024 * 1024)); } catch { }
            try { p.Avx2 = IsProcessorFeaturePresent(40); } catch { }   // PF_AVX2_INSTRUCTIONS_AVAILABLE
            try { p.FreeGB = new DriveInfo(Path.GetPathRoot(install.Root)).AvailableFreeSpace / (1024L * 1024 * 1024); } catch { }
            try { p.Screen = ((int)System.Windows.SystemParameters.PrimaryScreenWidth) + " x " + ((int)System.Windows.SystemParameters.PrimaryScreenHeight) + " (scaled)"; } catch { }
            return p;
        }

        public static string GB(long mb) { return (mb / 1024.0).ToString(mb % 1024 == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " GB"; }

        public bool Radeon { get { return Vendor == "AMD"; } }

        // What Nanonium makes of this PC, worst first.
        public List<Check> Checks()
        {
            var l = new List<Check>();
            if (Radeon) l.Add(new Check { Level = 0, Title = "Radeon card", Detail = Gpu + ". Nanonium is tuned and measured on Radeon." });
            else if (Vendor.Length > 0) l.Add(new Check { Level = 1, Title = Vendor + " card", Detail = Gpu + ". It should run (the Radeon-only changes switch themselves off), but nothing is tuned or measured for it yet. A benchmark issue from you would be the first." });
            else l.Add(new Check { Level = 2, Title = "No graphics card found", Detail = "Windows did not name a Radeon, GeForce or Arc card." });

            if (VramMB >= 15 * 1024) l.Add(new Check { Level = 0, Title = GB(VramMB) + " of video memory", Detail = "Enough for Series X mode." });
            else if (VramMB >= 11 * 1024) l.Add(new Check { Level = 1, Title = GB(VramMB) + " of video memory", Detail = "Series S mode is the safer choice: Series X can fill the card in busy streets." });
            else if (VramMB > 0) l.Add(new Check { Level = 2, Title = GB(VramMB) + " of video memory", Detail = "Use Series S mode. Under 12 GB is untested, so expect blurry textures or a crash in Series X." });

            if (RamMB >= 30 * 1024) l.Add(new Check { Level = 0, Title = GB(RamMB) + " of RAM", Detail = "What Nanonium is tested with." });
            else if (RamMB >= 15 * 1024) l.Add(new Check { Level = 1, Title = GB(RamMB) + " of RAM", Detail = "Tight. Close other programs while playing and let Windows manage the page file on a fast drive. If the game closes after a few minutes, memory is the first suspect." });
            else if (RamMB > 0) l.Add(new Check { Level = 2, Title = GB(RamMB) + " of RAM", Detail = "Less than the game needs. Expect it to close." });

            if (WinBuild >= 26200) l.Add(new Check { Level = 0, Title = WinName.Trim(), Detail = "The real compute queue is on (45.9 vs 43.0 fps on 25H2)." });
            else if (WinBuild > 0) l.Add(new Check { Level = 1, Title = WinName.Trim(), Detail = "The real compute queue stays off here: it was slower on 23H2 (36.8 vs 38.3 fps). Windows 11 25H2 or later turns it on." });

            l.Add(Avx2 ? new Check { Level = 0, Title = "Processor", Detail = Cpu + ", " + Threads + " threads, AVX2." }
                       : new Check { Level = 2, Title = "Processor without AVX2", Detail = Cpu + ". The layer needs AVX2." });

            if (FreeGB > 0) l.Add(FreeGB >= 20 ? new Check { Level = 0, Title = FreeGB + " GB free", Detail = "On the drive with Nanonium. The shader cache takes a few GB." }
                                               : new Check { Level = 1, Title = "Only " + FreeGB + " GB free", Detail = "The shader cache and save copies need room. Free up some space on this drive." });
            return l.OrderByDescending(c => c.Level).ToList();
        }

        // The suggested start: Series S under 15 GB or off Radeon, pacing even at the game's own target.
        public bool SuggestSeriesS { get { return VramMB > 0 && (VramMB < 15 * 1024 || !Radeon); } }

        public string Summary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Graphics   " + Gpu + " (" + GB(VramMB) + "), driver " + Driver + (Adrenalin.Length > 0 ? ", Adrenalin " + Adrenalin : ""));
            sb.AppendLine("Processor  " + Cpu + ", " + Threads + " threads" + (Avx2 ? ", AVX2" : ", no AVX2"));
            sb.AppendLine("Memory     " + GB(RamMB));
            sb.AppendLine("Windows    " + WinName.Trim() + " (build " + WinBuild + ")");
            sb.AppendLine("Screen     " + Screen);
            sb.AppendLine("Free disk  " + FreeGB + " GB");
            return sb.ToString();
        }
    }
}
