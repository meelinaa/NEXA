using System;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision;

/// <summary>
/// Makes the small OpenCV matrices easier to read that describe how an image is moved and turned.
/// </summary>
internal static class MatrixExtensions
{
    extension(Mat matrix)
    {
        /// <summary>
        /// Gets or sets a value of a matrix with <see cref="double"/> values, such as the result of
        /// <see cref="Cv2.GetRotationMatrix2D"/>. OpenCV does not check the type of the values. Without this check, an
        /// image would return meaningless numbers or even the memory of other objects.
        /// </summary>
        /// <param name="row">The row, starting at 0.</param>
        /// <param name="column">The column, starting at 0.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ArgumentException">The matrix contains other values, for example because it is an image.</exception>
        public double this[int row, int column]
        {
            get
            {
                EnsureDoubleValues(matrix);
                return matrix.At<double>(row, column);
            }
            set
            {
                EnsureDoubleValues(matrix);
                matrix.Set(row, column, value);
            }
        }
    }

    private static void EnsureDoubleValues(Mat matrix)
    {
        if (matrix.Type() != MatType.CV_64FC1)
        {
            throw new ArgumentException($"Expected a matrix with double values, but got {matrix.Type()}.", nameof(matrix));
        }
    }
}
