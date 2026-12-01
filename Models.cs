namespace BatteryTray;

public record Battery(string Id, string Name, int? Percent, bool? Charging, string Detail = "");

public interface IBatterySource
{
    IEnumerable<Battery> Read();
}

public static class Log
{
    static readonly string FilePath = Path.Combine(Path.GetTempPath(), "batterytray-log.txt");

    public static string Path_ => FilePath;

    public static void Reset()
    {
        try { if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 200_000) File.Delete(FilePath); } catch { }
    }

    public static void Write(string msg)
    {
        try { File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch { }
    }
}

public static class DeviceTypes
{
    public static readonly string[] All = { "Mouse", "Teclado", "Fone", "Controle", "Notebook", "Outro" };

    public static string Guess(string id, string name)
    {
        if (id.StartsWith("compx:") || id.StartsWith("ajazz:")) return "Mouse";
        if (id.StartsWith("mchose:")) return "Fone";
        if (id.StartsWith("xinput:")) return "Controle";
        if (id == "system") return "Notebook";
        var n = name.ToLowerInvariant();
        if (n.Contains("mouse")) return "Mouse";
        if (n.Contains("keyboard") || n.Contains("teclado") || n.Contains("kbd") || n.Contains("keys")) return "Teclado";
        if (n.Contains("head") || n.Contains("fone") || n.Contains("buds") || n.Contains("airpods") || n.Contains("earb") || n.Contains("audio")) return "Fone";
        if (n.Contains("gamepad") || n.Contains("controller") || n.Contains("controle") || n.Contains("xbox") || n.Contains("dualsense") || n.Contains("dualshock")) return "Controle";
        return "Outro";
    }
}
