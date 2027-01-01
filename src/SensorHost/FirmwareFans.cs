using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;

namespace GlassMonitor
{
    // Driven by the existing monotonic sample clock. A first "not found" can
    // mean the service has not started yet. Only explicit refusal is permanent.
    internal sealed class ProbeRetry
    {
        static readonly int[] Delays = { 5000, 15000, 30000, 60000, 120000 };
        int failures;
        long next;
        bool unsupported, worked;

        public bool Stopped { get { return next == long.MaxValue; } }
        public bool Refused { get { return unsupported; } }
        public bool Worked { get { return worked; } }
        public bool Due(long now) { return !Stopped && now >= next; }
        public string State { get { return unsupported ? "unsupported" : Stopped ? "retries exhausted" : "deferred"; } }
        public void Unsupported() { unsupported = true; next = long.MaxValue; }
        public void Fail(long now)
        {
            if (Stopped) return;
            if (failures < Delays.Length) next = now + Delays[failures++];
            else next = worked ? now + 300000 : long.MaxValue;
        }
        public void Success()
        {
            if (unsupported) return;
            worked = true;
            Resume();
        }
        public void Resume()
        {
            if (unsupported) return;
            next = 0;
            failures = 0;
        }

        // A present but never-spun fan may stay off for the entire login
        // window. It must not consume the startup failure budget or publish 0.
        public void WaitForSpin(long now)
        {
            if (!unsupported) { failures = 0; next = now + 15000; }
        }
    }

    // Lenovo's EC exposes either capability-based tachometers or legacy fan IDs.
    // Read only advertised channels. Fan table rows are control curves, not RPMs.
    internal sealed class FirmwareFans : IDisposable
    {
        internal sealed class Fan
        {
            public readonly int Id;
            public readonly string Name;
            public int Rpm = -1;
            public bool Confirmed;
            public ProbeRetry Retry;
            public bool Needed = true;
            public int Error;

            public Fan(int id, string name) { Id = id; Name = name; }
        }

        // The last byte identifies a channel, not its side or dedicated role.
        internal static string FeatureName(int id, int capability)
        {
            if ((capability & 3) != 3 || capability < 0) return null; // valid + GET
            return id >= 0x04030001 && id <= 0x04030005 ? "Fan " + (id & 255) : null;
        }

        // Use only static metadata to confirm that a zero belongs to a physical
        // fan. Never launch a fan test or publish the maximum as a reading.
        internal static void Confirm(Fan[] fans, int count, Array ids, Array maxima)
        {
            if (count < 1 || count > 16 || ids == null || maxima == null || ids.Rank != 1 ||
                maxima.Rank != 1 || ids.Length != count || maxima.Length != count) return;
            for (int i = 0; i < count; i++)
            {
                int id = Number(ids.GetValue(i)), max = Speed(maxima.GetValue(i));
                if (id <= 0 || max <= 0) continue;
                foreach (var fan in fans)
                    if ((fan.Id & 255) == id) fan.Confirmed = true;
            }
        }

        // Multiple sensor curves can refer to the same fan. Keep ordinal labels
        // independent of row order, temperature sources and successful reads.
        internal static Fan[] LegacyFans(IEnumerable<int> ids)
        {
            var unique = new SortedSet<int>();
            foreach (int id in ids)
                if (id >= 0 && id < 16) unique.Add(id);
            var fans = new List<Fan>();
            int offset = unique.Contains(0) ? 1 : 0;
            foreach (int id in unique) fans.Add(new Fan(id, "Fan " + (id + offset)));
            return fans.ToArray();
        }

        internal static int Number(object raw)
        {
            if (!(raw is uint || raw is ushort || raw is byte || raw is int || raw is short)) return -1;
            long n = Convert.ToInt64(raw);
            return n >= 0 && n <= int.MaxValue ? (int)n : -1;
        }

        internal static int Speed(object raw)
        {
            int n = Number(raw);
            // WMI has already converted EC units to rpm. No percentage scaling.
            return n >= 30000 ? -1 : n;
        }

        static int Code(Exception e)
        {
            var wmi = e as ManagementException;
            return wmi == null ? e.HResult : (int)wmi.ErrorCode;
        }

