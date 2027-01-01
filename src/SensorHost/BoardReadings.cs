using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GlassMonitor
{
    internal enum BoardOrigin { Library, Shared, Vendor }

    // Report-only labels. These never contain a hardware ID, WMI path or user-supplied text.
    internal enum BoardProbe { Unknown, Motherboard, SuperIO, EmbeddedController, Other, SharedLhm, SharedOhm, Asus, Lenovo, AsusDsts }
    internal enum FanRoute { Pending, Generic, AsusDesktop, AsusStatus, Lenovo }

    // Per chip and per update. A single bad voltage or stopped fan is not a bus failure.
    internal struct ChipSample
    {
        int saturated;
        bool core;

        public void Observe(string name, double volts)
        {
            // Full scale of an 8-bit 8 mV ADC, including rails reported with a 2:1 divider.
            const double full = 255 * 0.008;
            bool raw = Math.Abs(volts - full) < 0.00001;
            bool divided = Math.Abs(volts - 2 * full) < 0.00001;
            if (!raw && !divided) return;
            saturated++;
            if (raw && BoardReadings.IsCore(name)) core = true;
        }

        public bool Inaccessible { get { return core && saturated >= 3; } }
    }

    internal sealed class BoardRecovery
    {
        long next, nextGeneric;
        int failures, delay = 5;

        // Called once per sampling tick, using elapsed milliseconds.
        public bool Begin(long now, bool saturated, bool rejected, bool valid)
        {
            failures = rejected && !valid ? failures + 1 : 0;
            if (valid) delay = 5;
            if (valid || now < next || (!saturated && (failures < 2 || now < nextGeneric))) return false;
            failures = 0;
            nextGeneric = now + 60000;
            next = now + delay * 1000; // applies even when reopening throws
            delay = Math.Min(60, delay * 2);
            return true;
        }

        public void Recovered(long start, long end)
        {
            delay = 5;
            // If detection is expensive, favor the rest of the one-second sensor loop.
            next = end - start > 200 ? end + 10000 : start + 750;
        }
    }

    internal enum CoolingLayout { Desktop, Notebook, Compact }

    internal sealed class BoardReadings
    {
        sealed class Sample
        {
            public string Path, Name;
            public double Value;
            public bool Ambiguous, Firmware, Sense;
        }

        readonly SortedDictionary<int, Sample[]> slots = new SortedDictionary<int, Sample[]>();

        readonly CoolingLayout layout;
        readonly HashSet<string> present;
        public BoardReadings(CoolingLayout layout = CoolingLayout.Desktop, HashSet<string> present = null)
        {
            this.layout = layout;
            this.present = present;
        }

        internal static CoolingLayout Layout(int enclosure, CoolingLayout fallback)
        {
            switch (enclosure)
            {
                case 8: case 9: case 10: case 14: case 30: case 31: case 32:
                    return CoolingLayout.Notebook;
                case 13: case 15: case 34: case 35: case 36:
                    return CoolingLayout.Compact;
                default: return fallback;
            }
        }
        static bool Asus(string s)
        {
            return s.Equals("ASUS", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("ASUSTeK", StringComparison.OrdinalIgnoreCase) ||
                s.TrimEnd('.').Equals("ASUSTeK COMPUTER INC", StringComparison.OrdinalIgnoreCase);
        }

        // A matching vendor only permits the specific read-only capability
        // check for this chassis. Unknown vendors retain the generic path.
        internal static FanRoute Route(CoolingLayout layout, string system, string board)
        {
            system = (system ?? "").Trim();
            board = (board ?? "").Trim();
            if (system.Length == 0 && board.Length == 0) return FanRoute.Pending;
            if (layout != CoolingLayout.Desktop && system.Equals("LENOVO", StringComparison.OrdinalIgnoreCase))
                return FanRoute.Lenovo;
            if (Asus(system) || (Asus(board) && (layout == CoolingLayout.Desktop || system.Length == 0)))
                return layout == CoolingLayout.Desktop ? FanRoute.AsusDesktop : FanRoute.AsusStatus;
            if (system.Length == 0 && layout != CoolingLayout.Desktop) return FanRoute.Pending;
            return FanRoute.Generic;
        }

        static bool Usable(Sample s) { return s != null && !s.Ambiguous; }

        // On a laptop or compact machine an EC tachometer takes priority
        // over a generic channel. Never skip it just because the IDs overlap.
        int Winner(int slot, Sample[] sources)
        {
            var vendor = sources[(int)BoardOrigin.Vendor];
            if (slot != 0 && layout != CoolingLayout.Desktop && Usable(vendor) && vendor.Firmware)
                return (int)BoardOrigin.Vendor;
            for (int i = 0; i < sources.Length; i++)
                if (Usable(sources[i])) return i;
            return -1;
        }

        internal bool NeedsFirmware(string name, bool core)
        {
            int slot = Identify(name, core, layout);
            if (slot < 0) return false;
            Sample[] sources;
            if (!slots.TryGetValue(slot, out sources)) return true;
            int i = Winner(slot, sources);
            return i < 0 || (!core && layout != CoolingLayout.Desktop && i != (int)BoardOrigin.Vendor);
        }

        internal bool WaitingForVendorFan { get; private set; }
        internal bool HasVendorFan
        {
            get
            {
                foreach (var pair in slots)
                    if (pair.Key != 0 && !BoardSlots.IsPump(pair.Key) &&
                        Winner(pair.Key, pair.Value) == (int)BoardOrigin.Vendor) return true;
                return false;
            }
        }

        internal bool NeedsDesktopFans
        {
            get
            {
                if (layout != CoolingLayout.Desktop) return false;
                // A numbered bank may duplicate a set of named headers.
                foreach (var pair in slots)
                    if (pair.Key >= 701 && pair.Key <= 799) return true;
                return NeedsFirmware("CPU Fan", false) || NeedsFirmware("Chassis Fan", false);
            }
        }

        internal int MissingAsusFans
        {
            get
            {
                if (layout == CoolingLayout.Desktop) return 0;
                if (slots.Count == 0) return 7;
                return (NeedsFirmware("CPU Fan", false) ? 1 : 0) |
                       (NeedsFirmware("GPU Fan", false) ? 2 : 0) |
                       (NeedsFirmware("Fan 3", false) ? 4 : 0);
            }
        }
        public bool RejectedCore { get; private set; }
        public bool HasDirectCore
        {
            get { return slots.ContainsKey(0) && slots[0][0] != null && !slots[0][0].Ambiguous; }
        }

        static readonly Regex Separators = new Regex(@"[\s_#-]");
        static readonly Regex HeaderName = new Regex(@"^([A-Z]+)([1-9][0-9]?)?(?:SPEED)?(?:\(RPM\))?$");

        internal static bool IsCore(string name) { return Identify(name, true) == 0; }

        // Qualify the point of measurement, not just the existence of a regulator.
        // No generic VR VOUT, input rail, VID, SoC, GT or offset matches.
        internal static bool CoreSense(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 96) return false;
            switch (Separators.Replace(name.ToUpperInvariant(), ""))
            {
                case "VCORESENSE": case "VCORE(SENSE)": case "CPUVCORESENSE":
                case "VCCCORESENSE": case "CPUVCCCORESENSE":
                case "VRVOUT(VCORE)": case "VRVOUT(CPUVCORE)":
                case "CPUVCOREVRVOUT": case "VCORE(VRVOUT)": return true;
                default: return false;
            }
        }

        internal static string ProbeName(BoardProbe probe)
        {
            switch (probe)
            {
                case BoardProbe.Motherboard: return "Board.LHM.Motherboard";
                case BoardProbe.SuperIO: return "Board.LHM.SuperIO";
                case BoardProbe.EmbeddedController: return "Board.LHM.EmbeddedController";
                case BoardProbe.Other: return "Board.LHM.Other";
                case BoardProbe.SharedLhm: return "Board.Shared.LHM";
                case BoardProbe.SharedOhm: return "Board.Shared.OHM";
                case BoardProbe.Asus: return "Board.Vendor.aaHM";
                case BoardProbe.Lenovo: return "Board.Vendor.Lenovo";
                case BoardProbe.AsusDsts: return "Board.Vendor.ATKACPI";
                default: return "Board";
            }
        }

        internal static void FanSummary(BoardProbe probe, int fans, int filtered = 0, int errors = 0, int missing = 0)
        {
            if (!Diagnostics.Active) return;
            bool vendor = probe == BoardProbe.Asus;
            string result = fans > 0 ? "" : errors + missing > 0 ? " (partial scan)" :
                vendor ? " (no fan-like labels)" : " (no fan sensors exposed)";
            Diagnostics.Summary(ProbeName(probe) + (vendor ? " fan-like=" : " fans=") + fans +
                " filtered=" + filtered + " errors=" + errors + " missing=" + missing + result);
        }

        internal static bool FanLike(string name)
        {
            return name != null && (name.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("pump", StringComparison.OrdinalIgnoreCase) >= 0 || Identify(name, false) > 0);
        }

        // Only explicit positions on the same measured channel qualify. Do not
        // infer a location from an ordinal, RPM, or unrelated SMBIOS records.
        static readonly Regex Positioned = new Regex(
            @"^(LEFT|MID|MIDDLE|CENTER|CENTRE|RIGHT)?(CPU|GPU|SYSTEM|SYS|PSU|SSD|AUX|MEMORY|MEM|DIMM|RAM)?FAN(LEFT|MID|MIDDLE|CENTER|CENTRE|RIGHT)?$");

        static int Identify(string name, bool voltage, CoolingLayout layout = CoolingLayout.Desktop)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 96) return -1;
            string key = Separators.Replace(name.ToUpperInvariant(), "");
            if (voltage)
                return key == "VCORE" || key == "CPUVCORE" || key == "CPUCOREVOLTAGE" ||
                       key == "VCOREVOLTAGE" || key == "CPUVCOREVOLTAGE" ||
                       key == "VOLTAGEVCORE" || key == "CPUVOLTAGE(VCORE)" || CoreSense(name) ? 0 : -1;

            if (key.EndsWith("(RPM)", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 5);
            else if (key.EndsWith("RPM", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 3);
            if (key.EndsWith("FANSPEED", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 5);
            if (key == "WPUMP+") key = "WPUMP";
            // Some firmware names contain both a role and a physical position.
            var pos = Positioned.Match(key.Replace("(", "").Replace(")", ""));
            if (pos.Success && (pos.Groups[1].Success || pos.Groups[3].Success))
            {
                if (pos.Groups[1].Success && pos.Groups[3].Success) return -1;
                string side = pos.Groups[1].Value + pos.Groups[3].Value;
                if (layout == CoolingLayout.Notebook)
                    return side == "LEFT" ? 801 : side == "RIGHT" ? 821 : 811;
                if (pos.Groups[2].Success) key = pos.Groups[2].Value + "FAN";
                else return side == "LEFT" ? 801 : side == "RIGHT" ? 821 : 811;
            }

            var match = HeaderName.Match(key);
            if (!match.Success) return -1;
            int n = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 1;
            string kind = match.Groups[1].Value;
            if (kind.EndsWith("SPEED", StringComparison.Ordinal)) kind = kind.Substring(0, kind.Length - 5);
            switch (kind)
            {
                case "FAN": return 700 + n;
                case "CPUFAN": return layout == CoolingLayout.Desktop ? 100 + n : n < 10 ? 880 + n : -1;
                case "CPUOPT": case "CPUOPTFAN": return 200 + n;
                case "SYSFAN": case "SYSTEMFAN": case "CHAFAN": case "CHASSISFAN": case "CASEFAN":
                    return layout == CoolingLayout.Desktop ? 300 + n : n < 10 ? 830 + n : -1;
                case "PSUFAN": case "POWERSUPPLYFAN": return n < 10 ? 840 + n : -1;
                case "SSDFAN": return n < 10 ? 850 + n : -1;
                case "AUXFAN": case "AUXILIARYFAN": return n < 10 ? 860 + n : -1;
                case "GPUFAN": return n < 10 ? 870 + n : -1;
                case "MEMORYFAN": case "MEMFAN": case "DIMMFAN": case "RAMFAN": return n < 10 ? 890 + n : -1;
                case "AIOPUMP": case "AIOPUMPFAN": return 400 + n;
                case "PUMP": case "PUMPFAN": return 500 + n;
                case "WPUMP": case "WATERPUMP": return 600 + n;
                default: return -1;
            }
        }

        // One winner per logical header. Never deduplicate by matching speeds.
        public void Add(BoardOrigin origin, string path, string name, bool voltage, double value,
            BoardProbe probe = BoardProbe.Unknown, int index = -1)
        {
            if (string.IsNullOrEmpty(path)) { Diagnostics.Note("Board: missing identifier"); return; }
            bool vendorVolts = origin == BoardOrigin.Vendor && voltage;
            bool mv = vendorVolts && name != null && name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase);
            bool volts = vendorVolts && name != null && name.EndsWith(" (V)", StringComparison.OrdinalIgnoreCase);
            string label = mv || volts ? name.Substring(0, name.Length - (mv ? 5 : 4)) : name;
            int slot = Identify(label, voltage, layout);
            // Untyped COM rows require an explicit tachometer unit for new channels.
            if (probe == BoardProbe.Asus && slot >= 701 && !name.EndsWith("(RPM)", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith(" RPM", StringComparison.OrdinalIgnoreCase))
            {
                int header = Identify(name, false);
                if (header < 1 || header >= 400) slot = -1;
            }
            if (Diagnostics.Active)
            {
                int mapped = slot;
                if (origin != BoardOrigin.Vendor || voltage || FanLike(name))
                {
                    string tag = probe == BoardProbe.Unknown ? "Board." + origin : ProbeName(probe);
                    string reason = mapped < 0 ? "not mapped" :
                        double.IsNaN(value) ? "missing or stale; rejected" :
                        vendorVolts && !mv && !volts ? "unconfirmed voltage unit; rejected" :
                        (voltage ? !BoardSlots.ValidCore(mv ? value / 1000 : value) : !(value >= 0 && value < 30000)) ?
                        "out of range; rejected" : "candidate slot=" + mapped;
                    Diagnostics.Raw(tag + (index < 0 ? "" : "." + index), name, value,
                        mv ? "mV" : voltage ? "V" : origin == BoardOrigin.Vendor && mapped < 0 ? "raw" : "rpm", reason);
                }
            }
            if (vendorVolts && !mv && !volts) return;
            if (mv) value /= 1000;
            if (slot < 0) return;
            if (voltage ? !BoardSlots.ValidCore(value) : !(value >= 0 && value < 30000))
            {
                if (voltage && origin == BoardOrigin.Library) RejectedCore = true;
                return;
            }
            bool firmware = probe == BoardProbe.AsusDsts || probe == BoardProbe.Lenovo;
            // A published OEM tachometer was already presence-checked. For
            // generic headers, require a positive sample on this path first.
            // Pumps retain their own UI-side presence rule and raw diagnostics.
            if (!voltage && !firmware && !BoardSlots.IsPump(slot) && present != null)
            {
                if (value > 0) present.Add(path);
                else if (!present.Contains(path))
                {
                    if (probe == BoardProbe.Asus) WaitingForVendorFan = true;
                    Diagnostics.Note("Board: unconfirmed initial zero ignored; allow alternate source");
                    return;
                }
            }
            Sample[] sources;
            if (!slots.TryGetValue(slot, out sources)) slots.Add(slot, sources = new Sample[3]);
            var old = sources[(int)origin];
            if (firmware && old != null && !old.Firmware)
            {
                if (!old.Ambiguous) return;
                old = null;
            }
            // A second, explicitly labelled sense/output channel must not
            // make a previously valid Vcore disappear. Never average rails.
            bool sense = voltage && CoreSense(label);
            if (voltage && old != null && old.Sense != sense)
            {
                if (sense) return;
                old = null;
            }
            if (old != null)
            {
                if (Diagnostics.Active) Diagnostics.Note("Board: " + origin + " slot=" + slot +
                    (old.Path == path ? " duplicate ignored" : " conflicting paths; ambiguous"));
                if (old.Path != path) old.Ambiguous = true;
                return;
            }
            sources[(int)origin] = new Sample { Name = name, Path = path, Value = value, Firmware = firmware, Sense = sense };
        }

        public void Append(List<SensorEntry> entries, DateTime utc, bool trace)
        {
            int anonymous = 0, firmware = 0;
            if (layout != CoolingLayout.Desktop)
                foreach (var pair in slots)
                {
                    int winner = Winner(pair.Key, pair.Value);
                    if (winner < 0) continue;
                    if (pair.Key >= 701 && pair.Key <= 799 && Usable(pair.Value[(int)BoardOrigin.Library])) anonymous++;
                    if (pair.Value[winner].Firmware) firmware++;
                }
            foreach (var pair in slots)
            {
                if (entries.Count >= SensorProtocol.MaxEntries) { Diagnostics.Note("Board: frame full"); break; }
                int i = Winner(pair.Key, pair.Value);
                if (i < 0) continue;
                if (i == 0 && pair.Key >= 701 && pair.Key <= 799 && anonymous > 0 && firmware >= anonymous)
                {
                    Diagnostics.Note("Board: anonymous bank hidden; firmware bank covers it");
                    continue;
                }
                var sample = pair.Value[i];
                bool volts = pair.Key == 0;
                if (volts && entries.Exists(e => e.Metric == Metric.CpuVoltage && e.Reading.Valid))
                {
                    Diagnostics.Note("Board voltage skipped: preferred CPU source valid");
                    continue;
                }
                ushort instance = (ushort)(volts ? BoardSlots.Vcore + i : i * BoardSlots.Stride + pair.Key);
                entries.Add(new SensorEntry(volts ? Metric.CpuVoltage : Metric.FanSpeed, instance,
                    new Reading(sample.Value, volts ? Unit.Volts : Unit.Rpm, Source.SensorHost, utc)));
                if (Diagnostics.Active)
                {
                    Diagnostics.Note("Board selected: " + (BoardOrigin)i + " slot=" + pair.Key);
                    if (volts) Diagnostics.Summary("Vcore source=" + (BoardOrigin)i +
                        " channel=" + Diagnostics.SafeName(sample.Name) + " V=" +
                        sample.Value.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
                    if (BoardSlots.IsPump(pair.Key) && sample.Value == 0)
                        Diagnostics.Note("Board: pump 0 rpm published; widget requires prior positive RPM");
                    for (int j = 0; j < pair.Value.Length; j++)
                        if (j != i && Usable(pair.Value[j]))
                            Diagnostics.Note("Board: " + (BoardOrigin)j + " slot=" + pair.Key + " lower priority");
                }
                if (trace) Console.WriteLine("{0} | {1} | {2} | {3} | slot={4}", (BoardOrigin)i,
                    sample.Path, sample.Name, sample.Value, instance);
            }
        }
    }
}
