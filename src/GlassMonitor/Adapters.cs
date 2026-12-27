using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GlassMonitor
{
    // Read adapter metadata without creating a Direct3D device or loading vendor APIs.
    internal sealed class Adapter
    {
        [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Factory
        {
            void CreateAdapterList(uint n, ref Guid filter, ref Guid iid, out ListDX list);
        }

        [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ListDX
        {
            void GetAdapter(uint index, ref Guid iid, out Item item);
            [PreserveSig]
            uint Count();
        }

        [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Item
        {
            [PreserveSig]
            byte IsValid();
            [PreserveSig]
            byte Attribute(ref Guid g);
            [PreserveSig]
            byte Supported(int id);
            void Property(int id, UIntPtr size, IntPtr data);
            void Size(int id, out UIntPtr size);
        }

        [DllImport("dxcore.dll")]
        static extern int DXCoreCreateAdapterFactory(ref Guid iid, out Factory f);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out int n, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] ids, int n, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_Registry_PropertyW(uint node, int prop, out int type, [Out] byte[] data, ref int len, int flags);
        static byte[] Value(Item item, int id)
        {
            if (item.Supported(id) == 0)
                return new byte[16];
            UIntPtr size;
            item.Size(id, out size);
            if (size.ToUInt64() > 8192)
                throw new InvalidOperationException();
            byte[] data = new byte[Math.Max(16, (int)size.ToUInt32())];
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                item.Property(id, size, pin.AddrOfPinnedObject());
            }
            finally
            {
                pin.Free();
            }

            return data;
        }

        static string[] Devices()
        {
            int n;
            if (CM_Get_Device_ID_List_SizeW(out n, "PCI", 0x101) != 0 || n < 1)
                return new string[0];
            var data = new char[n];
            if (CM_Get_Device_ID_ListW("PCI", data, n, 0x101) != 0)
                return new string[0];
            return new string (data).Split('\0');
        }

        public int Power()
        {
            if (Node == 0)
                return 0;
            int type, len = 56;
            var b = new byte[len];
            if (CM_Get_DevNode_Registry_PropertyW(Node, 0x1f, out type, b, ref len, 0) != 0 || len < 8)
                return 0;
            int state = BitConverter.ToInt32(b, 4);
            return state >= 1 && state <= 4 ? state : 0;
        }

        // PCI bus/device/function identifies the adapter without relying on NVML enumeration order.
        int PciProperty(int property)
        {
            int type, length = 4;
            var value = new byte[length];
            if (Node == 0 || CM_Get_DevNode_Registry_PropertyW(Node, property, out type, value, ref length, 0) != 0 ||
                type != 4 || length != 4) return -1;
            return BitConverter.ToInt32(value, 0);
        }

        public int PciKey()
        {
            int bus = PciProperty(0x16), address = PciProperty(0x1d);
            int slot = address >> 16, function = address & 0xffff;
            if (bus < 0 || bus > 255 || slot < 0 || slot > 31 || function > 7) return -1;
            return (bus << 8) | (slot << 3) | function;
        }

        public string PciBusId()
        {
            int key = PciKey();
            if (key < 0) return null;
            int bus = key >> 8, slot = (key >> 3) & 31, function = key & 7;
            return string.Format("0000:{0:X2}:{1:X2}.{2}", bus, slot, function);
        }

        public string Name, Id, Counter;
        public uint Node;
        public int Vendor;
        public bool Integrated, Known;
        public double Dedicated, Shared;
        public static Adapter[] All()
        {
            var result = new List<Adapter>();
            Factory f = null;
            ListDX list = null;
            try
            {
                var ids = Devices();
                Guid factory = typeof(Factory).GUID, li = typeof(ListDX).GUID, ai = typeof(Item).GUID, attr = new Guid("8c47866b-7583-450d-f0f0-6bada895af4b");
                if (DXCoreCreateAdapterFactory(ref factory, out f) != 0)
                    return result.ToArray();
                f.CreateAdapterList(1, ref attr, ref li, out list);
                for (uint index = 0; index < list.Count(); index++)
                {
                    Item item = null;
                    try
                    {
                        list.GetAdapter(index, ref ai, out item);
                        if (Value(item, 11)[0] == 0 || item.IsValid() == 0)
                            continue;
                        var hw = Value(item, 3);
                        uint ven = BitConverter.ToUInt32(hw, 0), dev = BitConverter.ToUInt32(hw, 4);
                        string prefix = String.Format(@"PCI\VEN_{0:X4}&DEV_{1:X4}", ven, dev);
                        var matches = Array.FindAll(ids, delegate (string id)
                        {
                            return id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                        });
                        if (matches.Length == 0)
                            continue;
                        var a = new Adapter();
                        a.Name = System.Text.Encoding.UTF8.GetString(Value(item, 2)).TrimEnd('\0');
                        a.Known = item.Supported(12) != 0;
                        a.Integrated = Value(item, 12)[0] != 0;
                        a.Vendor = ven == 0x10DE ? 1 : ven == 0x1002 ? 2 : ven == 0x8086 ? 3 : 0;
                        byte[] luid = Value(item, 0);
                        a.Counter = String.Format("luid_0x{0:X8}_0x{1:X8}_phys_0", BitConverter.ToUInt32(luid, 4), BitConverter.ToUInt32(luid, 0));
                        a.Id = matches.Length == 1 ? matches[0] : prefix + "_" + a.Counter;
                        if (matches.Length == 1 && CM_Locate_DevNodeW(out a.Node, a.Id, 0) != 0)
                            a.Node = 0;
                        a.Dedicated = BitConverter.ToUInt64(Value(item, 7), 0) / 1073741824.0;
                        a.Shared = BitConverter.ToUInt64(Value(item, 9), 0) / 1073741824.0;
                        result.Add(a);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (item != null)
                            Marshal.ReleaseComObject(item);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (list != null)
                    Marshal.ReleaseComObject(list);
                if (f != null)
                    Marshal.ReleaseComObject(f);
            }

            return result.ToArray();
        }
    }
}
