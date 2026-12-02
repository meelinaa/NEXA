using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using NEXA.Application.Configuration;

namespace NEXA.Settings;

/// <summary>
/// Shows the most important settings of <c>appsettings.json</c> and saves them. NEXA takes the change over while it
/// runs, so the camera window shows the effect at once.
/// </summary>
public partial class MainWindow : Window
{
    private string _path;
    private SettingsDocument _document = SettingsDocument.Parse(string.Empty);

    /// <summary>
    /// Initializes a new instance of the <see cref="MainWindow"/> class. The path of the file can be given as the
    /// first argument. Otherwise, the file next to this program is used.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        string[] arguments = Environment.GetCommandLineArgs();
        _path = arguments.Length > 1 ? arguments[1] : Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        Load();
    }

    private void Load()
    {
        FileText.Text = _path;
        ErrorText.Text = string.Empty;
        try
        {
            _document = SettingsDocument.Parse(File.Exists(_path) ? File.ReadAllText(_path) : string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ErrorText.Text = $"The file cannot be read: {ex.Message}";
            return;
        }

        GestureOptions defaults = new();
        DwellSlider.Value = Read("Gestures:DwellClickMilliseconds", defaults.DwellClickMilliseconds);
        RadiusSlider.Value = Read("Gestures:DwellRadiusPixels", defaults.DwellRadiusPixels);
        MarginSlider.Value = Read("Gestures:ScreenComfortMarginPercent", defaults.ScreenComfortMarginPercent) * 100;
        PredictionSlider.Value = Read("Filtering:PredictionMilliseconds", 0);
        LockBox.IsChecked = _document.Get("Gestures:LockWhenAway") == "true";
        DesktopBox.IsChecked = _document.Get("Gestures:ShowFeedbackOnDesktop") == "true";
        WakeBox.IsChecked = _document.Get("Gestures:RequireWakeGesture") == "true";
    }

    private double Read(string path, double fallback)
    {
        return double.TryParse(_document.Get(path), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        OpenFileDialog dialog = new() { Filter = "Settings of NEXA|appsettings.json", FileName = _path };
        if (dialog.ShowDialog(this) == true)
        {
            _path = dialog.FileName;
            Load();
        }
    }

    // The same rules as at the start of NEXA. A file with mistakes is never saved.
    private void OnSave(object sender, RoutedEventArgs e)
    {
        _document.Set("Gestures:DwellClickMilliseconds", (int)DwellSlider.Value);
        _document.Set("Gestures:DwellRadiusPixels", RadiusSlider.Value);
        _document.Set("Gestures:ScreenComfortMarginPercent", MarginSlider.Value / 100.0);
        _document.Set("Filtering:PredictionMilliseconds", (int)PredictionSlider.Value);
        _document.Set("Gestures:LockWhenAway", LockBox.IsChecked == true);
        _document.Set("Gestures:ShowFeedbackOnDesktop", DesktopBox.IsChecked == true);
        _document.Set("Gestures:RequireWakeGesture", WakeBox.IsChecked == true);

        string errors = string.Join(Environment.NewLine, _document.Validate());
        if (errors.Length > 0)
        {
            ErrorText.Text = errors;
            return;
        }

        try
        {
            File.WriteAllText(_path, _document.ToString());
            ErrorText.Text = string.Empty;
            FileText.Text = $"{_path} (saved {DateTime.Now:HH:mm:ss})";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = $"The file cannot be saved: {ex.Message}";
        }
    }
}