        internal static bool Unsupported(int code)
        {
            // WBEM_E_NOT_SUPPORTED, WBEM_E_INVALID_METHOD. Missing providers,
            // invalid classes and RPC errors can all be transient at login.
            return code == unchecked((int)0x8004100C) || code == unchecked((int)0x8004102E);
        }

        static readonly TimeSpan QueryTimeout = TimeSpan.FromMilliseconds(800);
        readonly InvokeMethodOptions options = new InvokeMethodOptions { Timeout = QueryTimeout };
        static ManagementObjectCollection Query(string wql)
        {
            using (var query = new ManagementObjectSearcher(@"root\WMI", wql))
            {
                query.Options.Timeout = QueryTimeout;
                query.Options.Rewindable = false;
                return query.Get();
            }
        }

        static Fan[] Discover(bool modern)
        {
            var features = new SortedDictionary<int, Fan>();
            var ids = new List<int>();
            using (var rows = Query(modern ?
                "SELECT Active, IDs, Capability FROM LENOVO_CAPABILITY_DATA_00" :
                "SELECT Active, Fan_Id FROM LENOVO_FAN_TABLE_DATA"))
            foreach (ManagementObject row in rows) using (row)
            {
                if (!true.Equals(row["Active"])) continue;
                if (modern)
                {
                    int id = Number(row["IDs"]);
                    string name = FeatureName(id, Number(row["Capability"]));
                    if (name != null) features[id] = new Fan(id, name);
                }
                else ids.Add(Number(row["Fan_Id"]));
            }
            if (!modern) return LegacyFans(ids);
            var fans = new List<Fan>(features.Values).ToArray();
            if (fans.Length == 0) return fans;
            try
            {
                using (var tables = Query("SELECT NumOfFans,FanId,FanMaxSpeed FROM LENOVO_FAN_TEST_DATA WHERE Active=TRUE"))
                foreach (ManagementObject table in tables) using (table)
                    Confirm(fans, Number(table["NumOfFans"]), table["FanId"] as Array, table["FanMaxSpeed"] as Array);
            }
            catch (ManagementException) { } // Optional, e.g. absent on some LOQ models.
            catch (Exception e) { Diagnostics.Fault("fan-reference", e); }
            return fans;
        }

        // One worker per machine, reused by either OEM. Calls are made only
        // for allowed hardware and only for the selected firmware channels.
        readonly object gate = new object();
        readonly bool useAsus;
        readonly AsusFanStatus fanStatus;
        readonly ProbeRetry features = new ProbeRetry(), table = new ProbeRetry(), freshness = new ProbeRetry();
        // The two Lenovo APIs have disjoint, bounded ID ranges (5 + 16).
        readonly Dictionary<int, ProbeRetry> retries = new Dictionary<int, ProbeRetry>();
        int queryMask;
        readonly string prefix;
        public FirmwareFans(bool useAsus = false)
        {
            this.useAsus = useAsus;
            if (useAsus) fanStatus = new AsusFanStatus();
            prefix = useAsus ? "Board.Vendor.ATKACPI: " : "Board.Lenovo: ";
        }
        readonly Stopwatch clock = Stopwatch.StartNew();
        bool busy, ready, modern, preferLegacy, resumePending;
        volatile bool disposed;
        long started, last = -1;
        DateTime startedUtc, lastUtc;
        string status = "initializing";
        ManagementObject device;
        ManagementBaseObject input;
        Fan[] channels;

        void Close()
        {
            try { if (input != null) input.Dispose(); }
            catch (Exception e) { Diagnostics.Fault("lenovo-input", e); }
            try { if (device != null) device.Dispose(); }
            catch (Exception e) { Diagnostics.Fault("lenovo-device", e); }
            input = null;
            device = null;
            channels = null;
        }

        string Getter { get { return modern ? "GetFeatureValue" : "Fan_GetCurrentFanSpeed"; } }
        static string Failure(int code)
        {
            return code == 0 ? "invalid or missing rpm" : "error=0x" + code.ToString("X8");
        }

