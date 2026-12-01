using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace BatteryTray;

public class DevCfg
{
    public string? CustomName { get; set; }
    public string Type { get; set; } = "Outro";
    public bool Show { get; set; }        // icone na bandeja
    public bool ShowBand { get; set; }    // icone ao lado do relogio
    public string LastName { get; set; } = "";
    public int? WarnedLevel { get; set; } // menor nivel de aviso ja mostrado
}

public class Settings
{
    public Dictionary<string, DevCfg> Devices { get; set; } = new();
    public bool Initialized { get; set; }
    public bool BandMigrated { get; set; }
    public bool AutostartDefaulted { get; set; }   // legado
    public bool AutostartEnabled { get; set; } = true; // preferencia do usuario
    public int IntervalSeconds { get; set; } = 60;
    public int LowPercent { get; set; } = 15;

    // formato antigo (migracao)
    public List<string>? Selected { get; set; }
    public Dictionary<string, string>? Names { get; set; }

    [JsonIgnore] public bool IsNew { get; set; }

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryTray");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        Settings s;
        try { s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings { IsNew = true }; }
        catch { s = new Settings { IsNew = true }; }

        if (s.Selected != null && s.Devices.Count == 0)
        {
            foreach (var (id, name) in s.Names ?? new())
                s.Devices[id] = new DevCfg { LastName = name, Type = DeviceTypes.Guess(id, name), Show = s.Selected.Contains(id) };
            s.Initialized = true;
        }
        s.Selected = null; s.Names = null;
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var opt = new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, opt));
        }
        catch { }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string AutostartExpected => $"\"{Environment.ProcessPath}\" --tray";

    public static string? AutostartCurrent
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("BatteryTray") as string; }
    }

    public static bool Autostart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("BatteryTray") != null; }
        set
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            if (value) k.SetValue("BatteryTray", AutostartExpected);
            else k.DeleteValue("BatteryTray", false);
        }
    }
}
