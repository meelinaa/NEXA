using System.ComponentModel.DataAnnotations;

namespace NEXA.Application.Configuration;

/// <summary>
/// Machine learning model and ONNX runtime configuration options.
/// </summary>
public class TrackingOptions
{
    /// <summary>
    /// File path to the MediaPipe Palm Detection ONNX model.
    /// </summary>
    [Required]
    public string PalmModelPath { get; set; } = "models/palm_detection.onnx";

    /// <summary>
    /// File path to the MediaPipe Hand Landmark Estimation ONNX model.
    /// </summary>
    [Required]
    public string LandmarkModelPath { get; set; } = "models/handpose_estimation.onnx";

    /// <summary>
    /// File path to the BlazeFace face detection model. Without it, NEXA runs without face tracking.
    /// </summary>
    [Required]
    public string FaceDetectionModelPath { get; set; } = "models/blazeface.onnx";

    /// <summary>
    /// File path to the MediaPipe Face Mesh model. Without it, NEXA runs without face tracking.
    /// </summary>
    [Required]
    public string FaceMeshModelPath { get; set; } = "models/face_mesh.onnx";

    /// <summary>
    /// Whether to run the models on the GPU with DirectML. This needs the ONNX Runtime package with DirectML support.
    /// Without it, NEXA writes a warning to the log and uses the CPU. Default is <c>false</c>.
    /// </summary>
    public bool EnableGpuAcceleration { get; set; }

    /// <summary>
    /// Number of CPU threads per model. Use 0 for the ONNX Runtime default. Default is 2, because the four models
    /// otherwise compete for the same CPU cores.
    /// </summary>
    [Range(0, 256)]
    public int IntraOpThreads { get; set; } = 2;

    /// <summary>
    /// Whether idle model threads keep checking for new work instead of sleeping. This keeps CPU cores busy
    /// between two runs. Default is <c>false</c>.
    /// </summary>
    public bool AllowThreadSpinning { get; set; }
}