        string Open(bool feature)
        {
            try
            {
                modern = feature;
                channels = Discover(feature);
                if (channels.Length == 0) return "no readable IDs";
                using (var rows = Query(feature ? "SELECT * FROM LENOVO_OTHER_METHOD WHERE Active=TRUE" :
                    "SELECT * FROM LENOVO_FAN_METHOD WHERE Active=TRUE"))
                foreach (ManagementObject row in rows)
                {
                    if (device != null) { row.Dispose(); Close(); return "ambiguous interface"; }
                    device = row;
                }
                if (device == null) return "no active interface";
                input = device.GetMethodParameters(Getter);
                if (input != null)
                {
                    foreach (var fan in channels)
                    {
                        ProbeRetry retry;
                        if (!retries.TryGetValue(fan.Id, out retry))
                            retries.Add(fan.Id, retry = new ProbeRetry());
                        fan.Retry = retry;
                        fan.Confirmed |= retry.Worked;
                    }
                    return "ready";
                }
                Close();
                return "getter unavailable";
            }
            catch (Exception e)
            {
                Close();
                if (Unsupported(Code(e))) Method(feature).Unsupported();
                return "discovery code=0x" + Code(e).ToString("X8");
            }
        }

        ProbeRetry Method(bool feature) { return feature ? features : table; }

        string TryOpen(bool feature)
        {
            var retry = Method(feature);
            if (!retry.Due(clock.ElapsedMilliseconds)) return retry.State;
            string result = Open(feature);
            if (device == null) retry.Fail(clock.ElapsedMilliseconds);
            return result;
        }

        int Read(Fan fan)
        {
            if (modern) input["IDs"] = (uint)fan.Id;
            else input["FanID"] = fan.Id;
            using (var result = device.InvokeMethod(Getter, input, options))
            {
                if (result == null) return -1;
                foreach (PropertyData p in result.Properties)
                    if (string.Equals(p.Name, "ReturnValue", StringComparison.OrdinalIgnoreCase) &&
                        !true.Equals(p.Value) && Number(p.Value) != 0) return -1;
                return Speed(result[modern ? "Value" : "CurrentFanSpeed"]);
            }
        }

        internal static bool Record(Fan fan, int speed, int error, long now)
        {
            fan.Error = error;
            fan.Rpm = error == 0 ? speed : -1;
            if (fan.Rpm > 0) fan.Confirmed = true;
            if (ConfirmedSpeed(fan))
            {
                fan.Retry.Success();
                return true;
            }
            if (Unsupported(error)) fan.Retry.Unsupported();
            else if (fan.Rpm == 0) fan.Retry.WaitForSpin(now);
            else fan.Retry.Fail(now);
            return false;
        }

        internal static bool ConfirmedSpeed(Fan fan)
        {
            return fan.Rpm > 0 || (fan.Rpm == 0 && fan.Confirmed);
        }

        void Poll(object unused)
        {
            try
            {
                if (disposed) return;
                if (useAsus)
                {
                    fanStatus.Poll(queryMask, clock.ElapsedMilliseconds);
                    ready = true;
                    return;
                }
                if (device == null)
                {
                    string first = TryOpen(!preferLegacy);
                    if (disposed) return;
                    if (device == null)
                    {
                        string second = TryOpen(preferLegacy);
                        if (device == null)
                        {
                            status = (preferLegacy ? "table=" + first + " feature=" + second :
                                "feature=" + first + " table=" + second);
                            return;
                        }
                    }
                    status = Getter;
                }

                int good = 0;
                bool zero = false, allUnsupported = true;
                foreach (var fan in channels)
                {
                    if (disposed) return;
                    fan.Rpm = -1;
                    if (fan.Needed && fan.Retry.Due(clock.ElapsedMilliseconds))
                    {
                        int rpm = -1, error = 0;
                        try { rpm = Read(fan); }
                        catch (Exception e) { error = Code(e); }
                        if (Record(fan, rpm, error, clock.ElapsedMilliseconds)) good++;
                        if (fan.Rpm == 0) zero = true;
                    }
                    allUnsupported &= fan.Retry.Refused;
                }
                var method = Method(modern);
                if (good == 0)
                {
                    if (allUnsupported) method.Unsupported();
                    else if (zero) method.WaitForSpin(clock.ElapsedMilliseconds);
                    else method.Fail(clock.ElapsedMilliseconds);
                    status = Getter + " " + (zero ? "unconfirmed zero only" : Failure(channels[0].Error)) +
                        "; " + method.State;
                    preferLegacy = modern;
                    Close();
                }
                else { method.Success(); ready = true; }
            }
            catch (Exception e)
            {
                if (useAsus)
                {
                    Diagnostics.Fault("ATKACPI-query", e);
                    fanStatus.Defer(clock.ElapsedMilliseconds);
                    return;
                }
                status = "poll failure code=0x" + Code(e).ToString("X8");
                Method(modern).Fail(clock.ElapsedMilliseconds);
                Close();
            }
            finally
            {
                lock (gate)
                {
                    if (disposed) Close();
                    busy = false;
                }
            }
        }

