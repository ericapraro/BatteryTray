namespace BatteryTray;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception);

        Log.Reset();
        Log.Write($"--- inicio v1 | {Environment.OSVersion} | 64bit={Environment.Is64BitProcess} | args=[{string.Join(' ', args)}] | {Environment.ProcessPath}");
        try
        {
            ApplicationConfiguration.Initialize();

            if (args.Length >= 2 && args[0] == "--preview")
            {
                Preview(args[1]);
                return;
            }

            using var mutex = new Mutex(true, "BatteryTray.SingleInstance", out bool first);
            Log.Write($"mutex primeira instancia = {first}");
            if (!first)
            {
                // ja esta rodando: abre a janela da instancia que ja existe nao e possivel daqui, avisa o usuario
                if (!args.Contains("--tray"))
                    MessageBox.Show("O Monitor de bateria já está rodando.\nProcure o ícone ao lado do relógio ou na bandeja (seta \"^\").",
                        "Monitor de bateria", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var app = new TrayApp(showWindow: !args.Contains("--tray"));
            Log.Write("TrayApp criado, entrando no loop de mensagens");
            Application.Run(app);
            Log.Write("loop de mensagens terminou");
        }
        catch (Exception e) { Log.Write("ERRO: " + e); Report(e); }
    }

    static void Report(Exception? ex)
    {
        string path = "";
        Log.Write("ERRO NAO TRATADO: " + ex);
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryTray");
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "error.log");
            File.AppendAllText(path, $"{DateTime.Now:G}\n{ex}\n\n");
        }
        catch { }
        try
        {
            MessageBox.Show($"O Monitor de bateria encontrou um erro:\n\n{ex?.Message}\n\nDetalhes salvos em:\n{path}",
                "Monitor de bateria", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    // gera uma folha com exemplos de icones (para conferir o visual)
    static void Preview(string path)
    {
        var types = DeviceTypes.All;
        var levels = new int?[] { 100, 85, 55, 20, 8 };
        using var sheet = new Bitmap(types.Length * 140, levels.Length * 140 + 140);
        using var g = Graphics.FromImage(sheet);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.Clear(Color.FromArgb(32, 32, 32));
        for (int t = 0; t < types.Length; t++)
            for (int l = 0; l < levels.Length; l++)
            {
                using var ic = IconFactory.Render(types[t], levels[l], l == 1, false, false);
                using var bm = ic.ToBitmap();
                g.DrawImage(bm, t * 140 + 4, l * 140 + 4, 128, 128);
            }
        sheet.Save(path);
    }
}
