using System;

namespace GlassMonitor
{
    internal enum Unit { Percent = 0, GHz = 1, GiB = 2, Celsius = 3, Watts = 4, Rpm = 5, Volts = 6 }
    internal enum Source { Windows = 0, Pdh = 1, DxCore = 2, Nvml = 3, SensorHost = 4, Simulated = 5 }
    internal enum Status { Unavailable = 0, Valid = 1, Sleeping = 2, Stale = 3 }

    // Retain the acquisition time even when the latest value has expired.
    internal struct Reading
    {
        internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);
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
            if (!Valid || (now >= TimestampUtc && now - TimestampUtc <= Lifetime))
                return this;
            return new Reading(double.NaN, Unit, Source, TimestampUtc, Status.Stale);
        }
    }

    // One timestamp per batch. Neither the collector nor the model formats text for WPF.
    internal interface ICollector<T>
    {
        T Collect(DateTime utc);
    }
}
