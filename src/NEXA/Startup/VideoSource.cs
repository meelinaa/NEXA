namespace NEXA.Startup;

/// <summary>
/// Where the camera images come from. This is always exactly one of these three sources. If a new one is added, the
/// compiler reports every <c>switch</c> expression that does not handle it yet.
/// </summary>
public union VideoSource(Webcam, NetworkCamera, PhoneCamera);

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