        internal static bool Fresh(long elapsed, TimeSpan age)
        {
            return elapsed >= 0 && elapsed <= 1500 && age >= TimeSpan.Zero && age.TotalMilliseconds <= 1500;
        }

        // Observe long gaps in the host loop as well as UTC gaps where
        // firmware stopped advancing the monotonic clock during suspend.
        void ObserveGap(long now, DateTime utc)
        {
            if (last >= 0 && (now - last >= 30000 || (utc - lastUtc).TotalSeconds >= 30))
                resumePending = true;
            last = now;
            lastUtc = utc;
            if (!resumePending || busy) return;
            resumePending = false;
            freshness.Resume();
            features.Resume();
            table.Resume();
            foreach (var retry in retries.Values) retry.Resume();
            if (fanStatus != null) fanStatus.Resume();
        }

        bool LenovoDue(BoardReadings board, long now)
        {
            if (device == null)
            {
                if (features.Due(now) || table.Due(now)) return true;
                if (Diagnostics.Active) Diagnostics.Summary("Board.Lenovo feature " + features.State +
                    ", table " + table.State);
                return false;
            }
            bool due = false;
            foreach (var fan in channels)
            {
                fan.Needed = board.NeedsFirmware(fan.Name, false);
                if (fan.Needed && fan.Retry.Due(now)) due = true;
            }
            return due;
        }

        // WMI method timeouts are not guaranteed by every provider. A hung call
        // owns exactly one worker and never holds the host poll or starts a queue.
        public void Append(BoardReadings result)
        {
            lock (gate)
            {
                if (disposed) return;
                long now = clock.ElapsedMilliseconds;
                DateTime utc = DateTime.UtcNow;
                ObserveGap(now, utc);
                if (busy)
                {
                    if (Diagnostics.Active) Diagnostics.Summary(prefix + (now - started > 1500 ?
                        "firmware timeout; still pending" : "firmware pending"));
                    return;
                }
                if (!useAsus && Diagnostics.Active) Diagnostics.Summary(prefix + status);
                // Select against the base frame before publishing this worker's
                // previous batch. Otherwise it suppresses its own next poll.
                int mask = fanStatus == null ? 0 : result.MissingAsusFans;
                bool lenovoDue = !useAsus && LenovoDue(result, now);
                if (ready)
                {
                    ready = false;
                    if (!Fresh(now - started, utc - startedUtc))
                    {
                        Diagnostics.Summary(prefix + "stale result discarded");
                        freshness.Fail(now);
                        return;
                    }
                    freshness.Success();
                    if (useAsus) fanStatus.Publish(result, mask);
                    else foreach (var fan in channels)
                    {
                        if (!fan.Needed) continue;
                        if (fan.Rpm == 0 && !fan.Confirmed)
                        {
                            if (Diagnostics.Active) Diagnostics.Summary("Board.Lenovo: channel=" + (fan.Id & 255) +
                                " 0 rpm; unconfirmed channel hidden");
                        }
                        else if (fan.Rpm >= 0)
                            result.Add(BoardOrigin.Vendor, "Lenovo/" + Getter + "/" + fan.Id, fan.Name,
                                false, fan.Rpm, BoardProbe.Lenovo, fan.Id & 255);
                        else if (Diagnostics.Active)
                            Diagnostics.Summary("Board.Lenovo: channel=" + (fan.Id & 255) +
                                " " + Failure(fan.Error) + "; " + fan.Retry.State);
                    }
                }
                if (fanStatus != null) fanStatus.Describe(mask, now);
                if (!freshness.Due(now))
                {
                    if (Diagnostics.Active) Diagnostics.Summary(prefix + "slow provider " + freshness.State);
                    return;
                }
                if (useAsus)
                {
                    queryMask = fanStatus.Due(mask, now);
                    if (queryMask == 0) return;
                }
                else if (!lenovoDue) return;
                started = now;
                startedUtc = utc;
                busy = ThreadPool.QueueUserWorkItem(Poll);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                if (!busy) Close();
            }
        }
    }
}
