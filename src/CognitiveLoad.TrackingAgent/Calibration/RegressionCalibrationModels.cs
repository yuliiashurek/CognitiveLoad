// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Calibration;
//
// public sealed class RegressionCalibrationModel  IGazeCalibrationModel
// {
//     private readonly Func<double, double, double[]> _features;
//     private readonly double[] _xCoefficients;
//     private readonly double[] _yCoefficients;
//
//     private RegressionCalibrationModel(
//         string modelId,
//         Func<double, double, double[]> features,
//         double[] xCoefficients,
//         double[] yCoefficients)
//     {
//         ModelId = modelId;
//         _features = features;
//         _xCoefficients = xCoefficients;
//         _yCoefficients = yCoefficients;
//     }
//
//     public string ModelId { get; }
//     public double[] ExportXCoefficients() => (double[])_xCoefficients.Clone();
//     public double[] ExportYCoefficients() => (double[])_yCoefficients.Clone();
//
//     public ScreenPoint Predict(double yawRadians, double pitchRadians)
//     {
//         var features = _features(yawRadians, pitchRadians);
//         return new ScreenPoint(Dot(features, _xCoefficients), Dot(features, _yCoefficients));
//     }
//
//     public static RegressionCalibrationModel FitAffine(IReadOnlyCollection<CalibrationObservation> observations) =>
//         Fit("affine-v1", observations, static (yaw, pitch) => [1, yaw, pitch]);
//
//     public static RegressionCalibrationModel FitPolynomial2(IReadOnlyCollection<CalibrationObservation> observations) =>
//         Fit(
//             "polynomial2-v1",
//             observations,
//             static (yaw, pitch) => [1, yaw, pitch, yaw * yaw, yaw * pitch, pitch * pitch]);
//
//     public static RegressionCalibrationModel Restore(string modelId, double[] xCoefficients, double[] yCoefficients)
//     {
//         ArgumentNullException.ThrowIfNull(xCoefficients);
//         ArgumentNullException.ThrowIfNull(yCoefficients);
//         Func<double, double, double[]> featureFactory = modelId switch
//         {
//             "affine-v1" => static (double yaw, double pitch) => new[] { 1d, yaw, pitch },
//             "polynomial2-v1" => static (double yaw, double pitch) => new[] { 1d, yaw, pitch, yaw * yaw, yaw * pitch, pitch * pitch },
//             _ => throw new ArgumentException("Unsupported calibration model.", nameof(modelId))
//         };
//         var expected = modelId == "affine-v1" ? 3  6;
//         if (xCoefficients.Length != expected || yCoefficients.Length != expected
//             || xCoefficients.Any(x => !double.IsFinite(x)) || yCoefficients.Any(x => !double.IsFinite(x)))
//             throw new ArgumentException("Invalid calibration coefficients.");
//         return new RegressionCalibrationModel(modelId, featureFactory, (double[])xCoefficients.Clone(), (double[])yCoefficients.Clone());
//     }
//
//     private static RegressionCalibrationModel Fit(
//         string modelId,
//         IReadOnlyCollection<CalibrationObservation> observations,
//         Func<double, double, double[]> featureFactory)
//     {
//         ArgumentNullException.ThrowIfNull(observations);
//         if (observations.Count == 0)
//         {
//             throw new ArgumentException("At least one calibration observation is required.", nameof(observations));
//         }
//
//         var rows = observations
//             .Select(observation => featureFactory(observation.MedianYawRadians, observation.MedianPitchRadians))
//             .ToArray();
//         var expectedColumns = rows[0].Length;
//         if (observations.Count < expectedColumns)
//         {
//             throw new ArgumentException(
//                 $"Calibration model {modelId} requires at least {expectedColumns} observations.",
//                 nameof(observations));
//         }
//
//         var x = observations.Select(observation => observation.Target.X).ToArray();
//         var y = observations.Select(observation => observation.Target.Y).ToArray();
//         return new RegressionCalibrationModel(
//             modelId,
//             featureFactory,
//             LeastSquares.Solve(rows, x),
//             LeastSquares.Solve(rows, y));
//     }
//
//     private static double Dot(IReadOnlyList<double> left, IReadOnlyList<double> right)
//     {
//         var value = 0d;
//         for (var index = 0; index < left.Count; index++)
//         {
//             value += left[index] * right[index];
//         }
//
//         return value;
//     }
// }
//
// internal static class LeastSquares
// {
//     public static double[] Solve(IReadOnlyList<double[]> rows, IReadOnlyList<double> target)
//     {
//         var columns = rows[0].Length;
//         var normal = new double[columns, columns];
//         var right = new double[columns];
//
//         for (var row = 0; row < rows.Count; row++)
//         {
//             for (var left = 0; left < columns; left++)
//             {
//                 right[left] += rows[row][left] * target[row];
//                 for (var column = 0; column < columns; column++)
//                 {
//                     normal[left, column] += rows[row][left] * rows[row][column];
//                 }
//             }
//         }
//
//         for (var diagonal = 0; diagonal < columns; diagonal++)
//         {
//             normal[diagonal, diagonal] += 1e-8;
//         }
//
//         return GaussianElimination(normal, right);
//     }
//
//     private static double[] GaussianElimination(double[,] matrix, double[] vector)
//     {
//         var size = vector.Length;
//         for (var pivot = 0; pivot < size; pivot++)
//         {
//             var selected = pivot;
//             for (var row = pivot + 1; row < size; row++)
//             {
//                 if (Math.Abs(matrix[row, pivot]) > Math.Abs(matrix[selected, pivot]))
//                 {
//                     selected = row;
//                 }
//             }
//
//             if (Math.Abs(matrix[selected, pivot]) < 1e-12)
//             {
//                 throw new InvalidOperationException("Calibration observations are rank deficient.");
//             }
//
//             SwapRows(matrix, vector, pivot, selected);
//             var divisor = matrix[pivot, pivot];
//             for (var column = pivot; column < size; column++)
//             {
//                 matrix[pivot, column] /= divisor;
//             }
//             vector[pivot] /= divisor;
//
//             for (var row = 0; row < size; row++)
//             {
//                 if (row == pivot)
//                 {
//                     continue;
//                 }
//
//                 var factor = matrix[row, pivot];
//                 for (var column = pivot; column < size; column++)
//                 {
//                     matrix[row, column] -= factor * matrix[pivot, column];
//                 }
//                 vector[row] -= factor * vector[pivot];
//             }
//         }
//
//         return vector;
//     }
//
//     private static void SwapRows(double[,] matrix, double[] vector, int first, int second)
//     {
//         if (first == second)
//         {
//             return;
//         }
//
//         for (var column = 0; column < vector.Length; column++)
//         {
//             (matrix[first, column], matrix[second, column]) = (matrix[second, column], matrix[first, column]);
//         }
//         (vector[first], vector[second]) = (vector[second], vector[first]);
//     }
// }
