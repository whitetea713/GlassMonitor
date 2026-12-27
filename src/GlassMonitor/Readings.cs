using System;

namespace GlassMonitor
{
    internal enum Unit { Percent, GHz, GiB, Celsius, Watts, Rpm, Volts }
    internal enum Source { Windows, Pdh, DxCore, Nvml }
    internal enum Status { Unavailable, Valid, Sleeping, Stale }

    // Retain the acquisition time even when the latest value has expired.
    internal struct Reading
    {
        public readonly double Value;
        public readonly Unit Unit;
        public readonly Source Source;
        public readonly Status Status;
        public readonly DateTime TimestampUtc;

        public Reading(double value, Unit unit, Source source, DateTime utc, Status status = Status.Valid)
        {
            if (status == Status.Valid && (double.IsNaN(value) || double.IsInfinity(value)))
                status = Status.Unavailable;

            Value = status == Status.Valid ? value : double.NaN;
            Unit = unit;
            Source = source;
            TimestampUtc = utc;
            Status = status;
        }

        public bool Valid { get { return Status == Status.Valid; } }

        public Reading At(DateTime now)
        {
            if (!Valid || (now >= TimestampUtc && now - TimestampUtc <= TimeSpan.FromSeconds(5)))
                return this;
            return new Reading(double.NaN, Unit, Source, TimestampUtc, Status.Stale);
        }
    }

    // One timestamp per batch. Neither the collector nor the model formats text for WPF.
    internal interface ICollector<T>
    {
        T Collect(DateTime utc);
    }

    internal sealed class SystemSample
    {
        public Reading Cpu { get; set; }
        public Reading Clock { get; set; }
        public Reading MemoryUsed { get; set; }
        public Reading MemoryTotal { get; set; }
        public Reading[] Processors { get; set; }
    }
}
