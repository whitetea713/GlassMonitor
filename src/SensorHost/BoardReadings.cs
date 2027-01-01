using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GlassMonitor
{
    internal enum BoardOrigin { Library, Shared, Vendor }

    // Report-only labels. These never contain a hardware ID, WMI path or user-supplied text.
    internal enum BoardProbe { Unknown, Motherboard, SuperIO, EmbeddedController, Other, SharedLhm, SharedOhm, Asus }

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

    internal sealed class BoardReadings
    {
        sealed class Sample
        {
            public string Path, Name;
            public double Value;
            public bool Ambiguous;
        }

        readonly SortedDictionary<int, Sample[]> slots = new SortedDictionary<int, Sample[]>();

        public bool RejectedCore { get; private set; }
        public bool HasDirectCore
        {
            get { return slots.ContainsKey(0) && slots[0][0] != null && !slots[0][0].Ambiguous; }
        }

        static readonly Regex Separators = new Regex(@"[\s_#-]");
        static readonly Regex HeaderName = new Regex(@"^([A-Z]+)([1-9][0-9]?)?(?:SPEED)?(?:\(RPM\))?$");

        internal static bool IsCore(string name) { return Identify(name, true) == 0; }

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

        static int Identify(string name, bool voltage)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 96) return -1;
            string key = Separators.Replace(name.ToUpperInvariant(), "");
            if (voltage) return key == "VCORE" || key == "CPUVCORE" || key == "CPUCOREVOLTAGE" ? 0 : -1;
            if (key == "WPUMP+") key = "WPUMP";
            var match = HeaderName.Match(key);
            if (!match.Success) return -1;
            int n = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 1;
            string kind = match.Groups[1].Value;
            if (kind.EndsWith("SPEED", StringComparison.Ordinal)) kind = kind.Substring(0, kind.Length - 5);
            switch (kind)
            {
                case "CPUFAN": return 100 + n;
                case "CPUOPT": case "CPUOPTFAN": return 200 + n;
                case "CHAFAN": case "CHASSISFAN": case "SYSFAN": case "SYSTEMFAN": case "CASEFAN": return 300 + n;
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
            if (Diagnostics.Active)
            {
                bool mv = origin == BoardOrigin.Vendor && voltage && name != null && name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase);
                int mapped = Identify(mv ? name.Substring(0, name.Length - 5) : name, voltage);
                if (origin != BoardOrigin.Vendor || voltage || FanLike(name))
                {
                    string tag = probe == BoardProbe.Unknown ? "Board." + origin : ProbeName(probe);
                    string reason = mapped < 0 ? "not mapped" :
                        double.IsNaN(value) ? "missing or stale; rejected" :
                        voltage && origin == BoardOrigin.Vendor && !mv ? "unconfirmed voltage unit; rejected" :
                        (voltage ? !BoardSlots.ValidCore(mv ? value / 1000 : value) : !(value >= 0 && value < 30000)) ?
                        "out of range; rejected" : "candidate slot=" + mapped;
                    Diagnostics.Raw(tag + (index < 0 ? "" : "." + index), name, value,
                        mv ? "mV" : voltage ? "V" : origin == BoardOrigin.Vendor && mapped < 0 ? "raw" : "rpm", reason);
                }
            }
            if (voltage && origin == BoardOrigin.Vendor)
            {
                // Do not infer vendor voltage units or treat VRM input as Vcore.
                if (name == null || !name.EndsWith(" (mV)", StringComparison.OrdinalIgnoreCase)) return;
                name = name.Substring(0, name.Length - 5);
                value /= 1000;
            }
            int slot = Identify(name, voltage);
            if (slot < 0) return;
            if (voltage ? !BoardSlots.ValidCore(value) : !(value >= 0 && value < 30000))
            {
                if (voltage && origin == BoardOrigin.Library) RejectedCore = true;
                return;
            }
            Sample[] sources;
            if (!slots.TryGetValue(slot, out sources)) slots.Add(slot, sources = new Sample[3]);
            var old = sources[(int)origin];
            if (old != null)
            {
                if (Diagnostics.Active) Diagnostics.Note("Board: " + origin + " slot=" + slot +
                    (old.Path == path ? " duplicate ignored" : " conflicting paths; ambiguous"));
                if (old.Path != path) old.Ambiguous = true;
                return;
            }
            sources[(int)origin] = new Sample { Name = name, Path = path, Value = value };
        }

        public void Append(List<SensorEntry> entries, DateTime utc, bool trace)
        {
            foreach (var pair in slots)
            {
                if (entries.Count >= SensorProtocol.MaxEntries) { Diagnostics.Note("Board: frame full"); break; }
                for (int i = 0; i < pair.Value.Length; i++)
                {
                    var sample = pair.Value[i];
                    if (sample == null || sample.Ambiguous) continue;
                    bool volts = pair.Key == 0;
                    if (volts && entries.Exists(e => e.Metric == Metric.CpuVoltage && e.Reading.Valid))
                    {
                        Diagnostics.Note("Board voltage skipped: preferred CPU source valid");
                        break;
                    }
                    ushort instance = (ushort)(volts ? BoardSlots.Vcore + i : i * BoardSlots.Stride + pair.Key);
                    entries.Add(new SensorEntry(volts ? Metric.CpuVoltage : Metric.FanSpeed, instance,
                        new Reading(sample.Value, volts ? Unit.Volts : Unit.Rpm, Source.SensorHost, utc)));
                    if (Diagnostics.Active)
                    {
                        Diagnostics.Note("Board selected: " + (BoardOrigin)i + " slot=" + pair.Key);
                        if (pair.Key >= 400 && sample.Value == 0)
                            Diagnostics.Note("Board: pump 0 rpm published; widget requires prior positive RPM");
                        for (int j = i + 1; j < pair.Value.Length; j++)
                            if (pair.Value[j] != null && !pair.Value[j].Ambiguous)
                                Diagnostics.Note("Board: " + (BoardOrigin)j + " slot=" + pair.Key + " lower priority");
                    }
                    if (trace) Console.WriteLine("{0} | {1} | {2} | {3} | slot={4}", (BoardOrigin)i,
                        sample.Path, sample.Name, sample.Value, instance);
                    break;
                }
            }
        }
    }
}
