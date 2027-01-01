using System;

namespace GlassMonitor
{
    // A batch owns the freshly collected array. No animation or display code can
    // write back to a processor counter, even while a later batch is being built.
    internal sealed class SystemSample
    {
        public readonly Reading Cpu, Clock, MemoryUsed, MemoryTotal;
        readonly Reading[] processors;

        public SystemSample(Reading cpu, Reading clock, Reading used, Reading total, Reading[] processors)
        {
            Cpu = cpu;
            Clock = clock;
            MemoryUsed = used;
            MemoryTotal = total;
            this.processors = processors;
        }

        public Reading Processor(int index)
        {
            return processors != null && index >= 0 && index < processors.Length
                ? processors[index] : default(Reading);
        }
    }

    // Captured once per history tick. Producers transfer ownership of their
    // batches on publication. Each Reading retains its own source and UTC time.
    internal struct MonitorSnapshot
    {
        public readonly SystemSample System;
        public readonly GpuFrame Gpu;
        public readonly SensorSnapshot Sensors;
        public readonly DateTime Utc;

        public MonitorSnapshot(SystemSample system, GpuFrame gpu, SensorSnapshot sensors, DateTime utc)
        {
            System = system;
            Gpu = gpu;
            Sensors = sensors;
            Utc = utc;
        }
    }
}
