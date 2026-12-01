using System.Runtime.InteropServices;

namespace BatteryTray;

public class SettingsForm : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static readonly Color Bg = Color.FromArgb(30, 30, 33);
    static readonly Color Panel = Color.FromArgb(40, 40, 44);
    static readonly Color Fg = Color.FromArgb(235, 235, 235);
    static readonly Color Dim = Color.FromArgb(140, 140, 148);
    static readonly Color Line = Color.FromArgb(58, 58, 64);
    static readonly Color Sel = Color.FromArgb(52, 62, 82);
    static readonly Color Input = Color.FromArgb(50, 50, 56);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int on = 1;
        DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int)); // barra de titulo escura
    }

    readonly TrayApp _app;
    readonly DataGridView _g = new();
    bool _loading;
    bool _forceClose;
    readonly Label _empty;

    readonly DataGridViewImageColumn _cIcon = new() { HeaderText = "", Width = 56, ReadOnly = true, ImageLayout = DataGridViewImageCellLayout.Normal };
    static readonly string[] Places = { "Nenhum", "Bandeja", "Barra de tarefas", "Ambos" };
    readonly DataGridViewComboBoxColumn _cWhere = new() { HeaderText = "Mostrar em", Width = 150, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing };
    readonly DataGridViewTextBoxColumn _cName = new() { HeaderText = "Nome", FillWeight = 100, MinimumWidth = 160 };
    readonly DataGridViewComboBoxColumn _cType = new() { HeaderText = "Tipo", Width = 110, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing };
    readonly DataGridViewTextBoxColumn _cBat = new() { HeaderText = "Bateria", Width = 80, ReadOnly = true };
    readonly DataGridViewTextBoxColumn _cInfo = new() { HeaderText = "Detalhe", FillWeight = 60, MinimumWidth = 100, ReadOnly = true };
    readonly DataGridViewButtonColumn _cDel = new() { HeaderText = "", Text = "Remover", UseColumnTextForButtonValue = true, FlatStyle = FlatStyle.Flat, FillWeight = 14, MinimumWidth = 90, ReadOnly = true };

    public SettingsForm(TrayApp app)
    {
        _app = app;
        Text = "Monitor de bateria";
        Font = new Font("Segoe UI", 10f);
        BackColor = Bg;
        ForeColor = Fg;
        ClientSize = new Size(940, 420);
        MinimumSize = new Size(800, 320);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = IconFactory.Render("Outro", null, false, true, false);

        var hint = new Label
        {
            Dock = DockStyle.Top, Height = 36, Padding = new Padding(12, 10, 12, 0),
            Text = "Clique no Nome para renomear e no Tipo para mudar o desenho do ícone. \"Remover\" tira da lista um aparelho desconectado; se ele conectar de novo, aparece outra vez.",
            ForeColor = Dim,
        };

        _cType.Items.AddRange(DeviceTypes.All);
        _cWhere.Items.AddRange(Places);
        _g.Columns.AddRange(_cIcon, _cWhere, _cName, _cType, _cBat, _cInfo, _cDel);
        _cDel.DefaultCellStyle.BackColor = Input;
        _cDel.DefaultCellStyle.ForeColor = Fg;
        _cDel.DefaultCellStyle.SelectionBackColor = Input;
        _cDel.DefaultCellStyle.SelectionForeColor = Fg;
        _cDel.DefaultCellStyle.Padding = new Padding(6, 8, 6, 8);
        _cIcon.FillWeight = 12; _cIcon.MinimumWidth = 50;
        _cWhere.FillWeight = 26; _cWhere.MinimumWidth = 150;
        _cName.FillWeight = 42; _cName.MinimumWidth = 150;
        _cType.FillWeight = 20; _cType.MinimumWidth = 100;
        _cBat.FillWeight = 16; _cBat.MinimumWidth = 80;
        _cInfo.FillWeight = 40; _cInfo.MinimumWidth = 120;
        _g.Dock = DockStyle.Fill;
        _g.BackgroundColor = Bg;
        _g.GridColor = Line;
        _g.BorderStyle = BorderStyle.None;
        _g.DefaultCellStyle.BackColor = Bg;
        _g.DefaultCellStyle.ForeColor = Fg;
        _g.AlternatingRowsDefaultCellStyle.BackColor = Bg;
        _g.AllowUserToAddRows = false;
        _g.AllowUserToDeleteRows = false;
        _g.AllowUserToResizeRows = false;
        _g.RowHeadersVisible = false;
        _g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _g.MultiSelect = false;
        _g.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        _g.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex == _cDel.Index)
            {
                if (_g.Rows[e.RowIndex].Tag is not string rid) return;
                string rname = _g.Rows[e.RowIndex].Cells[_cName.Index].Value as string ?? rid;
                BeginInvoke(() =>
                {
                    if (_app.IsConnected(rid))
                    {
                        MessageBox.Show(this, $"\"{rname}\" está conectado agora. Desconecte o aparelho para poder remover; se ele continuar conectado, volta sozinho para a lista.",
                            "Remover aparelho", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    var ok = MessageBox.Show(this, $"Remover \"{rname}\" da lista?\nO nome e as escolhas de ícone e local serão apagados. Se o aparelho conectar de novo, ele aparece como novo.",
                        "Remover aparelho", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                    if (ok == DialogResult.Yes) _app.RemoveDevice(rid);
                });
                return;
            }
            if (e.ColumnIndex == _cName.Index || e.ColumnIndex == _cType.Index || e.ColumnIndex == _cWhere.Index)
            {
                _g.CurrentCell = _g.Rows[e.RowIndex].Cells[e.ColumnIndex];
                _g.BeginEdit(true);
                if (e.ColumnIndex != _cName.Index && _g.EditingControl is ComboBox cb) cb.DroppedDown = true;
            }
        };
        _g.RowTemplate.Height = 44;
        _g.ColumnHeadersHeight = 34;
        _g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _g.EnableHeadersVisualStyles = false;
        _g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        _g.ColumnHeadersDefaultCellStyle.BackColor = Panel;
        _g.ColumnHeadersDefaultCellStyle.ForeColor = Dim;
        _g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Panel;
        _g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Dim;
        _g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _g.DefaultCellStyle.SelectionBackColor = Sel;
        _g.DefaultCellStyle.SelectionForeColor = Fg;
        _g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _g.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_g.IsCurrentCellDirty && (_g.CurrentCell is DataGridViewCheckBoxCell || _g.CurrentCell is DataGridViewComboBoxCell))
                _g.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _g.CellValueChanged += OnCellChanged;
        _g.DataError += (_, e) => e.ThrowException = false;

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(10, 10, 10, 0), WrapContents = false, BackColor = Panel };
        var auto = new CheckBox { Text = "Iniciar com o Windows", AutoSize = true, Checked = Settings.Autostart, Margin = new Padding(3, 5, 24, 0) };
        auto.CheckedChanged += (_, _) =>
        {
            Settings.Autostart = auto.Checked;
            _app.Cfg.AutostartEnabled = auto.Checked;
            _app.Cfg.Save();
        };
        var every = new NumericUpDown { Minimum = 10, Maximum = 3600, Value = Math.Clamp(app.Cfg.IntervalSeconds, 10, 3600), Width = 64, BackColor = Input, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle };
        every.ValueChanged += (_, _) => _app.SetInterval((int)every.Value);
        var btn = new Button { Text = "Atualizar agora", AutoSize = true, Margin = new Padding(24, 0, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = Input, ForeColor = Fg, Padding = new Padding(8, 0, 8, 0) };
        btn.FlatAppearance.BorderColor = Line;
        btn.Click += (_, _) => _app.RefreshNow();

        bottom.Controls.Add(auto);
        bottom.Controls.Add(new Label { Text = "Atualizar a cada", AutoSize = true, Margin = new Padding(3, 7, 3, 0) });
        bottom.Controls.Add(every);
        bottom.Controls.Add(new Label { Text = "s", AutoSize = true, Margin = new Padding(0, 7, 20, 0) });
        bottom.Controls.Add(new Label { Text = "Avisos em 20%, 15%, 10% e 5%", AutoSize = true, Margin = new Padding(3, 7, 0, 0), ForeColor = Dim });
        bottom.Controls.Add(btn);

        _empty = new Label
        {
            Dock = DockStyle.Top, Height = 0, Visible = false, Padding = new Padding(12, 6, 12, 6), ForeColor = Color.FromArgb(235, 190, 90),
            Text = "Nenhum aparelho com bateria foi encontrado neste PC.\n" +
                   "Mouses Bluetooth, controles Xbox e a bateria do notebook são detectados sozinhos. Mouse com dongle 2.4G só funciona no modelo compatível (chip VID 3554).",
        };

        Controls.Add(_g);
        Controls.Add(_empty);
        Controls.Add(hint);
        Controls.Add(bottom);

        _app.Updated += Reload;
        VisibleChanged += (_, _) => { if (Visible) Reload(); };
        Reload();
    }

    static Bitmap Glyph(string type) => IconFactory.GlyphBitmap(type, Color.FromArgb(215, 215, 220));

    void Reload()
    {
        if (!Visible && IsHandleCreated) return;
        if (_g.IsCurrentCellInEditMode) return;
        _loading = true;
        try
        {
            string? selected = _g.CurrentRow?.Tag as string;
            _g.Rows.Clear();
            foreach (var r in _app.GetRows())
            {
                int i = _g.Rows.Add(Glyph(r.Type), Places[(r.Show ? 1 : 0) + (r.ShowBand ? 2 : 0)], r.Name, r.Type, r.Battery, r.Detail, "Remover");
                _g.Rows[i].Tag = r.Id;
                if (!r.Connected) _g.Rows[i].DefaultCellStyle.ForeColor = Dim;
                if (r.Id == selected) _g.CurrentCell = _g.Rows[i].Cells[_cBat.Index];
            }
            if (selected == null) { _g.CurrentCell = null; _g.ClearSelection(); }
            bool none = _g.Rows.Count == 0;
            _empty.Visible = none;
            _empty.Height = none ? 62 : 0;
        }
        finally { _loading = false; }
    }

    void OnCellChanged(object? s, DataGridViewCellEventArgs e)
    {
        if (_loading || e.RowIndex < 0) return;
        var row = _g.Rows[e.RowIndex];
        if (row.Tag is not string id) return;
        if (e.ColumnIndex == _cWhere.Index && row.Cells[e.ColumnIndex].Value is string place)
        {
            int idx = Math.Max(0, Array.IndexOf(Places, place)); // bit 1 = bandeja, bit 2 = barra de tarefas
            _app.SetPlacement(id, (idx & 1) != 0, (idx & 2) != 0);
        }
        else if (e.ColumnIndex == _cName.Index) _app.SetName(id, row.Cells[e.ColumnIndex].Value as string);
        else if (e.ColumnIndex == _cType.Index && row.Cells[e.ColumnIndex].Value is string t)
        {
            _app.SetType(id, t);
            _loading = true;
            row.Cells[_cIcon.Index].Value = Glyph(t);
            _loading = false;
        }
    }

    public void ForceClose() { _forceClose = true; Close(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_forceClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }
}
