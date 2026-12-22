using SpeakerAntiStandby.Configuration;
using SpeakerAntiStandby.Devices;
using SpeakerAntiStandby.Services;

namespace SpeakerAntiStandby;

public sealed class MainForm : Form
{
    private readonly SettingsStore _settingsStore = new();
    private readonly AppLogger _logger = new();
    private readonly AutoStartService _autoStartService = new();
    private readonly AudioDeviceProvider _deviceProvider = new();
    private readonly KeepAliveController _controller;
    private readonly AppSettings _settings;
    private readonly bool _startMinimized;
    private readonly TextBox _filePathTextBox = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly NumericUpDown _intervalNumeric = new() { Minimum = 1, Maximum = 1440, Value = 5, Dock = DockStyle.Fill };
    private readonly ComboBox _deviceComboBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TrackBar _volumeTrackBar = new() { Minimum = 0, Maximum = 100, Value = 100, Dock = DockStyle.Fill };
    private readonly Label _volumeValueLabel = new() { AutoSize = true, Text = "100 %" };
    private readonly CheckBox _autoStartCheckBox = new() { Text = "Bei Windows-Anmeldung automatisch starten", AutoSize = true };
    private readonly CheckBox _startMinimizedCheckBox = new() { Text = "Minimiert starten", AutoSize = true, Checked = true };
    private readonly Button _startPauseButton = new() { Text = "Start", AutoSize = true };
    private readonly Button _testButton = new() { Text = "Testwiedergabe", AutoSize = true };
    private readonly Button _saveButton = new() { Text = "Einstellungen speichern", AutoSize = true };
    private readonly Label _statusLabel = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _nextPlaybackLabel = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly NotifyIcon _trayIcon = new() { Text = "Speaker Anti Standby", Icon = SystemIcons.Application, Visible = true };
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly ToolStripMenuItem _trayStartPauseItem = new();
    private readonly ToolStripMenuItem _trayTestItem = new();
    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 1000 };
    private bool _exitRequested;
    private bool _loadingSettings;

    public MainForm(bool startMinimized)
    {
        _startMinimized = startMinimized;
        _settings = _settingsStore.Load();
        _controller = new KeepAliveController(_logger);
        _controller.StatusChanged += OnControllerStatusChanged;
        _controller.StateChanged += OnControllerStateChanged;
        _controller.ErrorOccurred += OnControllerError;
        BuildInterface();
        BuildTrayMenu();
        LoadSettingsToControls();
        RefreshDevices();
        UpdateControllerState();
        _uiTimer.Tick += (_, _) => UpdateNextPlaybackLabel();
        _uiTimer.Start();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_startMinimized)
        {
            return;
        }

        BeginInvoke(new Action(() =>
        {
            if (_settings.AutoStart)
            {
                TryStartController();
            }

            if (_settings.StartMinimized && _controller.IsRunning)
            {
                Hide();
            }
            else
            {
                ShowWindow();
            }
        }));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            TrySaveSettings(false);
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _uiTimer.Stop();
        _uiTimer.Dispose();
        _controller.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        base.OnFormClosed(e);
    }

    private void BuildInterface()
    {
        Text = "Speaker Anti Standby";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(760, 470);
        MinimumSize = new Size(680, 470);
        Icon = SystemIcons.Application;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 10,
            Padding = new Padding(14),
            AutoSize = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        for (var index = 0; index < 8; index++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        }

        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        layout.Controls.Add(CreateLabel("Audio-Datei:"), 0, 0);
        layout.Controls.Add(_filePathTextBox, 1, 0);
        var browseButton = new Button { Text = "…", Width = 34, Dock = DockStyle.Fill };
        browseButton.Click += (_, _) => BrowseForAudioFile();
        layout.Controls.Add(browseButton, 2, 0);

        layout.Controls.Add(CreateLabel("Intervall (Minuten):"), 0, 1);
        layout.Controls.Add(_intervalNumeric, 1, 1);
        layout.Controls.Add(CreateLabel("1–1440"), 2, 1);

        layout.Controls.Add(CreateLabel("Ausgabegerät:"), 0, 2);
        layout.Controls.Add(_deviceComboBox, 1, 2);
        var refreshButton = new Button { Text = "Aktualisieren", Dock = DockStyle.Fill };
        refreshButton.Click += (_, _) => RefreshDevices();
        layout.Controls.Add(refreshButton, 2, 2);

        layout.Controls.Add(CreateLabel("Lautstärke:"), 0, 3);
        layout.Controls.Add(_volumeTrackBar, 1, 3);
        layout.Controls.Add(_volumeValueLabel, 2, 3);
        _volumeTrackBar.ValueChanged += (_, _) => _volumeValueLabel.Text = $"{_volumeTrackBar.Value} %";

        layout.Controls.Add(_autoStartCheckBox, 1, 4);
        layout.SetColumnSpan(_autoStartCheckBox, 2);
        layout.Controls.Add(_startMinimizedCheckBox, 1, 5);
        layout.SetColumnSpan(_startMinimizedCheckBox, 2);

        var buttonPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        buttonPanel.Controls.Add(_startPauseButton);
        buttonPanel.Controls.Add(_testButton);
        buttonPanel.Controls.Add(_saveButton);
        layout.Controls.Add(buttonPanel, 1, 6);
        layout.SetColumnSpan(buttonPanel, 2);
        _startPauseButton.Click += (_, _) => ToggleController();
        _testButton.Click += (_, _) => PlayTest();
        _saveButton.Click += (_, _) => TrySaveSettings(true);

        layout.Controls.Add(CreateLabel("Status:"), 0, 7);
        layout.Controls.Add(_statusLabel, 1, 7);
        layout.SetColumnSpan(_statusLabel, 2);
        layout.Controls.Add(CreateLabel("Nächste Wiedergabe:"), 0, 8);
        layout.Controls.Add(_nextPlaybackLabel, 1, 8);
        layout.SetColumnSpan(_nextPlaybackLabel, 2);

        var hintLabel = new Label
        {
            Text = "Die Datei wird einmal pro Intervall abgespielt, sobald keine andere Audioausgabe erkannt wird. " +
                   "Das Fenster kann geschlossen werden; die Überwachung läuft über das Taskleisten-Symbol weiter.",
            Dock = DockStyle.Fill,
            ForeColor = SystemColors.GrayText
        };
        layout.Controls.Add(hintLabel, 0, 9);
        layout.SetColumnSpan(hintLabel, 3);
    }

    private void BuildTrayMenu()
    {
        var openItem = new ToolStripMenuItem("Öffnen");
        openItem.Click += (_, _) => RunOnUiThread(ShowWindow);
        _trayStartPauseItem.Text = "Start";
        _trayStartPauseItem.Click += (_, _) => RunOnUiThread(ToggleController);
        _trayTestItem.Text = "Testwiedergabe";
        _trayTestItem.Click += (_, _) => RunOnUiThread(PlayTest);
        var exitItem = new ToolStripMenuItem("Beenden");
        exitItem.Click += (_, _) => RunOnUiThread(ExitApplication);
        _trayMenu.Items.Add(openItem);
        _trayMenu.Items.Add(_trayStartPauseItem);
        _trayMenu.Items.Add(_trayTestItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(exitItem);
        _trayIcon.ContextMenuStrip = _trayMenu;
        _trayIcon.DoubleClick += (_, _) => RunOnUiThread(ShowWindow);
    }

    private void LoadSettingsToControls()
    {
        _loadingSettings = true;
        try
        {
            _filePathTextBox.Text = _settings.AudioFilePath;
            _intervalNumeric.Value = Math.Clamp(_settings.IntervalMinutes, 1, 1440);
            _volumeTrackBar.Value = Math.Clamp((int)Math.Round(_settings.Volume * 100), 0, 100);
            _volumeValueLabel.Text = $"{_volumeTrackBar.Value} %";
            _autoStartCheckBox.Checked = _settings.AutoStart;
            _startMinimizedCheckBox.Checked = _settings.StartMinimized;
            _statusLabel.Text = _controller.Status;
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    private void RefreshDevices()
    {
        var selectedId = (_deviceComboBox.SelectedItem as AudioDeviceInfo)?.Id ?? _settings.DeviceId ?? string.Empty;
        try
        {
            var devices = new List<AudioDeviceInfo> { new(string.Empty, "Systemstandard (automatisch)", false) };
            devices.AddRange(_deviceProvider.GetRenderDevices());
            _deviceComboBox.DataSource = null;
            _deviceComboBox.DataSource = devices;
            _deviceComboBox.DisplayMember = nameof(AudioDeviceInfo.DisplayName);
            _deviceComboBox.SelectedItem = devices.FirstOrDefault(device => device.Id == selectedId)
                ?? devices.FirstOrDefault(device => device.Id == string.Empty)
                ?? devices[0];
        }
        catch (Exception exception)
        {
            _logger.Error("Wiedergabegeräte konnten nicht geladen werden", exception);
            _statusLabel.Text = "Ausgabegeräte konnten nicht geladen werden.";
        }
    }

    private void BrowseForAudioFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Pink-Noise- oder andere Audiodatei auswählen",
            Filter = "Audio-Dateien (*.mp3;*.wav)|*.mp3;*.wav|MP3 (*.mp3)|*.mp3|WAV (*.wav)|*.wav",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _filePathTextBox.Text = dialog.FileName;
        }
    }

    private void ToggleController()
    {
        if (_controller.IsRunning)
        {
            _controller.Stop();
            UpdateControllerState();
            return;
        }

        TryStartController();
    }

    private void TryStartController()
    {
        try
        {
            SaveSettings(true);
            _controller.Start(_settings);
            UpdateControllerState();
        }
        catch (Exception exception)
        {
            HandleUserError("Die Überwachung konnte nicht gestartet werden", exception);
        }
    }

    private void PlayTest()
    {
        try
        {
            SaveSettings(true);
            _controller.PlayNow(_settings);
            UpdateControllerState();
        }
        catch (Exception exception)
        {
            HandleUserError("Die Testwiedergabe konnte nicht gestartet werden", exception);
        }
    }

    private void TrySaveSettings(bool showConfirmation)
    {
        try
        {
            SaveSettings(false);
            if (showConfirmation)
            {
                _statusLabel.Text = "Einstellungen gespeichert.";
            }
        }
        catch (Exception exception)
        {
            HandleUserError("Die Einstellungen konnten nicht gespeichert werden", exception);
        }
    }

    private void SaveSettings(bool validate)
    {
        ReadSettingsFromControls();
        if (validate)
        {
            SettingsValidator.Validate(_settings);
        }

        _settingsStore.Save(_settings);
        _autoStartService.SetEnabled(_settings.AutoStart);
        _logger.Info("Einstellungen gespeichert.");
    }

    private void ReadSettingsFromControls()
    {
        _settings.AudioFilePath = _filePathTextBox.Text.Trim();
        _settings.IntervalMinutes = (int)_intervalNumeric.Value;
        _settings.DeviceId = (_deviceComboBox.SelectedItem as AudioDeviceInfo)?.Id;
        if (string.IsNullOrEmpty(_settings.DeviceId))
        {
            _settings.DeviceId = null;
        }

        _settings.Volume = _volumeTrackBar.Value / 100.0f;
        _settings.AutoStart = _autoStartCheckBox.Checked;
        _settings.StartMinimized = _startMinimizedCheckBox.Checked;
    }

    private void OnControllerStatusChanged(string message)
    {
        RunOnUiThread(() => _statusLabel.Text = message);
    }

    private void OnControllerStateChanged()
    {
        RunOnUiThread(UpdateControllerState);
    }

    private void OnControllerError(Exception exception)
    {
        RunOnUiThread(() => _statusLabel.Text = $"Fehler: {exception.Message}");
    }

    private void UpdateControllerState()
    {
        if (_loadingSettings)
        {
            return;
        }

        var running = _controller.IsRunning;
        _startPauseButton.Text = running ? "Pausieren" : "Start";
        _trayStartPauseItem.Text = running ? "Pausieren" : "Start";
        _testButton.Enabled = !running && !_controller.IsPlaybackActive;
        _trayTestItem.Enabled = _testButton.Enabled;
        _statusLabel.Text = _controller.Status;
        UpdateNextPlaybackLabel();
    }

    private void UpdateNextPlaybackLabel()
    {
        if (_loadingSettings)
        {
            return;
        }

        var nextPlayback = _controller.NextPlaybackUtc;
        if (!_controller.IsRunning)
        {
            _nextPlaybackLabel.Text = "—";
            return;
        }

        if (nextPlayback == null)
        {
            _nextPlaybackLabel.Text = "Warte auf eine stille Audioumgebung …";
            return;
        }

        var remaining = nextPlayback.Value - DateTime.UtcNow;
        if (remaining < TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        _nextPlaybackLabel.Text = $"{nextPlayback.Value.ToLocalTime():HH:mm:ss} Uhr (in {(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2} Min.)";
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _exitRequested = true;
        TrySaveSettings(false);
        _controller.Stop();
        Close();
    }

    private void HandleUserError(string message, Exception exception)
    {
        _logger.Error(message, exception);
        _statusLabel.Text = $"{message}: {exception.Message}";
        if (Visible)
        {
            MessageBox.Show(this, $"{message}:\n\n{exception.Message}", "Speaker Anti Standby",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RunOnUiThread(Action action)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static Label CreateLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft };
    }
}
