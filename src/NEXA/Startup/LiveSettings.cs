using System;
using System.IO;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Engine;
using NEXA.Presentation.Gestures.AwayLock;
using Serilog;

namespace NEXA.Startup;

/// <summary>
/// Takes over changes of <c>appsettings.json</c> while NEXA runs, for example from the settings window. The camera
/// window then shows the effect at once.
/// <para>
/// <b>Never during a gesture:</b> A change is only taken over while no gesture is in progress, so it neither breaks
/// off a gesture nor triggers one. Values with mistakes are rejected with the same rules as at the start. Some values,
/// such as the camera or the filter, only change at the next start.
/// </para>
/// <para>
/// <b>Switches:</b> The away lock and the feedback on the desktop can also be switched with a key. A changed file only
/// switches them if their value in the file has changed, so that saving another value never undoes a key. NEXA
/// remembers the new state for the next start.
/// </para>
/// </summary>
public sealed class LiveSettings : IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<LiveSettings>();

    private readonly string _directory;
    private readonly ICalibrationStore _calibration;
    private readonly IGestureArbitrator _arbitrator;
    private readonly DwellClickDetector _dwell;
    private readonly ScreenCoordinateMapper _mapper;
    private readonly NexaControllerBundle _controllers;
    private readonly DesktopFeedback _desktop;
    private readonly FunctionSwitches? _switches;
    private readonly FileSystemWatcher? _watcher;
    private volatile bool _hasChanges;
    private bool _lockWhenAway;
    private bool _feedbackOnDesktop;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSettings"/> class and starts watching the file.
    /// </summary>
    /// <param name="directory">The folder of <c>appsettings.json</c>.</param>
    /// <param name="calibration">The calibration, which keeps its values also after a change of the file.</param>
    /// <param name="arbitrator">Tells whether a gesture is in progress.</param>
    /// <param name="dwell">The dwell click.</param>
    /// <param name="mapper">Converts camera pixels into screen pixels.</param>
    /// <param name="controllers">All gestures.</param>
    /// <param name="desktop">The feedback on the desktop.</param>
    /// <param name="switches">Optional switches, which remember a changed switch for the next start.</param>
    /// <param name="initial">The settings at the start. A switch in the file only applies once it differs from them.</param>
    public LiveSettings(
        string directory,
        ICalibrationStore calibration,
        IGestureArbitrator arbitrator,
        DwellClickDetector dwell,
        ScreenCoordinateMapper mapper,
        NexaControllerBundle controllers,
        DesktopFeedback desktop,
        FunctionSwitches? switches = null,
        GestureOptions? initial = null)
    {
        _directory = directory;
        _calibration = calibration;
        _arbitrator = arbitrator;
        _dwell = dwell;
        _mapper = mapper;
        _controllers = controllers;
        _desktop = desktop;
        _switches = switches;
        GestureOptions start = initial ?? new GestureOptions();
        _lockWhenAway = start.LockWhenAway;
        _feedbackOnDesktop = start.ShowFeedbackOnDesktop;

        if (Directory.Exists(directory))
        {
            _watcher = new FileSystemWatcher(directory, "appsettings.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _watcher.Changed += (_, _) => _hasChanges = true;
            _watcher.Created += (_, _) => _hasChanges = true;
            _watcher.Renamed += (_, _) => _hasChanges = true;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the file has changed and the change waits to be taken over.
    /// </summary>
    public bool HasChanges => _hasChanges;

    /// <summary>
    /// Marks the file as changed, as the watcher does.
    /// </summary>
    public void NotifyChanged() => _hasChanges = true;

    /// <summary>
    /// Takes over a change of the file, if there is one and no gesture is in progress. The main loop calls it.
    /// </summary>
    /// <returns><c>true</c> if new values were taken over.</returns>
    public bool Update()
    {
        if (!_hasChanges || _arbitrator.ActiveGesture != null)
        {
            return false;
        }

        _hasChanges = false;
        NexaConfiguration configuration;
        try
        {
            configuration = ConfigurationLoader.Load(_directory);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or FormatException)
        {
            Logger.Warning("The changed settings were not taken over: {Error}", ex.Message);
            return false;
        }

        ConfigurationLoader.ApplyCalibration(configuration, _calibration);
        Apply(configuration);
        Logger.Information("The changed settings were taken over");
        return true;
    }

    /// <summary>
    /// Takes over the values that can change while NEXA runs.
    /// </summary>
    /// <param name="configuration">The checked settings.</param>
    public void Apply(NexaConfiguration configuration)
    {
        GestureOptions gestures = configuration.Gestures;
        _dwell.DwellState.RequiredDwellSeconds = gestures.DwellClickMilliseconds / 1000.0;
        _dwell.DwellState.DwellRadiusPx = gestures.DwellRadiusPixels;
        _mapper.Margin = gestures.ScreenComfortMarginPercent;

        if (gestures.ShowFeedbackOnDesktop != _feedbackOnDesktop)
        {
            _feedbackOnDesktop = gestures.ShowFeedbackOnDesktop;
            _desktop.Enabled = _feedbackOnDesktop;
            _switches?.Remember("DesktopFeedback", _feedbackOnDesktop);
        }

        if (gestures.LockWhenAway != _lockWhenAway && _controllers.ExtraGestures.OfType<AwayLockController>().FirstOrDefault() is { } awayLock)
        {
            _lockWhenAway = gestures.LockWhenAway;
            awayLock.Enabled = _lockWhenAway;
            _switches?.Remember(awayLock.Name, _lockWhenAway);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _watcher?.Dispose();
    }
}
