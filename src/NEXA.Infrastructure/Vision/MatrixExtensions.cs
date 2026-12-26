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
        /// <see cref="Cv2.GetRotationMatrix2D"/>. OpenCV does not check the type of the values or the position. Without
        /// these checks, an image or a wrong position would return meaningless numbers or the memory of other objects.
        /// Writing could even crash the process.
        /// </summary>
        /// <param name="row">The row, starting at 0.</param>
        /// <param name="column">The column, starting at 0.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ArgumentException">The matrix contains other values, for example because it is an image.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The matrix does not have this position.</exception>
        public double this[int row, int column]
        {
            get
            {
                CheckAccess(matrix, row, column);
                return matrix.At<double>(row, column);
            }
            set
            {
                CheckAccess(matrix, row, column);
                matrix.Set(row, column, value);
            }
        }
    }

    private static void CheckAccess(Mat matrix, int row, int column)
    {
        if (matrix.Type() != MatType.CV_64FC1)
        {
            throw new ArgumentException($"Expected a matrix with double values, but got {matrix.Type()}.", nameof(matrix));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, matrix.Rows);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, matrix.Cols);
    }
}
