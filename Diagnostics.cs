using HidSharp;

namespace BatteryTray;

/// <summary>Grava no log os dispositivos que o PC enxerga, para entender por que um aparelho nao aparece.</summary>
public static class Diagnostics
{
    public static void Dump()
    {
        try
        {
            Log.Write("== diagnostico: dispositivos HID ==");
            var groups = DeviceList.Local.GetHidDevices()
                .GroupBy(d => (d.VendorID, d.ProductID))
                .OrderBy(g => g.Key.VendorID).ThenBy(g => g.Key.ProductID);
            foreach (var g in groups)
            {
                var d = g.First();
                string name = "?", maker = "?";
                try { name = d.GetProductName(); } catch { }
                try { maker = d.GetManufacturer(); } catch { }
                Log.Write($"HID {g.Key.VendorID:X4}:{g.Key.ProductID:X4} | {name} | {maker} | interfaces={g.Count()}");
                foreach (var x in g)
                {
                    string usages = "?", ids = "";
                    try
                    {
                        var rd = x.GetReportDescriptor();
                        usages = string.Join(",", rd.DeviceItems.SelectMany(di => di.Usages.GetAllValues()).Select(u => u.ToString("X8")).Distinct());
                        var outIds = rd.OutputReports.Select(r => r.ReportID).Distinct();
                        var featIds = rd.FeatureReports.Select(r => r.ReportID).Distinct();
                        ids = $"out_ids=[{string.Join(",", outIds)}] feat_ids=[{string.Join(",", featIds)}]";
                    }
                    catch { }
                    // so interfaces de fabricante (pagina FFxx) ou com canal longo interessam; as demais viram uma linha curta
                    Log.Write($"    in={x.GetMaxInputReportLength()} out={x.GetMaxOutputReportLength()} feat={x.GetMaxFeatureReportLength()} usos=[{usages}] {ids}");
                }
            }
        }
        catch (Exception e) { Log.Write("diagnostico HID falhou: " + e.Message); }

        try
        {
            Log.Write("== diagnostico: Bluetooth ==");
            foreach (var line in BluetoothSource.ListAll()) Log.Write(line);
        }
        catch (Exception e) { Log.Write("diagnostico Bluetooth falhou: " + e.Message); }
        Log.Write("== fim do diagnostico ==");
    }
}
