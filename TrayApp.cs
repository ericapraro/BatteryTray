namespace BatteryTray;

public record DeviceRow(string Id, string Name, string Type, bool Show, bool ShowBand, string Battery, string Detail, bool Connected);

public class TrayApp : ApplicationContext
{
    const string AppId = "_app";
    static readonly int[] WarnLevels = { 20, 15, 10, 5 };

    readonly IBatterySource[] _sources = { new CompxDongleSource(), new MchoseSource(), new AjazzSource(), new StandardHidSource(), new BluetoothSource(), new XInputSource(), new SystemSource() };
    readonly Settings _cfg = Settings.Load();
    readonly Dictionary<string, Battery> _devices = new();
    readonly Dictionary<string, int> _lastPct = new();
    readonly Dictionary<string, bool> _inferredCharging = new(); // para aparelhos que nao informam se estao carregando
    readonly Dictionary<string, int> _misses = new();            // leituras seguidas sem nivel
    readonly Dictionary<string, NotifyIcon> _icons = new();
    readonly ContextMenuStrip _menu = new();
    readonly System.Windows.Forms.Timer _timer = new();
    readonly System.Windows.Forms.Timer _bandTimer = new();
    readonly Dictionary<IntPtr, BandForm> _bands = new(); // uma janela por barra de tarefas (monitor)
    SettingsForm? _form;
    bool _busy;

    public Settings Cfg => _cfg;
    public event Action? Updated;

    public TrayApp(bool showWindow)
    {
        // migracao: quem ja mostrava na bandeja passa a mostrar tambem ao lado do relogio
        if (!_cfg.BandMigrated)
        {
            foreach (var d in _cfg.Devices.Values) if (d.Show) d.ShowBand = true;
            _cfg.BandMigrated = true;
        }
        // iniciar com o Windows: ligado por padrao; a cada abertura confere se a entrada do registro
        // ainda existe e aponta para este exe (se foi apagada ou o exe mudou de pasta, conserta)
        try
        {
            Log.Write($"autostart: preferencia={_cfg.AutostartEnabled} registro=[{Settings.AutostartCurrent}] esperado=[{Settings.AutostartExpected}]");
            if (_cfg.AutostartEnabled && Settings.AutostartCurrent != Settings.AutostartExpected)
            {
                Settings.Autostart = true;
                Log.Write("autostart: entrada do registro recriada");
            }
        }
        catch (Exception e) { Log.Write("ERRO autostart: " + e.Message); }
        _cfg.Save();

        _timer.Interval = Math.Max(10, _cfg.IntervalSeconds) * 1000;
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        _bandTimer.Interval = 700;
        _bandTimer.Tick += (_, _) => UpdateBand();
        _bandTimer.Start();

        Log.Write($"config ok (novo={_cfg.IsNew}, aparelhos={_cfg.Devices.Count}), timers iniciados");
        BuildMenu();
        SyncIcons();
        Log.Write($"icones da bandeja: {_icons.Count}");
        Refresh();
        if (showWindow || _cfg.IsNew) ShowWindow();
        Task.Run(Diagnostics.Dump);
        Log.Write("construtor do TrayApp terminou");
    }

    // ---------- janela ----------
    public void ShowWindow()
    {
        try
        {
            Log.Write("ShowWindow");
            _form ??= new SettingsForm(this);
            if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;

            // garante que a janela cai dentro de algum monitor
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(_form.Bounds)))
            {
                var wa = Screen.PrimaryScreen!.WorkingArea;
                _form.StartPosition = FormStartPosition.Manual;
                _form.Location = new Point(wa.X + Math.Max(0, (wa.Width - _form.Width) / 2), wa.Y + Math.Max(0, (wa.Height - _form.Height) / 2));
            }

