using System;

namespace GlassMonitor
{
    internal enum GpuActivity { Unknown, Active, Standby, Sleeping }

    internal sealed class GpuFrame
    {
        public Adapter card;
        public int power;
        public int VoltageKey = -1;
        public GpuDetails details;
        public string NvmlSkip = "not selected for this poll";
        public Reading Usage, Used, Limit;
        public bool unified;
        // Assigned once by the GPU worker. UI refreshes never advance this filter.
        GpuActivity? presentation;
        DateTime sleepingSince, lastBlip;
        bool work, mobileCandidate;
        public bool ExternalWork { get; set; }
        public bool MobileConfirmed { get; private set; }
        public bool MobileDiscrete { get { return presentation.HasValue; } }
        public GpuActivity Activity
        {
            get { return presentation ?? (asleep ? GpuActivity.Sleeping : power == 1 ? GpuActivity.Active : GpuActivity.Unknown); }
        }

        public void Observe(GpuFrame prior, GpuAccess.Profile supply, int nvidiaCount)
        {
            if (!supply.Mobile || !card.Known || card.Integrated) return;
            if (power == 0) { presentation = GpuActivity.Unknown; return; }
            var utc = Usage.TimestampUtc;
            double interval = prior == null ? 0 : (utc - prior.Usage.TimestampUtc).TotalSeconds;
            bool continuous = prior != null && prior.presentation.HasValue &&
                GpuSelection.Same(prior, this) && prior.card.Node == card.Node && interval > 0 && interval <= 3;
            work = power == 1 && Usage.Valid && Usage.Unit == Unit.Percent && Usage.Source == Source.Pdh &&
                Usage.Value >= 2 && Usage.Value <= 100;
            // A real workload outside this widget must be present on both AC samples.
            mobileCandidate = work && ExternalWork && card.Vendor == 1 && nvidiaCount == 1 &&
                card.Node != 0 && supply.MobileAc;
            MobileConfirmed = mobileCandidate && continuous && prior.mobileCandidate &&
                interval >= .5 && interval <= 1.75;

            presentation = GpuActivity.Standby;
            if (continuous) lastBlip = prior.lastBlip;
            if (asleep)
            {
                sleepingSince = continuous && (prior.asleep || prior.Activity == GpuActivity.Sleeping) ?
                    prior.sleepingSince : utc;
                if ((utc - sleepingSince).TotalSeconds >= 4) presentation = GpuActivity.Sleeping;
            }
            else if (continuous && ((work && prior.work && interval >= .5) ||
                     (prior.Activity == GpuActivity.Active && (work || prior.work))))
                // A one-sample dip may retain the label only, never the driver grant.
                presentation = GpuActivity.Active;
            else if (continuous && prior.asleep && prior.Activity == GpuActivity.Sleeping &&
                     (utc - lastBlip).TotalSeconds > 4)
            {
                // Absorb one short wakeup. Repeated oscillation settles on Standby.
                sleepingSince = prior.sleepingSince;
                lastBlip = utc;
                presentation = GpuActivity.Sleeping;
            }
        }

        public bool FreshWork(DateTime now)
        {
            return MobileConfirmed && now >= Usage.TimestampUtc &&
                (now - Usage.TimestampUtc).TotalMilliseconds <= 750;
        }

        public bool asleep
        {
            get
            {
                return power > 1;
            }
        }
    }

    internal sealed class GpuSelection
    {
        string candidate;
        int streak;

        public static bool Same(GpuFrame a, GpuFrame b)
        {
            if (a == null || b == null) return a == b;
            return a.card.Id == b.card.Id && a.card.Counter == b.card.Counter;
        }

        public static bool Confirmed(GpuFrame previous, GpuFrame next)
        {
            return previous != null && next != null && Same(previous, next) &&
                   previous.power == 1 && next.power == 1 &&
                   previous.card.Node != 0 && previous.card.Node == next.card.Node &&
                   previous.Usage.TimestampUtc < next.Usage.TimestampUtc &&
                   next.Usage.TimestampUtc - previous.Usage.TimestampUtc <= Reading.Lifetime;
        }

        public static string NvmlBlock(GpuFrame previous, GpuFrame next, GpuAccess.Profile profile,
                                       int nvidiaCount, DateTime now)
        {
            if (next == null) return "no selected adapter";
            if (!profile.Desktop)
            {
                if (profile.Economy) return "battery, power saver or unknown supply";
                if (!profile.MobileAc) return "platform or battery status not eligible";
                if (!next.card.Known || next.card.Integrated || next.card.Vendor != 1 || nvidiaCount != 1)
                    return "requires a single identified NVIDIA discrete GPU";
                if (next.power != 1) return "not active";
                if (!next.MobileConfirmed) return "awaiting sustained external GPU load on AC";
                if (!next.FreshWork(now)) return "expired load sample";
            }
            return Confirmed(previous, next) ? null : "awaiting two active observations";
        }

        static double Score(GpuFrame frame, GpuAccess.Profile profile)
        {
            if (frame.asleep) return -1;
            bool integrated = frame.card.Known && frame.card.Integrated;
            double load = frame.Usage.Valid ? frame.Usage.Value : 0;
            // Only observed work justifies preferring a discrete GPU on battery.
            double activity = load >= 2 ? 10 + load : 0;
            double preference = integrated ? (profile.Economy ? 16 : profile.Desktop ? 1 : 3) : 0;
            return (frame.power == 1 ? 150 : 0) + activity + preference;
        }

        public GpuFrame Select(GpuFrame[] frames, GpuFrame current, string chosen, GpuAccess.Profile profile, bool manual)
        {
            GpuFrame old = null, best = null;
            foreach (var frame in frames)
            {
                if (string.Equals(frame.card.Id, chosen, StringComparison.OrdinalIgnoreCase))
                {
                    streak = 0;
                    return frame; // A manual choice never implies permission to wake it.
                }
                if (Same(current, frame)) old = frame;
                if (best == null || Score(frame, profile) > Score(best, profile)) best = frame;
            }

            if (manual || old == null || best == old || old.asleep)
            {
                streak = 0;
                return best;
            }
            if (old.Usage.Valid && best.Usage.Valid && old.Usage.Value >= 2 && best.Usage.Value >= 2 &&
                Score(best, profile) - Score(old, profile) < 5)
            {
                streak = 0;
                return old;
            }
            if (candidate != best.card.Id)
            {
                streak = 0;
                candidate = best.card.Id;
            }
            if (++streak < (profile.Economy ? 2 : 4)) return old;
            streak = 0;
            return best;
        }
    }
}
