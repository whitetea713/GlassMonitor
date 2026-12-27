using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace GlassMonitor
{
    internal enum Metric : ushort { CpuTemperature = 1, CpuPower = 2, CpuVoltage = 3, GpuVoltage = 4, FanSpeed = 5 }
    internal enum LinkState { Offline, Ready, Busy, Incompatible, Invalid, Expired, Denied, Initializing }

    internal struct SensorEntry
    {
        public readonly Metric Metric;
        public readonly ushort Instance;
        public readonly Reading Reading;

        public SensorEntry(Metric metric, ushort instance, Reading reading)
        {
            Metric = metric;
            Instance = instance;
            Reading = reading;
        }
    }

    internal sealed class SensorSnapshot
    {
        public readonly LinkState State;
        public readonly SensorEntry[] Entries;
        static readonly SensorEntry[] Empty = new SensorEntry[0];

        public SensorSnapshot(LinkState state, SensorEntry[] entries = null)
        {
            State = state;
            Entries = state == LinkState.Ready && entries != null ? entries : Empty;
        }

        // Never replace good local data with a missing, stale or mismatched value.
        public Reading Resolve(Metric metric, ushort instance, Reading basic, DateTime now)
        {
            foreach (var entry in Entries)
                if (entry.Metric == metric && entry.Instance == instance &&
                    entry.Reading.Unit == basic.Unit && entry.Reading.At(now).Valid)
                    return entry.Reading;
            return basic.At(now);
        }
    }

    // Local is scoped by Windows. The explicit SID/session suffix also separates users and tests.
    internal sealed class SensorChannel
    {
        public readonly SecurityIdentifier Owner;
        public readonly string Name;
        public readonly bool Simulated;
        public string Pulse { get { return Name + ".Client"; } }
        public string Gate { get { return Name + ".Gate"; } }

        public string Gpu(int pci) { return Name + ".GPU." + pci.ToString("X4"); }

        public SensorChannel(Guid testId, bool hardwareProbe = false)
        {
            if (hardwareProbe && testId == Guid.Empty) throw new ArgumentException("Missing probe ID");
            using (var user = WindowsIdentity.GetCurrent()) Owner = user.User;
            Simulated = testId != Guid.Empty && !hardwareProbe;
            using (var process = Process.GetCurrentProcess())
                Name = @"Local\GlassMonitor.SensorHost." + Owner.Value + "." + process.SessionId +
                       (hardwareProbe ? ".Probe." + testId.ToString("N") : Simulated ? ".Test." + testId.ToString("N") : ".Live");
        }
    }

    internal static class SensorProtocol
    {
        internal const uint Magic = 0x48534D47; // GMSH, little endian
        internal const ushort Version = 1;
        internal const int Header = 24, Record = 16, MaxEntries = 64;
        internal const int Capacity = Header + MaxEntries * Record;

        static bool ValidRecord(Metric metric, Reading value, bool simulated)
        {
            if (value.Source != (simulated ? Source.Simulated : Source.SensorHost)) return false;
            if ((uint)value.Status > (uint)Status.Stale) return false;
            if (!value.Valid && !double.IsNaN(value.Value)) return false;
            switch (metric)
            {
                case Metric.CpuTemperature: return value.Unit == Unit.Celsius;
                case Metric.CpuPower: return value.Unit == Unit.Watts;
                case Metric.CpuVoltage:
                case Metric.GpuVoltage: return value.Unit == Unit.Volts;
                case Metric.FanSpeed: return value.Unit == Unit.Rpm && (!value.Valid || value.Value >= 0);
                default: return false;
            }
        }

        static uint Key(Metric metric, ushort instance) { return ((uint)metric << 16) | instance; }

        public static byte[] Encode(DateTime utc, bool simulated, params SensorEntry[] entries)
        {
            if (utc.Kind != DateTimeKind.Utc || utc.Ticks == 0 || entries.Length > MaxEntries)
                throw new ArgumentException("Invalid timestamp or entry count.");
            var bytes = new byte[Header + Record * entries.Length];
            var keys = new HashSet<uint>();
            using (var w = new BinaryWriter(new MemoryStream(bytes)))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write((ushort)(simulated ? 1 : 0));
                w.Write(bytes.Length);
                w.Write(entries.Length);
                w.Write(utc.Ticks);
                foreach (var entry in entries)
                {
                    var r = entry.Reading;
                    if (r.TimestampUtc != utc || r.TimestampUtc.Kind != DateTimeKind.Utc ||
                        !ValidRecord(entry.Metric, r, simulated) || !keys.Add(Key(entry.Metric, entry.Instance)))
                        throw new ArgumentException("Invalid or duplicate sensor entry.");
                    w.Write((ushort)entry.Metric);
                    w.Write(entry.Instance);
                    w.Write((byte)r.Unit);
                    w.Write((byte)r.Status);
                    w.Write((byte)r.Source);
                    w.Write((byte)0);
                    w.Write(r.Value);
                }
            }
            return bytes;
        }

        public static SensorSnapshot Decode(byte[] bytes, bool simulated, DateTime now)
        {
            var invalid = new SensorSnapshot(LinkState.Invalid);
            if (now.Kind != DateTimeKind.Utc || bytes == null || bytes.Length < Header || bytes.Length > Capacity)
                return invalid;
            using (var reader = new BinaryReader(new MemoryStream(bytes, false)))
            {
                uint magic = reader.ReadUInt32();
                if (magic != Magic)
                {
                    // A new mapping is entirely zero until its first committed sample.
                    if (magic == 0 && bytes.Length == Capacity && Array.TrueForAll(bytes, b => b == 0))
                        return new SensorSnapshot(LinkState.Initializing);
                    return invalid;
                }
                if (reader.ReadUInt16() != Version) return new SensorSnapshot(LinkState.Incompatible);
                if (reader.ReadUInt16() != (simulated ? 1 : 0)) return invalid;
                int length = reader.ReadInt32(), count = reader.ReadInt32();
                if (count < 0 || count > MaxEntries || length != Header + count * Record || length > bytes.Length)
                    return invalid;
                long ticks = reader.ReadInt64();
                if (ticks <= 0 || ticks > now.Ticks) return invalid;
                var utc = new DateTime(ticks, DateTimeKind.Utc);
                if (now - utc > Reading.Lifetime) return new SensorSnapshot(LinkState.Expired);

                var entries = new SensorEntry[count];
                var keys = new HashSet<uint>();
                for (int i = 0; i < count; i++)
                {
                    var metric = (Metric)reader.ReadUInt16();
                    ushort instance = reader.ReadUInt16();
                    var unit = (Unit)reader.ReadByte();
                    var status = (Status)reader.ReadByte();
                    var source = (Source)reader.ReadByte();
                    if (reader.ReadByte() != 0 || !keys.Add(Key(metric, instance))) return invalid;
                    double n = reader.ReadDouble();
                    if (status == Status.Valid ? double.IsNaN(n) || double.IsInfinity(n) : !double.IsNaN(n))
                        return invalid;
                    var value = new Reading(n, unit, source, utc, status);
                    if (!ValidRecord(metric, value, simulated)) return invalid;
                    entries[i] = new SensorEntry(metric, instance, value);
                }
                return new SensorSnapshot(LinkState.Ready, entries);
            }
        }
    }
}