            if (!_form.Visible) _form.Show();
            _form.Activate();
            _form.BringToFront();
            Log.Write($"janela visivel={_form.Visible} bounds={_form.Bounds} tela={Screen.PrimaryScreen?.Bounds}");
        }
        catch (Exception e) { Log.Write("ERRO ShowWindow: " + e); }
    }

    // ---------- API para a janela ----------
    public List<DeviceRow> GetRows()
    {
        var ids = _devices.Keys.Concat(_cfg.Devices.Keys).Distinct();
        var rows = new List<DeviceRow>();
        foreach (var id in ids)
        {
            _devices.TryGetValue(id, out var b);
            var dc = _cfg.Devices.GetValueOrDefault(id) ?? new DevCfg { LastName = b?.Name ?? id, Type = "Outro" };
            string bat = b?.Percent is int p ? $"{p}%{(b.Charging == true ? " ⚡" : "")}" : "—";
            string detail = b == null ? "desconectado" : b.Detail;
            rows.Add(new DeviceRow(id, DisplayName(id), dc.Type, dc.Show, dc.ShowBand, bat, detail, b != null));
        }
        return rows.OrderByDescending(r => r.Connected).ThenBy(r => r.Name).ToList();
    }

    public void SetPlacement(string id, bool tray, bool taskbar)
    {
        var dc = Ensure(id);
        dc.Show = tray; dc.ShowBand = taskbar;
        Commit();
    }
    public void SetName(string id, string? name) { Ensure(id).CustomName = string.IsNullOrWhiteSpace(name) ? null : name.Trim(); Commit(); }
    public void SetType(string id, string type) { Ensure(id).Type = type; Commit(); }
    public void RefreshNow() => Refresh();

    public bool IsConnected(string id) => _devices.ContainsKey(id);

    /// <summary>Tira da lista um aparelho desconectado. Se ele conectar de novo, volta como novo. Retorna false se estiver conectado.</summary>
    public bool RemoveDevice(string id)
    {
        if (_devices.ContainsKey(id)) return false;
        _cfg.Devices.Remove(id);
        _lastPct.Remove(id);
        _inferredCharging.Remove(id);
        _misses.Remove(id);
        Commit();
        Updated?.Invoke();
        return true;
    }

    public void SetInterval(int seconds)
    {
        _cfg.IntervalSeconds = Math.Clamp(seconds, 10, 3600);
        _timer.Interval = _cfg.IntervalSeconds * 1000;
        _cfg.Save();
    }

    void Commit() { _cfg.Save(); SyncIcons(); UpdateBand(); }

    DevCfg Ensure(string id, string? name = null)
    {
        if (!_cfg.Devices.TryGetValue(id, out var dc))
        {
            string n = name ?? _devices.GetValueOrDefault(id)?.Name ?? id;
            dc = new DevCfg { LastName = n, Type = DeviceTypes.Guess(id, n) };
            _cfg.Devices[id] = dc;
        }
        return dc;
    }

    string DisplayName(string id)
    {
        if (_cfg.Devices.TryGetValue(id, out var dc))
            return string.IsNullOrWhiteSpace(dc.CustomName) ? (dc.LastName != "" ? dc.LastName : id) : dc.CustomName!;
        return _devices.GetValueOrDefault(id)?.Name ?? id;
    }

    // ---------- leitura ----------
    async void Refresh()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var found = await Task.Run(ReadAll);
            Log.Write($"leitura: {found.Count} aparelho(s) [{string.Join(", ", found.Select(f => f.Name))}]");
            Apply(found);
        }
        catch (Exception e) { Log.Write("ERRO Refresh: " + e); }
        finally { _busy = false; }
    }

    List<Battery> ReadAll()
    {
        var all = new List<Battery>();
        foreach (var s in _sources)
            try { all.AddRange(s.Read()); } catch (Exception e) { Log.Write($"ERRO fonte {s.GetType().Name}: {e.Message}"); }
        return all;
    }

    void Apply(List<Battery> found)
    {
        _devices.Clear();
        foreach (var found1 in found)
        {
            var b = found1;
            if (b.Percent is int p)
            {
                // aparelho que nao informa "carregando": se o nivel subiu esta carregando; se desceu, nao; se igual, mantem
                if (b.Charging == null)
                {
                    bool was = _inferredCharging.GetValueOrDefault(b.Id);
                    bool now = _lastPct.TryGetValue(b.Id, out var prev) ? (p > prev ? true : p < prev ? false : was) : false;
                    _inferredCharging[b.Id] = now;
                    if (now) b = b with { Charging = true, Detail = string.IsNullOrEmpty(b.Detail) ? "carregando (estimado)" : b.Detail + " · carregando (estimado)" };
                }
                else _inferredCharging[b.Id] = false;
                _lastPct[b.Id] = p;
                _misses[b.Id] = 0;
            }
            else if (_lastPct.TryGetValue(b.Id, out var last))
            {
                // sem nivel: falha passada (sem resposta/leitura/erro) ou carregando com nivel congelado -> mantem o ultimo nivel colorido por 3 leituras
                bool transient = b.Detail.StartsWith("sem ") || b.Detail.StartsWith("erro");
                int n = _misses.GetValueOrDefault(b.Id) + 1;
                _misses[b.Id] = n;
                if ((b.Charging == true) || (transient && n <= 3))
                    b = b with { Percent = last, Detail = (b.Detail == "" ? "" : b.Detail + " · ") + "último nível" };
            }
            _devices[b.Id] = b;
            Ensure(b.Id, b.Name).LastName = b.Name;
        }
        if (!_cfg.Initialized && found.Count > 0)
        {
            var first = found.FirstOrDefault(b => b.Id.StartsWith("compx:")) ?? found[0];
            _cfg.Devices[first.Id].Show = true;
            _cfg.Devices[first.Id].ShowBand = true;
            _cfg.Initialized = true;
        }
        _cfg.Save();
        SyncIcons();
        UpdateBand();
        CheckLow();
        Updated?.Invoke();
    }

    void CheckLow()
    {
        bool changed = false;
        foreach (var (id, dc) in _cfg.Devices)
        {
            if (!_devices.TryGetValue(id, out var b) || b.Percent is not int p) continue;

            // carregando ou bateria recuperada: rearma os avisos
            if (b.Charging == true || p > WarnLevels[0] + 5)
            {
                if (dc.WarnedLevel != null) { dc.WarnedLevel = null; changed = true; }
                continue;
            }
            if (!dc.Show && !dc.ShowBand) continue;

            // nivel mais grave ja atingido (20, 15, 10 ou 5)
            int? hit = null;
            foreach (var l in WarnLevels) if (p <= l) hit = l;
            if (hit is not int level) continue;
            if (dc.WarnedLevel is int done && level >= done) continue;

            dc.WarnedLevel = level; changed = true;
            var icon = _icons.TryGetValue(id, out var own) ? own : _icons.Values.FirstOrDefault();
            icon?.ShowBalloonTip(6000, "Bateria baixa", $"{DisplayName(id)}: {p}%", level <= 10 ? ToolTipIcon.Error : ToolTipIcon.Warning);
        }
        if (changed) _cfg.Save();
    }

    // ---------- visual de cada aparelho ----------
    (string type, int? pct, bool charging, bool stale, string tip) Visual(string id)
    {
        string type = _cfg.Devices.TryGetValue(id, out var dc) ? dc.Type : "Outro";
        string name = DisplayName(id);
        if (_devices.TryGetValue(id, out var b))
        {
            bool charging = b.Charging == true;
            if (b.Percent is int p)
                return (type, p, charging, false, $"{name}: {p}%{(charging ? " (carregando)" : "")}");
            int? last = _lastPct.TryGetValue(id, out var lp) ? lp : null;
            return (type, last, charging, true, $"{name}: {b.Detail}{(last != null ? $" (último: {last}%)" : "")}");
        }
        int? last2 = _lastPct.TryGetValue(id, out var lp2) ? lp2 : null;
        return (type, last2, false, true, $"{name}: desconectado{(last2 != null ? $" (último: {last2}%)" : "")}");
    }

    // ---------- ao lado do relogio ----------
    void UpdateBand()
    {
        try
        {
            var items = new List<BandItem>();
            foreach (var (id, dc) in _cfg.Devices)
            {
                if (!dc.ShowBand) continue;
                var v = Visual(id);
                items.Add(new BandItem(v.type, v.pct, v.charging, v.stale));
            }
            var taskbars = BandForm.Taskbars();
            foreach (var tb in taskbars)
            {
                if (!_bands.TryGetValue(tb, out var f))
                    _bands[tb] = f = new BandForm(ShowWindow, pt => _menu.Show(pt));
                f.Sync(tb, items);
            }
            foreach (var gone in _bands.Keys.Where(k => !taskbars.Contains(k)).ToList())
            {
                _bands[gone].Dispose();
                _bands.Remove(gone);
            }
        }
        catch (Exception e)
        {
            Log.Write("ERRO UpdateBand: " + e);
        }
    }

    // ---------- bandeja ----------
    void BuildMenu()
    {
        _menu.Items.Clear();
        var open = new ToolStripMenuItem("Abrir janela") { Font = new Font(SystemFonts.MenuFont!, FontStyle.Bold) };
        open.Click += (_, _) => ShowWindow();
        _menu.Items.Add(open);
        var refresh = new ToolStripMenuItem("Atualizar agora");
        refresh.Click += (_, _) => Refresh();
        _menu.Items.Add(refresh);
        _menu.Items.Add(new ToolStripSeparator());
        var exit = new ToolStripMenuItem("Sair");
        exit.Click += (_, _) => Quit();
        _menu.Items.Add(exit);
    }

    void SyncIcons()
    {
        var want = _cfg.Devices.Where(kv => kv.Value.Show).Select(kv => kv.Key).ToList();
        // sem nenhum icone na bandeja e nada ao lado do relogio: deixa um icone generico para abrir o app
        if (want.Count == 0 && !_cfg.Devices.Values.Any(d => d.ShowBand)) want.Add(AppId);
        bool light = IconFactory.TaskbarLight();

        foreach (var gone in _icons.Keys.Where(k => !want.Contains(k)).ToList())
        {
            var old = _icons[gone];
            old.Visible = false; old.Icon?.Dispose(); old.Dispose();
            _icons.Remove(gone);
        }
        foreach (var id in want)
        {
            if (!_icons.TryGetValue(id, out var ni))
            {
                ni = new NotifyIcon { ContextMenuStrip = _menu };
                ni.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
                _icons[id] = ni;
            }

            string type = "Outro"; int? pct = null; bool charging = false, stale = true; string tip;
            if (id == AppId) tip = "Monitor de bateria - clique para escolher dispositivos";
            else (type, pct, charging, stale, tip) = Visual(id);

            var prev = ni.Icon;
            ni.Icon = IconFactory.Render(type, pct, charging, stale, light);
            prev?.Dispose();
            ni.Text = tip.Length > 127 ? tip[..127] : tip;
            ni.Visible = true;
        }
    }

    void Quit()
    {
        _timer.Stop();
        _bandTimer.Stop();
        foreach (var ni in _icons.Values) { ni.Visible = false; ni.Dispose(); }
        foreach (var f in _bands.Values) f.Dispose();
        _form?.ForceClose();
        ExitThread();
    }
}
