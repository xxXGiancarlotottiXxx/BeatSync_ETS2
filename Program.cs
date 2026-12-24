using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace BeatSyncETS2;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class UserSettings
{
    public string Mode { get; set; } = "Segui la canzone";
    public string DeviceId { get; set; } = "";
    public string Language { get; set; } = "en";
    public string KeyLeft { get; set; } = "";
    public string KeyRight { get; set; } = "";
    public string KeyHazard { get; set; } = "";
    public string KeyFlash { get; set; } = "";
    public string KeyLights { get; set; } = "";
    public int Sensitivity { get; set; } = 125;
    public int CooldownMs { get; set; } = 320;
    public bool EnableHazard { get; set; }
    public string HazardKey { get; set; } = "";
    public bool EnableSupplementary { get; set; }
    public string SupplementaryKey { get; set; } = "";
    public bool EnableHighBeam { get; set; }
    public string HighBeamKey { get; set; } = "";
    public bool EnableAux { get; set; }
    public string AuxKey { get; set; } = "";
    public bool EnableLightMode { get; set; }
    public string LightModeKey { get; set; } = "";
    public bool EnableLightFlash { get; set; }
    public string LightFlashKey { get; set; } = "";
    public bool OnlyWhenGameFocused { get; set; } = true;
}

public sealed class MainForm : Form
{
    private readonly Button toggleButton = new() { Text = "AVVIA BEATSYNC", AutoSize = true, Height = 38 };
    private readonly Label statusLabel = new() { Text = "Pronto", AutoSize = true, ForeColor = Color.DimGray };
    private readonly Label eventLabel = new() { Text = "In attesa del beat", AutoSize = true };
    private readonly ProgressBar levelBar = new() { Dock = DockStyle.Fill, Height = 22, Maximum = 100 };
    private readonly NumericUpDown sensitivityInput = new() { Minimum = 40, Maximum = 300, Value = 125, Width = 90 };
    private readonly NumericUpDown cooldownInput = new() { Minimum = 180, Maximum = 1500, Increment = 20, Value = 320, Width = 90 };
    private readonly CheckBox focusOnlyInput = new() { Text = "Invia i comandi solo quando ETS2 / HaulMP è in primo piano", Checked = true, AutoSize = true };
    private readonly Dictionary<string, (CheckBox Enabled, TextBox Key)> actionInputs = new();
    private readonly System.Windows.Forms.Timer uiTimer = new() { Interval = 100 };
    private WasapiCapture? capture;

    // Come WasapiLoopbackCapture, ma con un buffer di 20 ms invece di 100: meno ritardo.
    private sealed class FastLoopback : WasapiCapture
    {
        public FastLoopback(MMDevice device) : base(device, false, 20) { }
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }
    private readonly ComboBox modeInput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox deviceInput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly Button stopButton = new() { Text = "STOP (tasto Pausa)", Width = 150, Height = 38, BackColor = Color.Firebrick, ForeColor = Color.White };
    private readonly object keyLock = new();
    private readonly HashSet<string> pendingToggles = new(StringComparer.OrdinalIgnoreCase);
    private bool loading = true;
    private const string FollowMode = "Segui la canzone";
    private double lp2, lowSum, restSum;
    private int blockCount, age, histPos;
    private readonly double[][] history = { new double[120], new double[120] };
    private ushort heldKey;
    private volatile bool lit;
    private DateTime lastRestartUtc = DateTime.UtcNow;
    private string activeDevice = "";
    private DateTime lastChangeUtc, lastAudioUtc;
    private sealed record DeviceItem(string Id, string Name) { public override string ToString() => Name; }
    private UserSettings settings = new();
    private readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeatSyncETS2", "settings.json");
    private readonly object audioLock = new();
    private volatile bool running;
    private double lowPass;
    private double bassEnvelope;
    private double previousBassEnvelope;
    private double overallEnvelope;
    private double previousOverallEnvelope;
    private double adaptiveBass = 0.003;
    private double adaptiveOverall = 0.008;
    private DateTime lastTriggerUtc = DateTime.MinValue;
    private DateTime lastUiUtc = DateTime.MinValue;
    private int meterValue;
    private string lastEvent = "In attesa del beat";
    private int sampleRate = 48000;
    private int channels = 2;
    private WaveFormat? captureFormat;

