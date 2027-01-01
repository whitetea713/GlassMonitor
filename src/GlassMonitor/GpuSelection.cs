using System;

namespace GlassMonitor
{
    internal partial class Glass
    {
        internal sealed class Frame
        {
            public Adapter card;
            public int power;
            public int VoltageKey = -1;
            public GpuDetails details;
            public string NvmlSkip = "not selected for this poll";
            public Reading Usage, Used, Limit;
            public bool unified;
            public bool asleep
            {
                get
                {
                    return power > 1;
                }
            }

            public string Mode
            {
                get
                {
                    return !card.Known ? "GPU" : card.Integrated ? UiLanguage.Text("核显", "Integrated") : UiLanguage.Text("独显", "Discrete");
                }
            }
        }

        internal sealed class GpuSelection
        {
            string candidate;
            int streak;

            public static bool Same(Frame a, Frame b)
            {
                if (a == null || b == null) return a == b;
                return a.card.Id == b.card.Id && a.card.Counter == b.card.Counter;
            }

            public static bool Confirmed(Frame previous, Frame next)
            {
                return previous != null && next != null && Same(previous, next) &&
                       previous.power == 1 && next.power == 1 &&
                       previous.card.Node != 0 && previous.card.Node == next.card.Node &&
                       previous.Usage.TimestampUtc < next.Usage.TimestampUtc &&
                       next.Usage.TimestampUtc - previous.Usage.TimestampUtc <= Reading.Lifetime;
            }

            static double Score(Frame frame, GpuAccess.Profile profile)
            {
                if (frame.asleep) return -1;
                bool integrated = frame.card.Known && frame.card.Integrated;
                double load = frame.Usage.Valid ? frame.Usage.Value : 0;
                // Only observed work justifies preferring a discrete GPU on battery.
                double activity = load >= 2 ? 10 + load : 0;
                double preference = integrated ? (profile.Economy ? 16 : profile.Desktop ? 1 : 3) : 0;
                return (frame.power == 1 ? 150 : 0) + activity + preference;
            }

            public Frame Select(Frame[] frames, Frame current, string chosen, GpuAccess.Profile profile, bool manual)
            {
                Frame old = null, best = null;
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
}
