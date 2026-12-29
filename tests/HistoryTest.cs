using System;
using System.Linq;
using System.Reflection;
using LibreHardwareMonitor.Hardware;

// Exercise the pinned library without opening Computer, a driver or a hardware group.
sealed class HistoryTest : Hardware
{
    sealed class Settings : ISettings
    {
        public bool Contains(string name) { return false; }
        public string GetValue(string name, string fallback) { return fallback; }
        public void SetValue(string name, string value) { }
        public void Remove(string name) { }
    }

    HistoryTest(ISettings settings) : base("Test", new Identifier("test"), settings) { }
    public override HardwareType HardwareType { get { return HardwareType.Cpu; } }
    public override void Update() { }

    static void Main()
    {
        var settings = new Settings();
        var board = new HistoryTest(settings);
        var type = typeof(ISensor).Assembly.GetType("LibreHardwareMonitor.Hardware.Sensor", true);
        Func<int, ISensor> create = i => (ISensor)Activator.CreateInstance(type,
            "Test", i, SensorType.Voltage, board, settings);
        var initial = create(0);
        board.ActivateSensor(initial);
        var host = Assembly.LoadFrom(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SensorHost.exe"));
        host.GetType("GlassMonitor.CpuProvider", true)
            .GetMethod("ConfigureHardware", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { board });
        var late = create(1);
        board.ActivateSensor(late);
        var control = create(2);

        foreach (var sensor in new[] { initial, late, control })
        {
            var write = (Action<float?>)Delegate.CreateDelegate(typeof(Action<float?>), sensor,
                type.GetProperty("Value").GetSetMethod());
            for (int i = 0; i < 86400; i++)
            {
                sensor.ResetMin();
                if (sensor.Min.HasValue) throw new Exception("Stale reading after ResetMin");
                float value = 1 + (i % 53) / 100f;
                write(value);
                if (sensor.Value != value || sensor.Min != value) throw new Exception("Lost current reading");
            }
            int count = sensor.Values.Count();
            if (sensor == control ? count == 0 : count != 0) throw new Exception("Unexpected history length");
        }
        Console.WriteLine("PASS history disabled for initial and late sensors, fresh readings preserved");
    }
}
