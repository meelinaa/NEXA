namespace NEXA.Startup;

/// <summary>
/// Where the camera images come from: one of these three sources. Only the default value is empty, so every variable
/// needs a start value. If a new source is added, the compiler reports every <c>switch</c> expression that does not
/// handle it yet.
/// </summary>
public union VideoSource(Webcam, NetworkCamera, PhoneCamera, RecordedMovements);

/// <summary>
/// A webcam that is connected to this PC.
/// </summary>
/// <param name="Index">The index of the webcam. If it is not set, the value from appsettings.json is used.</param>
public sealed record Webcam(int? Index = null);

/// <summary>
/// A network video stream, for example from an IP camera.
/// </summary>
/// <param name="Address">The address of the stream. It can contain a password.</param>
public sealed record NetworkCamera(string Address);

/// <summary>
/// The camera of a phone.
/// </summary>
public sealed record PhoneCamera;

/// <summary>
/// A recording of hand movements. It replaces the camera and the recognition.
/// </summary>
/// <param name="Path">The path of the recording.</param>
public sealed record RecordedMovements(string Path);
