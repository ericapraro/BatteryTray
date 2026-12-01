using System.Runtime.InteropServices;
using System.Text;
using HidSharp;

namespace BatteryTray;

/// <summary>Dongle 2.4G chipset Compx/VXE (VID 3554): Redragon King Pro 4K etc. Canal HID vendor, report 8.</summary>
public class CompxDongleSource : IBatterySource
{
    const int Vid = 0x3554;

    // outras marcas (Ajazz, Mchose, ...) costumam usar a mesma familia de chip: mesmo canal de fabricante
    // (pagina 0xFF02, report 8 de 17 bytes). So testa quem tem essa assinatura.
    static bool HasVendorChannel(HidDevice d)
    {
        try
        {
            var rd = d.GetReportDescriptor();
            bool page = rd.DeviceItems.Any(di => di.Usages.GetAllValues().Any(u => (u >> 16) == 0xFF02));
            bool out8 = rd.OutputReports.Any(r => r.ReportID == 8);
            return page && out8;
        }
        catch { return false; }
    }

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        var seen = new HashSet<(int, int)>();
        foreach (var dev in DeviceList.Local.GetHidDevices())
        {
            if (dev.GetMaxOutputReportLength() != 17 || dev.GetMaxInputReportLength() != 17) continue;
            bool known = dev.VendorID == Vid;
            if (!known && !HasVendorChannel(dev)) continue;
            if (!seen.Add((dev.VendorID, dev.ProductID))) continue;
            string id = $"compx:{dev.VendorID:X4}:{dev.ProductID:X4}";
            string prod = ""; try { prod = dev.GetProductName() ?? ""; } catch { }
            string name = known ? "Mouse 2.4G (dongle)" : $"{(prod != "" ? prod : "Mouse")} (2.4G)";
            try
            {
                if (!dev.TryOpen(out var s)) { list.Add(new Battery(id, name, null, null, "dongle ocupado")); continue; }
                using (s)
                {
                    s.ReadTimeout = 800; s.WriteTimeout = 800;
                    var o = new byte[17]; o[0] = 8; o[1] = 4; // cmd 4 = status/bateria
                    int sum = 0; for (int i = 0; i < 16; i++) sum += o[i];
                    o[16] = (byte)((0x55 - sum) & 0xFF);
                    s.Write(o);
                    bool got = false;
                    for (int k = 0; k < 6 && !got; k++)
                    {
                        var r = s.Read();
                        if (r.Length < 10 || r[0] != 8 || r[1] != 4) continue;
                        got = true;
                        int pct = r[6]; bool charging = r[7] != 0; int mv = (r[8] << 8) | r[9];
                        if (!known && (r[2] != 0 || pct < 1 || pct > 100 || mv < 3000 || mv > 4500))
                        {
                            // resposta nao parece bateria: nao e esse protocolo, ignora o aparelho
                            Log.Write($"vendor {dev.VendorID:X4}:{dev.ProductID:X4}: resposta nao reconhecida {BitConverter.ToString(r, 0, Math.Min(r.Length, 17))}");
                            break;
                        }
                        if (r[2] != 0 || pct > 100 || (pct == 0 && mv == 0))
                            list.Add(new Battery(id, name, null, null, "mouse dormindo/desligado"));
                        else
                            list.Add(new Battery(id, name, pct, charging, mv > 0 ? $"{mv / 1000.0:0.00} V" : ""));
                    }
                    if (!got && known) list.Add(new Battery(id, name, null, null, "sem resposta"));
                    else if (!got) Log.Write($"vendor {dev.VendorID:X4}:{dev.ProductID:X4}: sem resposta ao comando de bateria");
                }
            }
            catch (Exception e)
            {
                if (known) list.Add(new Battery(id, name, null, null, e.Message));
                else Log.Write($"vendor {dev.VendorID:X4}:{dev.ProductID:X4}: erro {e.Message}");
            }
        }
        return list;
    }
}

/// <summary>Dispositivos Bluetooth (BLE/Classic) que o Windows expõe com a propriedade de bateria.</summary>
public class BluetoothSource : IBatterySource
{
    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] buf, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint inst, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint inst, ref DEVPROPKEY key, out uint type, byte[]? buf, ref uint size, uint flags);

    static DEVPROPKEY BatteryKey = new() { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
    static DEVPROPKEY NameKey = new() { fmtid = new Guid("b725f130-47ef-101a-a5f1-02608c9eebac"), pid = 10 };
    static DEVPROPKEY ConnectedKey = new() { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

    static byte[]? Prop(uint inst, ref DEVPROPKEY key)
    {
        uint size = 0;
        CM_Get_DevNode_PropertyW(inst, ref key, out _, null, ref size, 0);
        if (size == 0) return null;
        var buf = new byte[size];
        return CM_Get_DevNode_PropertyW(inst, ref key, out _, buf, ref size, 0) == 0 ? buf : null;
    }

    /// <summary>Todos os nos Bluetooth presentes (com ou sem bateria) - so para diagnostico.</summary>
    public static List<string> ListAll()
    {
        var res = new List<string>();
        foreach (var en in new[] { "BTHLE", "BTHENUM" })
        {
            if (CM_Get_Device_ID_List_SizeW(out uint len, en, 0x1 | 0x100) != 0 || len < 2) continue;
            var buf = new char[len];
            if (CM_Get_Device_ID_ListW(en, buf, len, 0x1 | 0x100) != 0) continue;
            foreach (var id in new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (CM_Locate_DevNodeW(out uint inst, id, 0) != 0) continue;
                var n = Prop(inst, ref NameKey);
                var b = Prop(inst, ref BatteryKey);
                string name = n == null ? "?" : Encoding.Unicode.GetString(n).TrimEnd('\0');
                res.Add($"{en} | {name} | bateria={(b != null && b.Length > 0 ? b[0] + "%" : "nao informada")}");
            }
        }
        return res;
    }

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        foreach (var en in new[] { "BTHLE", "BTHENUM" })
        {
            if (CM_Get_Device_ID_List_SizeW(out uint len, en, 0x1 | 0x100) != 0 || len < 2) continue;
            var buf = new char[len];
            if (CM_Get_Device_ID_ListW(en, buf, len, 0x1 | 0x100) != 0) continue;
            foreach (var id in new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (CM_Locate_DevNodeW(out uint inst, id, 0) != 0) continue;
                var b = Prop(inst, ref BatteryKey);
                if (b == null || b.Length == 0) continue;
                var n = Prop(inst, ref NameKey);
                string name = n == null ? "Bluetooth" : Encoding.Unicode.GetString(n).TrimEnd('\0');
                var c = Prop(inst, ref ConnectedKey);
                bool connected = c == null || c.Length == 0 || c[0] != 0;
                list.Add(new Battery("bt:" + id, name, connected ? b[0] : null, null, connected ? "Bluetooth" : "Bluetooth (desconectado)"));
            }
        }
        return list;
    }
}