    public MainForm()
    {
        Text = "BeatSync ETS2 | Alpha 2.1";
        MinimumSize = new Size(640, 660);
        Size = new Size(700, 730);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(245, 247, 250);
        BuildInterface();
        modeInput.Format += (_, e) => e.Value = T(e.ListItem?.ToString() ?? "");
        deviceInput.Format += (_, e) => e.Value = T(e.ListItem?.ToString() ?? "");
        LoadDevices();
        LoadSettings();
        ApplySettingsToUi();
        languageInput.SelectedIndex = settings.Language == "it" ? 1 : 0;
        keyBoxes[0].Text = settings.KeyLeft;
        keyBoxes[1].Text = settings.KeyRight;
        keyBoxes[2].Text = settings.KeyHazard;
        keyBoxes[3].Text = settings.KeyFlash;
        keyBoxes[4].Text = settings.KeyLights;
        loading = false;
        languageInput.SelectedIndexChanged += (_, _) => { SaveSettingsFromUi(); ApplyLanguage(); };
        ApplyLanguage();
        SaveSettingsFromUi();
        modeInput.SelectedIndexChanged += (_, _) => SaveSettingsFromUi();
        deviceInput.SelectedIndexChanged += (_, _) => SaveSettingsFromUi();
        stopButton.Click += (_, _) => StopCapture();
        toggleButton.Click += (_, _) => { if (running) StopCapture(); else StartCapture(); };
        focusOnlyInput.CheckedChanged += (_, _) => SaveSettingsFromUi();
        sensitivityInput.ValueChanged += (_, _) => SaveSettingsFromUi();
        cooldownInput.ValueChanged += (_, _) => SaveSettingsFromUi();
        uiTimer.Tick += (_, _) => RefreshUi();
        uiTimer.Start();
        FormClosing += (_, _) => { StopCapture(); SaveSettingsFromUi(); };
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 7, AutoScroll = true };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Color.FromArgb(24, 31, 43), Padding = new Padding(16) };
        header.Controls.Add(new Label { Text = "BEATSYNC ETS2", ForeColor = Color.White, Font = new Font("Segoe UI", 22, FontStyle.Bold), AutoSize = true, Location = new Point(14, 8) });
        header.Controls.Add(new Label { Text = "MUSIC REACTIVE LIGHT CONTROLLER  •  ALPHA 2.1", ForeColor = Color.FromArgb(170, 190, 215), Font = new Font("Segoe UI", 8, FontStyle.Bold), AutoSize = true, Location = new Point(18, 51) });
        languageInput.Items.AddRange(new object[] { "English", "Italiano" });
        header.Controls.Add(new Label { Text = "Language / Lingua", ForeColor = Color.White, AutoSize = true, Location = new Point(480, 10) });
        languageInput.Location = new Point(480, 32);
        header.Controls.Add(languageInput);
        root.Controls.Add(header, 0, 0);

        var intro = new Label { Text = "Fa reagire le luci del camion alla musica, simulando i tasti del gioco.", AutoSize = true, MaximumSize = new Size(620, 0), Padding = new Padding(0, 10, 0, 10) };
        root.Controls.Add(intro, 0, 1);

        var actionsGroup = new GroupBox { Text = "Luci e tasti di ETS2", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        var actionsGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 7 };
        actionsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        actionsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        actionsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        actionsGrid.Controls.Add(new Label { Text = "Azione", Font = new Font(Font, FontStyle.Bold), AutoSize = true }, 0, 0);
        actionsGrid.Controls.Add(new Label { Text = "Attiva", Font = new Font(Font, FontStyle.Bold), AutoSize = true }, 1, 0);
        actionsGrid.Controls.Add(new Label { Text = "Tasto", Font = new Font(Font, FontStyle.Bold), AutoSize = true }, 2, 0);
        AddActionRow(actionsGrid, 1, "Quattro frecce / Hazard", "hazard", false, "");
        AddActionRow(actionsGrid, 2, "Luci supplementari", "supplementary", false, "");
        AddActionRow(actionsGrid, 3, "Abbaglianti fissi (non usati)", "highbeam", false, "");
        actionInputs["highbeam"].Enabled.Enabled = false;
        AddActionRow(actionsGrid, 4, "Luci AUX", "aux", false, "");
        AddActionRow(actionsGrid, 5, "Modalità luci", "lightmode", false, "");
        AddActionRow(actionsGrid, 6, "Colpo di fari", "flash", false, "");
        actionsGroup.Controls.Add(actionsGrid);
        var keysGroup = new GroupBox { Text = "I tuoi tasti (clicca un campo e premi il tasto, Canc per svuotare)", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        var keysGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 5 };
        keysGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        keysGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        string[] names = { "Freccia sinistra", "Freccia destra", "Quattro frecce / Hazard", "Colpo di fari", "Modalità luci" };
        for (int i = 0; i < names.Length; i++)
        {
            var box = new TextBox { ReadOnly = true, Width = 120 };
            box.KeyDown += (_, e) =>
            {
                e.SuppressKeyPress = true;
                if (e.KeyCode is Keys.Tab or Keys.Pause or Keys.ShiftKey or Keys.ControlKey or Keys.Menu) return;
                box.Text = e.KeyCode is Keys.Delete or Keys.Back ? "" : e.KeyCode.ToString();
            };
            box.TextChanged += (_, _) => SaveSettingsFromUi();
            keyBoxes[i] = box;
            keysGrid.Controls.Add(new Label { Text = names[i], AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
            keysGrid.Controls.Add(box, 1, i);
        }
        keysGroup.Controls.Add(keysGrid);
        var keyArea = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        keyArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        keyArea.Controls.Add(keysGroup);
        keyArea.Controls.Add(actionsGroup);
        void ShowKeys()
        {
            bool follow = modeInput.SelectedItem as string is null or FollowMode;
            keysGroup.Visible = follow;
            actionsGroup.Visible = !follow;
        }
        modeInput.SelectedIndexChanged += (_, _) => ShowKeys();
        ShowKeys();
        root.Controls.Add(keyArea, 0, 2);

        var tuning = new GroupBox { Text = "Rilevamento audio • Bassi + Beat", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        var tuneGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 5 };
        tuneGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        tuneGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        tuneGrid.Controls.Add(new Label { Text = "Sensibilità (più alto = meno trigger)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        tuneGrid.Controls.Add(sensitivityInput, 1, 0);
        tuneGrid.Controls.Add(new Label { Text = "Intervallo minimo tra trigger (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        tuneGrid.Controls.Add(cooldownInput, 1, 1);
        tuneGrid.Controls.Add(focusOnlyInput, 0, 2); tuneGrid.SetColumnSpan(focusOnlyInput, 2);
        modeInput.Items.AddRange(new object[] { "Entrambi", "Solo bassi", "Solo beat", FollowMode });
        tuneGrid.Controls.Add(new Label { Text = "Modalità", AutoSize = true }, 0, 3);
        tuneGrid.Controls.Add(modeInput, 1, 3);
        tuneGrid.Controls.Add(new Label { Text = "Dispositivo audio (vale al prossimo avvio)", AutoSize = true }, 0, 4);
        tuneGrid.Controls.Add(deviceInput, 1, 4);
        tuning.Controls.Add(tuneGrid);
        root.Controls.Add(tuning, 0, 3);

        var monitor = new GroupBox { Text = "Monitor audio", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        var monitorGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 4 };
        monitorGrid.Controls.Add(levelBar, 0, 0);
        monitorGrid.Controls.Add(eventLabel, 0, 1);
        var controlRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        toggleButton.Width = 180;
        controlRow.Controls.Add(toggleButton); controlRow.Controls.Add(stopButton); controlRow.Controls.Add(statusLabel);
        monitorGrid.Controls.Add(controlRow, 0, 2);
        monitorGrid.Controls.Add(new Label { Text = "Premi Pausa mentre sei in gioco per fermare tutto e ripristinare le luci.", AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Color.DimGray }, 0, 3);
        monitor.Controls.Add(monitorGrid);
        root.Controls.Add(monitor, 0, 4);

        var warning = new Label { Text = "Scegli i tuoi tasti, uguali a quelli di ETS2. Parti con luci e frecce spente.", AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = Color.FromArgb(145, 75, 25), Padding = new Padding(0, 10, 0, 10) };
        root.Controls.Add(warning, 0, 5);

        var footer = new Label { Text = "BeatSync ETS2 Alpha 2.1  |  Configurazione salvata automaticamente in AppData\\Local\\BeatSyncETS2", AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(0, 6, 0, 0) };
        root.Controls.Add(footer, 0, 6);
    }

    private void AddActionRow(TableLayoutPanel grid, int row, string label, string id, bool enabled, string key)
    {
        var check = new CheckBox { Checked = enabled, AutoSize = true, Anchor = AnchorStyles.Left };
        var box = new TextBox { Text = key, Width = 70, MaxLength = 12, CharacterCasing = CharacterCasing.Upper, Anchor = AnchorStyles.Left };
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 5, 0, 5) }, 0, row);
        grid.Controls.Add(check, 1, row);
        grid.Controls.Add(box, 2, row);
        actionInputs[id] = (check, box);
        check.CheckedChanged += (_, _) => SaveSettingsFromUi();
        box.TextChanged += (_, _) => SaveSettingsFromUi();
    }

    private readonly ComboBox languageInput = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private static readonly Dictionary<string, string> English = new()
    {
        ["AVVIA BEATSYNC"] = "START BEATSYNC",
        ["FERMA BEATSYNC"] = "STOP BEATSYNC",
        ["Pronto"] = "Ready",
        ["Fermo"] = "Stopped",
        ["Fermo: controlla le luci in gioco"] = "Stopped: check your lights in game",
        ["Ascolto audio Windows"] = "Listening to Windows audio",
        ["Audio fermo: "] = "Audio stopped: ",
        ["Riprovo l'audio: "] = "Retrying audio: ",
        ["In attesa del beat"] = "Waiting for the beat",
        ["Invia i comandi solo quando ETS2 / HaulMP è in primo piano"] = "Send keys only when ETS2 / HaulMP is in the foreground",
        ["STOP (tasto Pausa)"] = "STOP (Pause key)",
        ["Fa reagire le luci del camion alla musica, simulando i tasti del gioco."] = "Makes your truck lights react to music by simulating the game keys.",
        ["Luci e tasti di ETS2"] = "ETS2 lights and keys",
        ["Azione"] = "Action",
        ["Attiva"] = "Enabled",
        ["Tasto"] = "Key",
        ["Quattro frecce / Hazard"] = "Hazard lights",
        ["Luci supplementari"] = "Extra lights",
        ["Abbaglianti fissi (non usati)"] = "Steady high beam (not used)",
        ["Luci AUX"] = "AUX lights",
        ["Modalità luci"] = "Light mode",
        ["Colpo di fari"] = "High beam flash",
        ["Rilevamento audio • Bassi + Beat"] = "Audio detection • Bass + Beat",
        ["Sensibilità (più alto = meno trigger)"] = "Sensitivity (higher = fewer triggers)",
        ["Intervallo minimo tra trigger (ms)"] = "Minimum time between triggers (ms)",
        ["Modalità"] = "Mode",
        ["Dispositivo audio (vale al prossimo avvio)"] = "Audio device (applies on next start)",
        ["Monitor audio"] = "Audio monitor",
        ["Premi Pausa mentre sei in gioco per fermare tutto e ripristinare le luci."] = "Press Pause while in game to stop everything and restore the lights.",
        ["Scegli i tuoi tasti, uguali a quelli di ETS2. Parti con luci e frecce spente."] = "Choose your keys to match ETS2. Start with lights and indicators off.",
        ["I tuoi tasti (clicca un campo e premi il tasto, Canc per svuotare)"] = "Your keys (click a box and press the key, Delete to clear)",
        ["Freccia sinistra"] = "Left indicator",
        ["Freccia destra"] = "Right indicator",
        ["Entrambi"] = "Both",
        ["Solo bassi"] = "Bass only",
        ["Solo beat"] = "Beat only",
        ["Segui la canzone"] = "Follow the song",
        ["Predefinito di Windows"] = "Windows default",
        ["LUCE ACCESA"] = "LIGHT ON",
        ["LUCE SPENTA"] = "LIGHT OFF",
        ["ETS2 non è in primo piano: non invio tasti"] = "ETS2 is not in the foreground: not sending keys",
        ["Non sento audio"] = "No audio detected",
        ["colpi per le frecce"] = "indicator beats",
        ["Non riesco ad avviare la cattura audio."] = "Could not start audio capture.",
        ["BeatSync ETS2 Alpha 2.1  |  Configurazione salvata automaticamente in AppData\\Local\\BeatSyncETS2"] = "BeatSync ETS2 Alpha 2.1  |  Settings saved automatically in AppData\\Local\\BeatSyncETS2"
    };

    private string T(string italian) =>
        settings.Language != "it" && English.TryGetValue(italian, out var english) ? english : italian;

    // Il testo italiano resta in Tag, cosi si puo cambiare lingua quante volte si vuole.
    private void SetText(Control control, string italian)
    {
        control.Tag = italian;
        control.Text = T(italian);
    }

    private void Translate(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Label or Button or CheckBox or GroupBox) SetText(c, c.Tag as string ?? c.Text);
            Translate(c);
        }
    }

    private void ApplyLanguage()
    {
        Translate(this);
        foreach (var box in new[] { modeInput, deviceInput })
        {
            box.FormattingEnabled = false;
            box.FormattingEnabled = true;
        }
    }

    private readonly TextBox[] keyBoxes = new TextBox[5];

    private void LoadDevices()
    {
        deviceInput.Items.Add(new DeviceItem("", "Predefinito di Windows"));
        try
        {
            using var list = new MMDeviceEnumerator();
            foreach (var d in list.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                deviceInput.Items.Add(new DeviceItem(d.ID, d.FriendlyName));
        }
        catch { /* resta il dispositivo predefinito */ }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotKey(Handle, 1, 0, (uint)Keys.Pause);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) StopCapture();
        base.WndProc(ref m);
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsPath))
                settings = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(settingsPath)) ?? new UserSettings();
        }
        catch { settings = new UserSettings(); }
    }

    private void ApplySettingsToUi()
    {
        sensitivityInput.Value = Math.Clamp(settings.Sensitivity, (int)sensitivityInput.Minimum, (int)sensitivityInput.Maximum);
        cooldownInput.Value = Math.Clamp(settings.CooldownMs, (int)cooldownInput.Minimum, (int)cooldownInput.Maximum);
        focusOnlyInput.Checked = settings.OnlyWhenGameFocused;
        modeInput.SelectedItem = FollowMode;
        if (modeInput.SelectedIndex < 0) modeInput.SelectedItem = "Entrambi";
        deviceInput.SelectedItem = deviceInput.Items.Cast<DeviceItem>().FirstOrDefault(d => d.Id == settings.DeviceId) ?? deviceInput.Items[0];
        SetAction("hazard", settings.EnableHazard, settings.HazardKey);
        SetAction("supplementary", settings.EnableSupplementary, settings.SupplementaryKey);
        SetAction("highbeam", settings.EnableHighBeam, settings.HighBeamKey);
        SetAction("aux", settings.EnableAux, settings.AuxKey);
        SetAction("lightmode", settings.EnableLightMode, settings.LightModeKey);
        SetAction("flash", settings.EnableLightFlash, settings.LightFlashKey);
    }

    private void SetAction(string id, bool enabled, string key)
    {
        actionInputs[id].Enabled.Checked = enabled;
        actionInputs[id].Key.Text = key;
    }

    private void SaveSettingsFromUi()
    {
        if (loading) return;
        settings = new UserSettings
        {
            Mode = modeInput.SelectedItem as string ?? "Entrambi",
            DeviceId = (deviceInput.SelectedItem as DeviceItem)?.Id ?? "",
            Language = languageInput.SelectedIndex == 1 ? "it" : "en",
            KeyLeft = keyBoxes[0].Text,
            KeyRight = keyBoxes[1].Text,
            KeyHazard = keyBoxes[2].Text,
            KeyFlash = keyBoxes[3].Text,
            KeyLights = keyBoxes[4].Text,
            Sensitivity = (int)sensitivityInput.Value,
            CooldownMs = (int)cooldownInput.Value,
            OnlyWhenGameFocused = focusOnlyInput.Checked,
            EnableHazard = actionInputs["hazard"].Enabled.Checked,
            HazardKey = actionInputs["hazard"].Key.Text.Trim(),
            EnableSupplementary = actionInputs["supplementary"].Enabled.Checked,
            SupplementaryKey = actionInputs["supplementary"].Key.Text.Trim(),
            EnableHighBeam = actionInputs["highbeam"].Enabled.Checked,
            HighBeamKey = actionInputs["highbeam"].Key.Text.Trim(),
            EnableAux = actionInputs["aux"].Enabled.Checked,
            AuxKey = actionInputs["aux"].Key.Text.Trim(),
            EnableLightMode = actionInputs["lightmode"].Enabled.Checked,
            LightModeKey = actionInputs["lightmode"].Key.Text.Trim(),
            EnableLightFlash = actionInputs["flash"].Enabled.Checked,
            LightFlashKey = actionInputs["flash"].Key.Text.Trim()
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            File.WriteAllText(settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* Settings remain usable for this session. */ }
    }

    private void StartCapture()
    {
        try
        {
            SaveSettingsFromUi();
            using var enumerator = new MMDeviceEnumerator();
            var device = settings.DeviceId.Length > 0
                ? enumerator.GetDevice(settings.DeviceId)
                : enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            activeDevice = device.ID;
            lastRestartUtc = lastAudioUtc = DateTime.UtcNow;
            capture = new FastLoopback(device);
            captureFormat = capture.WaveFormat;
            sampleRate = captureFormat.SampleRate;
            channels = captureFormat.Channels;
            capture.DataAvailable += OnAudioData;
            capture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null && !IsDisposed)
                    BeginInvoke(new Action(() => statusLabel.Text = T("Audio fermo: ") + e.Exception.Message));
            };
            lock (audioLock)
            {
                lowPass = bassEnvelope = previousBassEnvelope = overallEnvelope = previousOverallEnvelope = 0;
                adaptiveBass = 0.003; adaptiveOverall = 0.008;
                lastTriggerUtc = DateTime.MinValue;
            }
            capture.StartRecording();
            running = true;
            SetText(toggleButton, "FERMA BEATSYNC");
            SetText(statusLabel, "Ascolto audio Windows");
            statusLabel.ForeColor = Color.DarkGreen;
        }
        catch (Exception ex)
        {
            StopCapture();
            MessageBox.Show(T("Non riesco ad avviare la cattura audio.") + "\n\n" + ex.Message, "BeatSync ETS2", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string DefaultDeviceId()
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            return e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
        }
        catch { return ""; }
    }

    // Riapre solo l'ascolto audio, senza fermare BeatSync. Se fallisce, riprova dopo 3 secondi.
    private void RestartCapture()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = settings.DeviceId.Length > 0
                ? enumerator.GetDevice(settings.DeviceId)
                : enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            try { capture?.Dispose(); } catch { }
            capture = new FastLoopback(device);
            captureFormat = capture.WaveFormat;
            sampleRate = captureFormat.SampleRate;
            channels = captureFormat.Channels;
            capture.DataAvailable += OnAudioData;
            capture.StartRecording();
            activeDevice = device.ID;
        }
        catch (Exception ex) { statusLabel.Text = T("Riprovo l'audio: ") + ex.Message; }
    }

    private void StopCapture()
    {
        running = false;
        SetHeld(false);
        lock (audioLock)
        {
            lp2 = lowSum = restSum = 0;
            blockCount = age = histPos = 0;
            foreach (var h in history) Array.Clear(h);
        }
        try { capture?.StopRecording(); } catch { }
        try { capture?.Dispose(); } catch { }
        capture = null;
        bool restored = RestoreLights() & RestoreShow();
        if (!IsDisposed)
        {
            SetText(toggleButton, "AVVIA BEATSYNC");
            SetText(statusLabel, restored ? "Fermo" : "Fermo: controlla le luci in gioco");
            statusLabel.ForeColor = Color.DimGray;
            levelBar.Value = 0;
        }
    }

    private void OnAudioData(object? sender, WaveInEventArgs e)
    {
        var format = captureFormat;
        if (!running || format == null) return;
        int bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample <= 0) return;
        int totalSamples = e.BytesRecorded / bytesPerSample;
        int frameStride = Math.Max(1, channels);
        double bassSquares = 0, fullSquares = 0;
        int count = 0;
        double lpAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * 135.0 / sampleRate);

        lock (audioLock)
        {
            for (int i = 0; i + frameStride - 1 < totalSamples; i += frameStride)
            {
                double sample = ReadSample(e.Buffer, i * bytesPerSample, format);
                lowPass += lpAlpha * (sample - lowPass);
                bassSquares += lowPass * lowPass;
                fullSquares += sample * sample;
                count++;
                lp2 += (1.0 - Math.Exp(-2.0 * Math.PI * 150.0 / sampleRate)) * (sample - lp2);
                lowSum += lp2 * lp2;
                restSum += (sample - lp2) * (sample - lp2);
                if (++blockCount >= sampleRate / 100)
                {
                    if (settings.Mode == FollowMode) Follow(Math.Sqrt(lowSum / blockCount), Math.Sqrt(restSum / blockCount));
                    lowSum = restSum = 0;
                    blockCount = 0;
                }
            }
            if (count == 0) return;
            double bassRms = Math.Sqrt(bassSquares / count);
            double fullRms = Math.Sqrt(fullSquares / count);
            previousBassEnvelope = bassEnvelope;
            previousOverallEnvelope = overallEnvelope;
            bassEnvelope = bassEnvelope * 0.62 + bassRms * 0.38;
            overallEnvelope = overallEnvelope * 0.55 + fullRms * 0.45;
            adaptiveBass = adaptiveBass * 0.985 + bassEnvelope * 0.015;
            adaptiveOverall = adaptiveOverall * 0.985 + overallEnvelope * 0.015;

            int sensitivity = Volatile.Read(ref settings).Sensitivity;
            int cooldown = Volatile.Read(ref settings).CooldownMs;
            double factor = sensitivity / 100.0;
            bool bassHit = bassEnvelope > Math.Max(0.012, adaptiveBass * factor * 1.45)
                           && bassEnvelope > previousBassEnvelope * 1.10;
            bool beatHit = overallEnvelope > Math.Max(0.025, adaptiveOverall * factor * 1.55)
                           && overallEnvelope > previousOverallEnvelope * 1.18;
            DateTime now = DateTime.UtcNow;
            bool allowed = (now - lastTriggerUtc).TotalMilliseconds >= cooldown;
            string mode = settings.Mode;
            lastAudioUtc = now;
            if (mode == FollowMode)
            {
                meterValue = (int)Math.Clamp(overallEnvelope * 260, 0, 100);
                return;
            }
            SetHeld(false);
            if (mode == "Solo bassi") beatHit = false;
            if (mode == "Solo beat") bassHit = false;
            if (allowed && (bassHit || beatHit))
            {
                lastTriggerUtc = now;
                lastEvent = bassHit && beatHit ? "BASS + BEAT" : bassHit ? "BASS HIT" : "BEAT";
                ThreadPool.QueueUserWorkItem(_ => TriggerConfiguredActions());
            }
            meterValue = (int)Math.Clamp(Math.Max(bassEnvelope, overallEnvelope) * 260, 0, 100);
        }
    }

    private readonly object showLock = new();
    private Task showQueue = Task.CompletedTask;
    private Keys arrow = Keys.None;
    private int lightStage; // 0 spente, 1 posizione, 2 anabbaglianti
    private DateTime litSince;
    private int beats;
    private double restAverage, lowAverage;
    private DateTime lastBeatUtc, lastBigBassUtc, lastLightsUtc;

    private bool Tap(Keys key) =>
        (!settings.OnlyWhenGameFocused || IsGameForeground()) && TapKey((ushort)key);

    private void Queue(Action action) => showQueue = showQueue.ContinueWith(_ =>
    {
        lock (showLock) { if (running) action(); }
    });

    // Frecce sul beat: sinistra, destra e ogni ottavo colpo le quattro frecce.
    private void NextArrow()
    {
        Keys next = KeyOf(++beats % 8 == 0 ? settings.KeyHazard : beats % 2 == 0 ? settings.KeyRight : settings.KeyLeft);
        if (arrow != Keys.None && Tap(arrow)) { arrow = Keys.None; Thread.Sleep(35); }
        if (arrow == Keys.None && next != Keys.None && Tap(next)) arrow = next;
    }

    // Spegne la freccia rimasta accesa: le quattro frecce dopo 0,7 s, sinistra/destra dopo 1,5 s.
    private void ArrowOff()
    {
        double wait = arrow == KeyOf(settings.KeyHazard) ? 0.7 : 1.5;
        if (arrow != Keys.None && (DateTime.UtcNow - lastBeatUtc).TotalSeconds >= wait && Tap(arrow)) arrow = Keys.None;
    }

    private static Keys KeyOf(string name) => TryParseKey(name, out ushort vk) ? (Keys)vk : Keys.None;

    // J gira cosi: spente -> posizione -> anabbaglianti -> spente. Si parte a luci spente.
    private void SetLights(int target)
    {
        while (lightStage != target && Tap(KeyOf(settings.KeyLights)))
        {
            lightStage = (lightStage + 1) % 3;
            Thread.Sleep(60);
        }
    }

    private void Show(double low, double rest)
    {
        var now = DateTime.UtcNow;
        if (rest > 0.008 && rest > restAverage * 1.3 && (now - lastBeatUtc).TotalMilliseconds > 350)
        {
            lastBeatUtc = now;
            Queue(NextArrow);
        }
        bool big = low > 0.05 && low > lowAverage * 1.8;
        if (big) lastBigBassUtc = now;
        bool want = (now - lastBigBassUtc).TotalSeconds < 1.5;
        int target = want ? 2 : 1;
        if (target != lightStage && (now - lastLightsUtc).TotalSeconds > 1)
        {
            lastLightsUtc = now;
            Queue(() => SetLights(target));
        }
        restAverage = restAverage * 0.95 + rest * 0.05;
        lowAverage = lowAverage * 0.99 + low * 0.01;
    }

    private bool RestoreShow()
    {
        lock (showLock)
        {
            if (arrow != Keys.None && Tap(arrow)) arrow = Keys.None;
            SetLights(0);
            return arrow == Keys.None && lightStage == 0;
        }
    }

    // Ogni 10 ms: bassi e resto del suono, ciascuno confrontato con i suoi ultimi 1,2 secondi.
    private void Follow(double low, double rest)
    {
        Show(low, rest);
        double k = Math.Clamp(settings.Sensitivity * 0.0044, 0.25, 0.85);
        bool held = lit, want = false;
        double[] levels = { low, rest };
        for (int band = 0; band < 1; band++)
        {
            double[] h = history[band];
            h[histPos] = levels[band];
            double max = h.Max();
            double min = h.OrderBy(v => v).ElementAt(12);
            if (levels[band] < 0.008) continue;
            // Nota tenuta (livello stabile) oppure colpo sopra la media del momento.
            want |= max - min < 0.25 * max || levels[band] > min + (max - min) * (held ? k - 0.15 : k);
        }
        histPos = (histPos + 1) % 120;
        if (held && (DateTime.UtcNow - litSince).TotalSeconds > 2) want = false;
        if (++age < 6 || want == held) return;
        if (want) litSince = DateTime.UtcNow;
        age = 0;
        lit = want;
        SetHeld(want);
        if (want) lit = true;
        lastEvent = want ? "LUCE ACCESA" : "LUCE SPENTA";
    }

    // Tiene premuto (o rilascia) il tasto del colpo di fari.
    private void SetHeld(bool down)
    {
        lock (keyLock)
        {
            if (!down)
            {
                lit = false;
                if (heldKey != 0 && SendKey(heldKey, true)) heldKey = 0;
                return;
            }
            var s = settings;
            if (!running || heldKey != 0) return;
            if (s.OnlyWhenGameFocused && !IsGameForeground()) return;
            if (TryParseKey(s.KeyFlash, out ushort vk) && SendKey(vk, false)) heldKey = vk;
        }
    }

    private static bool SendKey(ushort vk, bool release)
    {
        uint code = MapVirtualKey(vk, 4);
        if (code == 0) return false;
        uint flags = 0x0008u | ((code & 0xFF00) != 0 ? 0x0001u : 0u) | (release ? 0x0002u : 0u);
        INPUT[] input = { new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wScan = (ushort)(code & 0xFF), dwFlags = flags } } } };
        return SendInput(1, input, Marshal.SizeOf<INPUT>()) == 1;
    }

    private static double ReadSample(byte[] buffer, int offset, WaveFormat format)
    {
        if ((format.Encoding == WaveFormatEncoding.IeeeFloat || format.Encoding == WaveFormatEncoding.Extensible) && format.BitsPerSample == 32)
            return BitConverter.ToSingle(buffer, offset);
        if (format.Encoding == WaveFormatEncoding.Pcm || format.Encoding == WaveFormatEncoding.Extensible)
        {
            return format.BitsPerSample switch
            {
                16 => BitConverter.ToInt16(buffer, offset) / 32768.0,
                24 => (buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | ((buffer[offset + 2] & 0x80) != 0 ? unchecked((int)0xFF000000) : 0)) / 8388608.0,
                32 => BitConverter.ToInt32(buffer, offset) / 2147483648.0,
                _ => 0
            };
        }
        return 0;
    }

    private void TriggerConfiguredActions()
    {
        var s = settings;
        if (s.OnlyWhenGameFocused && !IsGameForeground()) return;
        var keys = new List<(string Key, bool Toggle)>();
        if (s.EnableHazard) keys.Add((s.HazardKey, true));
        if (s.EnableSupplementary) keys.Add((s.SupplementaryKey, true));
        if (s.EnableAux) keys.Add((s.AuxKey, true));
        if (s.EnableLightMode) keys.Add((s.LightModeKey, false));
        if (s.EnableLightFlash) keys.Add((s.LightFlashKey, false));
        lock (keyLock)
        {
            if (!running) return;
            foreach (var (key, toggle) in keys.DistinctBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                if (TryParseKey(key, out ushort vk) && TapKey(vk) && toggle && !pendingToggles.Remove(key))
                    pendingToggles.Add(key);
        }
    }

    // Ripreme i toggle rimasti dispari, solo se il gioco e in primo piano.
    private bool RestoreLights()
    {
        lock (keyLock)
        {
            if (pendingToggles.Count == 0) return true;
            if (!IsGameForeground()) return false;
            foreach (string key in pendingToggles.ToList())
                if (TryParseKey(key, out ushort vk) && TapKey(vk)) pendingToggles.Remove(key);
            return pendingToggles.Count == 0;
        }
    }

    private static bool TryParseKey(string value, out ushort vk)
    {
        vk = 0;
        string name = value.Trim();
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        if (!Enum.TryParse<Keys>(name, true, out var key) || key == Keys.None) return false;
        vk = (ushort)key;
        return true;
    }

    // I giochi leggono gli scan code e hanno bisogno che il tasto resti premuto un attimo.
    private static bool TapKey(ushort vk)
    {
        uint code = MapVirtualKey(vk, 4);
        if (code == 0) return false;
        uint flags = 0x0008u | ((code & 0xFF00) != 0 ? 0x0001u : 0u);
        INPUT[] down = { new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wScan = (ushort)(code & 0xFF), dwFlags = flags } } } };
        INPUT[] up = { new() { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wScan = (ushort)(code & 0xFF), dwFlags = flags | 0x0002u } } } };
        if (SendInput(1, down, Marshal.SizeOf<INPUT>()) != 1) return false;
        Thread.Sleep(40);
        SendInput(1, up, Marshal.SizeOf<INPUT>());
        return true;
    }

    private static bool IsGameForeground()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        int length = GetWindowTextLength(hwnd);
        var title = new System.Text.StringBuilder(Math.Min(length + 1, 512));
        if (length > 0) GetWindowText(hwnd, title, title.Capacity);
        string name = title.ToString();
        if (name.Contains("Euro Truck Simulator 2", StringComparison.OrdinalIgnoreCase) || name.Contains("HaulMP", StringComparison.OrdinalIgnoreCase)) return true;
        GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            string process = Process.GetProcessById((int)pid).ProcessName;
            return process.Equals("eurotrucks2", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private void RefreshUi()
    {
        if (IsDisposed) return;
        if (running && arrow != Keys.None) Queue(ArrowOff);
        if (running && (DateTime.UtcNow - lastRestartUtc).TotalSeconds >= 3)
        {
            lastRestartUtc = DateTime.UtcNow;
            bool silent = (DateTime.UtcNow - lastAudioUtc).TotalSeconds >= 3;
            if (silent || capture?.CaptureState == CaptureState.Stopped || (settings.DeviceId.Length == 0 && DefaultDeviceId() != activeDevice))
                RestartCapture();
        }
        // Silenzio (Windows non manda audio) o gioco non in primo piano: rilascia il tasto.
        if (lit && ((DateTime.UtcNow - lastAudioUtc).TotalMilliseconds > 250 || (settings.OnlyWhenGameFocused && !IsGameForeground())))
            SetHeld(false);
        levelBar.Value = Math.Clamp(Volatile.Read(ref meterValue), 0, 100);
        if (running) eventLabel.Text = settings.OnlyWhenGameFocused && !IsGameForeground()
            ? T("ETS2 non è in primo piano: non invio tasti")
            : (DateTime.UtcNow - lastAudioUtc).TotalSeconds > 1 ? T("Non sento audio") : $"{T(lastEvent)}  |  {T("colpi per le frecce")}: {beats}";
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit, Size = 32)] private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
}
