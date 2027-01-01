using System;
using System.Collections.Generic;
using GlassMonitor;

internal static class FirmwareFansTest
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Firmware fans: " + message);
    }

    static List<SensorEntry> Frame(BoardReadings source)
    {
        var entries = new List<SensorEntry>();
        source.Append(entries, DateTime.UtcNow, false);
        return entries;
    }

    static void CheckRetry()
    {
        var retry = new ProbeRetry();
        long now = 11;
        foreach (int delay in new[] {5000, 15000, 30000, 60000, 120000})
        {
            Check(retry.Due(now), "retry scheduled");
            retry.Fail(now);
            now += delay;
            Check(!retry.Due(now - 1) && retry.Due(now), "monotonic delay " + delay);
        }
        retry.Fail(now);
        Check(retry.Stopped && !retry.Due(now + 86400000), "bounded initial discovery");
        retry.Resume();
        Check(retry.Due(now), "transient can recover after a gap");
        retry.Success();
        for (int i = 0; i < 6; i++) retry.Fail(now);
        Check(!retry.Stopped && !retry.Due(now + 299999) && retry.Due(now + 300000),
            "previous working provider uses sparse recovery");
        retry.Success();
        retry.Fail(now);
        Check(retry.Due(now + 5000), "success resets budget");
        retry.Unsupported();
        retry.Resume();
        retry.Fail(now);
        Check(retry.Stopped && !retry.Due(now + 86400000), "unsupported remains disabled");
        Check(!FirmwareFans.Unsupported(unchecked((int)0x80041010)) &&
            !FirmwareFans.Unsupported(unchecked((int)0x800705B4)) &&
            FirmwareFans.Unsupported(unchecked((int)0x8004100C)) &&
            FirmwareFans.Unsupported(unchecked((int)0x8004102E)), "login races vs definite WMI failure");
        var first = new FirmwareFans.Fan(1, "Fan 1") { Retry = new ProbeRetry() };
        var second = new FirmwareFans.Fan(2, "Fan 2") { Retry = new ProbeRetry() };
        Check(!FirmwareFans.Record(first, 0, 0, 0) && !first.Retry.Due(14999) && first.Retry.Due(15000),
            "unconfirmed zero does not block legacy fallback");
        Check(!FirmwareFans.Record(second, -1, unchecked((int)0x8004100C), 0) &&
            second.Retry.Stopped && !first.Retry.Stopped, "WMI channel refusal isolated");
        Check(FirmwareFans.Record(first, 3200, 0, 15000) && FirmwareFans.Record(first, 0, 0, 16000),
            "confirmed fan may subsequently stop");
        Console.WriteLine("PASS OEM startup race, finite retries, resume and unsupported channel isolation");
    }

    static void CheckAsus()
    {
        // Recorded protocol words only. Never open a device during replay.
        foreach (uint raw in new uint[] { 0, 23, 0x20014, 0x80010014, 0xffff, 0x1ffff, 0x10079, uint.MaxValue })
            Check(AsusFanStatus.Decode(raw) < 0, "reject missing, unsupported, ambiguous units");
        Check(AsusFanStatus.Decode(0x10000) == 0 && AsusFanStatus.Decode(0x1001f) == 3100 &&
            AsusFanStatus.Decode(0x70020) == 3200, "present role channels in 100 RPM units");
        var status = new AsusFanStatus();
        var board = new BoardReadings(CoolingLayout.Compact);
        Check(new BoardReadings().MissingAsusFans == 0 && board.MissingAsusFans == 7, "desktop exclusion");
        status.Record(0, 0x1001f, 0, 500);
        status.Record(1, 0x10000, 0, 500);
        status.Record(2, 0x1001f, 0, 500);
        Diagnostics.Begin();
        status.Publish(board, board.MissingAsusFans);
        var entries = Frame(board);
        string text = Diagnostics.Finish();
        Check(text.Contains("Board.Vendor.ATKACPI") && text.Contains("initial zero unconfirmed") &&
            text.Contains("DSTS=0x0001001F"), "preserve raw origin and zero reason");
        Check(entries.Count == 2 && entries.Exists(e=>e.Instance == 2881 && e.Reading.Value == 3100) &&
            entries.Exists(e=>e.Instance == 2703 && e.Reading.Value == 3100), "same speed and neutral third label");
        board = new BoardReadings(CoolingLayout.Notebook);
        status.Publish(board, board.MissingAsusFans);
        Check(Frame(board).Count == 0, "batch not reused");
        status.Record(0, 0x10000, 0, 1000);
        status.Record(1, 0x10022, 0, 1000);
        status.Record(2, 0x10019, 5, 1000);
        status.Publish(board, board.MissingAsusFans);
        entries = Frame(board);
        Check(entries.Count == 2 && entries.Exists(e=>e.Instance == 2881 && e.Reading.Value == 0) &&
            entries.Exists(e=>e.Instance == 2871 && e.Reading.Value == 3400), "stop and partial failure");
        Check(status.Due(7, 5999) == 3 && status.Due(7, 6000) == 7, "independent retries");
        foreach (string label in new[] { "Fan #1", "Left Fan", "System Fan", "Aux Fan" })
        {
            board = new BoardReadings(CoolingLayout.Notebook);
            board.Add(BoardOrigin.Library, "existing", label, false, 2100);
            Check(board.MissingAsusFans == 7, "generic bank must not starve OEM " + label);
            status.Record(0, 0x10020, 0, 2000);
            status.Publish(board, board.MissingAsusFans);
            Check(Frame(board).Exists(e => e.Instance == 2881 && e.Reading.Value == 3200),
                "confirmed OEM CPU channel discovered despite generic source");
        }
        board = new BoardReadings(CoolingLayout.Compact);
        board.Add(BoardOrigin.Vendor, "known", "CPU Fan", false, 2100, BoardProbe.AsusDsts);
        Check(board.MissingAsusFans == 6, "keep trusted role");
        status.Record(0, 0x10016, 0, 3000);
        status.Record(1, 0x10015, 0, 3000);
        status.Publish(board, board.MissingAsusFans);
        entries = Frame(board);
        Check(entries.Count == 2 && entries.TrueForAll(e=>e.Reading.Value == 2100),
            "trusted source supplemented by other EC role only");
        status.Defer(4000, 2);
        Check(status.Due(7, 8999) == 0 && status.Due(7, 9000) == 7, "missing device is transient");
        status = new AsusFanStatus();
        status.Record(0, 0xfffffffe, 0, 9000);
        status.Record(1, 0, 50, 9000);
        status.Record(2, 0, 0, 9000);
        Check(status.Due(7, 13999) == 0 && status.Due(7, 14000) == 4,
            "explicit unsupported isolated from missing presence bit");
        status.Resume();
        Check(status.Due(7, 14000) == 4, "resume cannot reopen unsupported channels");
        status.Defer(14000, 50);
        status.Resume();
        Check(status.Due(7, 9900000) == 0, "unsupported device remains disabled");
        Console.WriteLine("PASS ASUS status, overlap, presence, fresh batches, third fan and retry");
    }

    public static void Run()
    {
        CheckRetry();
        CheckAsus();
        // Fan data can contain several curves per fan and both 0- and 1-based IDs.
        var fans = FirmwareFans.LegacyFans(new[] { 1, 0, 1, 0, -1, 255 });
        Check(fans.Length == 2 && fans[0].Id == 0 && fans[0].Name == "Fan 1" &&
            fans[1].Id == 1 && fans[1].Name == "Fan 2", "zero-based IDs, curves deduplicated");
        fans = FirmwareFans.LegacyFans(new[] { 4, 1, 4, 1 });
        Check(fans.Length == 2 && fans[0].Name == "Fan 1" && fans[1].Name == "Fan 4",
            "sparse IDs stay stable");
        for (int i = 1; i <= 5; i++)
            Check(FirmwareFans.FeatureName(0x04030000 + i, 3) == "Fan " + i, "no inferred side or role");
        var discovered = new[] { new FirmwareFans.Fan(0x04030001, "Fan 1"), new FirmwareFans.Fan(0x04030002, "Fan 2") };
        FirmwareFans.Confirm(discovered, 2, new uint[]{1,2}, new uint[]{0,4900});
        Check(!discovered[0].Confirmed && discovered[1].Confirmed && discovered[1].Rpm < 0,
            "reference confirms only; never use maximum RPM");
        discovered[0].Rpm = discovered[1].Rpm = 0;
        Check(!FirmwareFans.ConfirmedSpeed(discovered[0]) && FirmwareFans.ConfirmedSpeed(discovered[1]),
            "unverified zeros may not prevent alternate Lenovo discovery");
        discovered[1].Rpm = -1;
        Check(!FirmwareFans.ConfirmedSpeed(discovered[1]), "failed confirmed channel must also permit recovery");
        FirmwareFans.Confirm(discovered, 2, new uint[]{1}, new uint[]{4800});
        Check(!discovered[0].Confirmed, "ignore truncated reference");
        foreach (int id in new[] { 0x04020000, 0x02030002, 0x04030102, 0x05050000, 0x040300FF })
            Check(FirmwareFans.FeatureName(id, 7) == null, "never call control, GPU or unknown features");
        foreach (int flags in new[] { -1, 0, 1, 2, 5 })
            Check(FirmwareFans.FeatureName(0x04030001, flags) == null, "capability must support GET");
        foreach (object raw in new object[] { null, DBNull.Value, true, "0", -1, 30000, uint.MaxValue })
            Check(FirmwareFans.Speed(raw) == -1, "missing value not coerced to zero");
        Check(FirmwareFans.Speed((ushort)0) == 0 && FirmwareFans.Speed(2700u) == 2700,
            "actual rpm and stopped fan");
        Check(FirmwareFans.Fresh(1000, TimeSpan.FromSeconds(1)) &&
            !FirmwareFans.Fresh(2000, TimeSpan.FromSeconds(1)) &&
            !FirmwareFans.Fresh(1000, TimeSpan.FromMinutes(1)) &&
            !FirmwareFans.Fresh(1000, TimeSpan.FromSeconds(-1)), "stale and clock jumps");
        var board = new BoardReadings(CoolingLayout.Notebook);
        foreach (int id in new[] { 1, 2, 4, 5 })
            board.Add(BoardOrigin.Vendor, "Lenovo/test/" + id, FirmwareFans.FeatureName(0x04030000 + id, 3),
                false, id == 2 ? 0 : 3300, BoardProbe.Lenovo, id);
        var entries = new List<SensorEntry>();
        board.Append(entries, DateTime.UtcNow, false);
        Check(entries.Count == 4 && entries.Exists(e => BoardSlots.Header(e.Instance) == 702 && e.Metric == Metric.FanSpeed &&
            e.Reading.Valid && e.Reading.Unit == Unit.Rpm && e.Reading.Value == 0),
            "independent firmware channels including zero");
        using (var firmware = new FirmwareFans())
        {
            firmware.Dispose();
            firmware.Append(new BoardReadings()); // no live WMI calls
        }
    }
}