/// <summary>Controles Xbox / XInput sem fio (nível aproximado: vazio/baixo/médio/cheio).</summary>
public class XInputSource : IBatterySource
{
    [StructLayout(LayoutKind.Sequential)] struct BatInfo { public byte Type; public byte Level; }
    [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint user, byte devType, out BatInfo info);

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        for (uint i = 0; i < 4; i++)
        {
            try
            {
                if (XInputGetBatteryInformation(i, 0, out var bi) != 0) continue;
                if (bi.Type != 2 && bi.Type != 3) continue; // 0 = desconectado, 1 = com fio
                int pct = bi.Level switch { 0 => 5, 1 => 25, 2 => 60, _ => 100 };
                list.Add(new Battery($"xinput:{i}", $"Controle {i + 1}", pct, null, "nível aproximado"));
            }
            catch { }
        }
        return list;
    }
}

/// <summary>Bateria do próprio PC (notebook), se existir.</summary>
public class SystemSource : IBatterySource
{
    public IEnumerable<Battery> Read()
    {
        var ps = SystemInformation.PowerStatus;
        if (ps.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery)) yield break;
        yield return new Battery("system", "Notebook", (int)Math.Round(ps.BatteryLifePercent * 100),
            ps.PowerLineStatus == PowerLineStatus.Online);
    }
}

/// <summary>Aparelhos HID que expoem bateria pelo padrao USB (Battery Strength / Remaining Capacity) em feature reports.</summary>
public class StandardHidSource : IBatterySource
{
    static bool IsBatteryUsage(uint u) => u == 0x00060020 || u == 0x00850066 || u == 0x00850065;

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        var seen = new HashSet<string>();
        foreach (var dev in DeviceList.Local.GetHidDevices())
        {
            if (dev.VendorID == 0x3554) continue; // ja tratado pelo canal de fabricante
            if (dev.GetMaxFeatureReportLength() <= 0) continue;
            try
            {
                var rd = dev.GetReportDescriptor();
                foreach (var rep in rd.FeatureReports)
                {
                    int bit = 0; int found = -1; int bits = 0; uint min = 0, max = 100; bool signed_ = false;
                    foreach (var di in rep.DataItems)
                    {
                        var usages = di.Usages.GetAllValues().ToList();
                        for (int e = 0; e < di.ElementCount; e++)
                        {
                            uint u = usages.Count == 0 ? 0 : usages[Math.Min(e, usages.Count - 1)];
                            if (found < 0 && IsBatteryUsage(u))
                            {
                                found = bit + e * di.ElementBits; bits = di.ElementBits;
                                min = (uint)Math.Max(0, di.LogicalMinimum); max = (uint)Math.Max(1, di.LogicalMaximum);
                                signed_ = di.LogicalMinimum < 0;
                            }
                        }
                        bit += di.ElementBits * di.ElementCount;
                    }
                    if (found < 0 || bits <= 0 || bits > 16) continue;

                    string key = $"hidbat:{dev.VendorID:X4}:{dev.ProductID:X4}";
                    if (!seen.Add(key)) continue;
                    string prod = ""; try { prod = dev.GetProductName() ?? ""; } catch { }
                    string name = prod != "" ? prod : $"HID {dev.VendorID:X4}:{dev.ProductID:X4}";

                    if (!dev.TryOpen(out var s)) continue;
                    using (s)
                    {
                        s.ReadTimeout = 800;
                        var buf = new byte[Math.Max(dev.GetMaxFeatureReportLength(), rep.Length)];
                        buf[0] = (byte)rep.ReportID;
                        s.GetFeature(buf);
                        int start = (rep.ReportID != 0 ? 8 : 0) + found; // dados comecam depois do byte do report id
                        uint raw = 0;
                        for (int i = 0; i < bits; i++)
                        {
                            int b = start + i;
                            if ((buf[b / 8] >> (b % 8) & 1) != 0) raw |= 1u << i;
                        }
                        double pct = max > min ? (raw - min) * 100.0 / (max - min) : raw;
                        if (signed_ || pct < 0 || pct > 100) continue;
                        list.Add(new Battery(key, name, (int)Math.Round(pct), null, "padrão HID"));
                    }
                }
            }
            catch (Exception e) { Log.Write($"hidbat {dev.VendorID:X4}:{dev.ProductID:X4}: {e.Message}"); }
        }
        return list;
    }
}
