using HidSharp;

namespace BatteryTray;

static class HidUtil
{
    public static bool HasUsage(HidDevice dev, uint usage)
    {
        try
        {
            var rd = dev.GetReportDescriptor();
            return rd.DeviceItems.Any(di => di.Usages.GetAllValues().Any(u => u == usage));
        }
        catch { return false; }
    }

    public static string Hex(byte[] b, int max = 16) => BitConverter.ToString(b, 0, Math.Min(b.Length, max));
}

/// <summary>
/// Fone MCHOSE V9 Pro com dongle 2.4G (VID 291D, PID 385D).
/// Protocolo descrito por projetos da comunidade: escreve 55 65 01 na colecao FF90:0001 e a resposta vem como 55 65 [nivel] [estado].
/// Nao foi testado com o aparelho real; por isso tenta duas formas de enquadrar o relatorio e registra no log o que recebe.
/// </summary>
public class MchoseSource : IBatterySource
{
    const int Vid = 0x291D, Pid = 0x385D;
    static string _lastRaw = "";

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        foreach (var dev in DeviceList.Local.GetHidDevices(Vid, Pid))
        {
            if (!HidUtil.HasUsage(dev, 0xFF900001)) continue;
            string id = $"mchose:{Vid:X4}:{Pid:X4}";
            string name = "MCHOSE V9 PRO";
            try
            {
                if (!dev.TryOpen(out var s)) { list.Add(new Battery(id, name, null, null, "dongle ocupado")); break; }
                using (s)
                {
                    s.ReadTimeout = 700; s.WriteTimeout = 700;
                    int len = Math.Max(dev.GetMaxOutputReportLength(), 3);
                    Battery? result = null;
                    for (int frame = 0; frame < 2 && result == null; frame++)
                    {
                        var o = new byte[len];
                        if (frame == 0) { o[0] = 0x55; o[1] = 0x65; o[2] = 0x01; }          // como os projetos da comunidade
                        else { o[1] = 0x55; o[2] = 0x65; o[3] = 0x01; }                      // com byte de report id 0 na frente
                        if (frame == 1 && len < 4) break;
                        try { s.Write(o); } catch (Exception e) { Log.Write($"mchose: escrita {frame} falhou: {e.Message}"); }
                        for (int k = 0; k < 6 && result == null; k++)
                        {
                            byte[] r;
                            try { r = s.Read(); } catch (TimeoutException) { break; }
                            string raw = HidUtil.Hex(r);
                            if (raw != _lastRaw) { _lastRaw = raw; Log.Write($"mchose: resposta (frame {frame}): {raw}"); }
                            result = Parse(r, id, name);
                        }
                    }
                    list.Add(result ?? new Battery(id, name, null, null, "fone desligado ou sem resposta"));
                }
            }
            catch (Exception e)
            {
                Log.Write($"mchose: erro {e.Message}");
                list.Add(new Battery(id, name, null, null, "erro de leitura"));
            }
            break; // um fone por dongle
        }
        return list;
    }

    static Battery? Parse(byte[] r, string id, string name)
    {
        if (r.Length >= 2 && r[0] == 0x00 && r[1] == 0x1A) return new Battery(id, name, null, null, "fone desligado");
        for (int i = 0; i <= 1; i++)
        {
            if (r.Length < i + 4 || r[i] != 0x55 || r[i + 1] != 0x65) continue;
            int level = r[i + 2]; byte state = r[i + 3];
            switch (state)
            {
                case 0x1A: return new Battery(id, name, null, null, "fone desligado");
                // algumas versoes de firmware respondem 02 mesmo carregando: deixa "carregando" desconhecido para o app estimar pela subida do nivel
                case 0x02 when level <= 100: return new Battery(id, name, level, null, "");
                case 0x00 or 0x03:
                    // com o cabo ligado o dongle repete o ultimo nivel de quando o cabo entrou
                    return new Battery(id, name, level is > 0 and <= 100 ? level : null, true, "carregando");
                default:
                    Log.Write($"mchose: estado desconhecido {HidUtil.Hex(r)}");
                    return null;
            }
        }
        return null; // outro tipo de relatorio (ex.: 55 11 02): continua lendo
    }
}

/// <summary>
/// Mouse AJAZZ com dongle 2.4G 8K (VID 3151, ex.: PID 402D e 5007).
/// Protocolo descrito por projetos da comunidade: SetFeature [00 F7 00...] (65 bytes) na colecao FFFF:0002, espera ~30 ms,
/// GetFeature do relatorio 05; o percentual fica no 4o byte. Nao foi testado com o aparelho real.
/// </summary>
public class AjazzSource : IBatterySource
{
    const int Vid = 0x3151;
    static string _lastRaw = "";

    public IEnumerable<Battery> Read()
    {
        var list = new List<Battery>();
        foreach (var dev in DeviceList.Local.GetHidDevices(Vid))
        {
            string prod = ""; try { prod = dev.GetProductName() ?? ""; } catch { }
            // so receptores AJAZZ; o mesmo VID tambem e usado por teclados de outras marcas, que nao devem receber esse comando
            if (!prod.Contains("AJAZZ", StringComparison.OrdinalIgnoreCase)) continue;
            if (dev.GetMaxFeatureReportLength() != 65 || !HidUtil.HasUsage(dev, 0xFFFF0002)) continue;
            string id = $"ajazz:{dev.VendorID:X4}:{dev.ProductID:X4}";
            string name = "Mouse AJAZZ (2.4G)";
            try
            {
                if (!dev.TryOpen(out var s)) { list.Add(new Battery(id, name, null, null, "dongle ocupado")); break; }
                using (s)
                {
                    var req = new byte[65]; req[1] = 0xF7;
                    s.SetFeature(req);
                    Thread.Sleep(30);
                    int? pct = null;
                    foreach (byte rid in new byte[] { 0x05, 0x00 })
                    {
                        var buf = new byte[65]; buf[0] = rid;
                        try { s.GetFeature(buf); }
                        catch (Exception e) { Log.Write($"ajazz: GetFeature {rid:X2} falhou: {e.Message}"); continue; }
                        string raw = HidUtil.Hex(buf, 16);
                        if (raw != _lastRaw) { _lastRaw = raw; Log.Write($"ajazz: resposta (id {rid:X2}): {raw}"); } // so loga quando muda; ajuda a achar o bit de carregando
                        if (buf[3] is >= 1 and <= 100) { pct = buf[3]; break; }
                    }
                    list.Add(pct is int p
                        ? new Battery(id, name, p, null, "")
                        : new Battery(id, name, null, null, "sem leitura (mouse dormindo?)"));
                }
            }
            catch (Exception e)
            {
                Log.Write($"ajazz: erro {e.Message}");
                list.Add(new Battery(id, name, null, null, "erro de leitura"));
            }
            break; // um mouse por dongle
        }
        return list;
    }
}
