import type { CalibratedPoint, CalibrationModel, CalibrationObservation } from "./model";

const AFFINE_ORDER = ["1", "yaw", "pitch"];
const POLYNOMIAL_ORDER = ["1", "yaw", "pitch", "yaw*yaw", "yaw*pitch", "pitch*pitch"];

export function fitCalibration(observations: readonly CalibrationObservation[], polynomial = false): CalibrationModel
{
	const order = polynomial ? POLYNOMIAL_ORDER : AFFINE_ORDER;
	if (observations.length < order.length)
	{
		throw new Error("Not enough calibration observations.");
	}
	const rows = observations.map(value => features(value.yawRadians, value.pitchRadians, polynomial));
	return {
		modelType: polynomial ? "polynomial2-v1" : "affine-v1",
		xCoefficients: leastSquares(rows, observations.map(value => value.targetX)),
		yCoefficients: leastSquares(rows, observations.map(value => value.targetY)),
		featureOrder: [...order]
	};
}

export function predict(model: CalibrationModel, yaw: number, pitch: number): CalibratedPoint
{
	const row = features(yaw, pitch, model.modelType === "polynomial2-v1");
	const x = dot(row, model.xCoefficients);
	const y = dot(row, model.yCoefficients);
	return {
		x,
		y,
		zone2x2: `${Math.min(1, Math.floor(clamp(x) * 2))}:${Math.min(1, Math.floor(clamp(y) * 2))}`,
		zone3x3: `${Math.min(2, Math.floor(clamp(x) * 3))}:${Math.min(2, Math.floor(clamp(y) * 3))}`
	};
}

export interface PointQuality
{
	accepted: boolean;
	validCount: number;
	validFraction: number;
	meanConfidence: number;
	medianConfidence: number;
	yawStandardDeviation: number;
	pitchStandardDeviation: number;
	reasons: string[];
}
export function evaluatePoint(samples: readonly {
	valid: boolean;
	yawRadians: number | null;
	pitchRadians: number | null;
	faceConfidence: number | null
}[]): PointQuality
{
	const valid = samples.filter(
		value => value.valid && value.yawRadians !== null && value.pitchRadians !== null && Number.isFinite(
			value.yawRadians) && Number.isFinite(value.pitchRadians));
	const yaw = valid.map(value => value.yawRadians!);
	const pitch = valid.map(value => value.pitchRadians!);
	const yawStandardDeviation = standardDeviation(yaw);
	const pitchStandardDeviation = standardDeviation(pitch);
	const validFraction = samples.length ? valid.length / samples.length : 0;
	const confidences = valid.map(value => value.faceConfidence ?? 0);
	const meanConfidence = confidences.length ? confidences.reduce((a, b) => a + b, 0) / confidences.length : 0;
	const medianConfidence = median(confidences);
	const reasons: string[] = [];
	if (valid.length < 12)
	{
		reasons.push("insufficient-valid-samples");
	}
	if (validFraction < 0.7)
	{
		reasons.push("tracking-loss");
	}
	if (meanConfidence < 0.65)
	{
		reasons.push("low-confidence");
	}
	if (yawStandardDeviation > 0.35 || pitchStandardDeviation > 0.30)
	{
		reasons.push("unstable-signal");
	}
	return {
		accepted: reasons.length === 0,
		validCount: valid.length,
		validFraction,
		meanConfidence,
		medianConfidence,
		yawStandardDeviation,
		pitchStandardDeviation,
		reasons
	};
}

export function aggregatePoint(targetX: number, targetY: number, samples: readonly {
	yawRadians: number | null;
	pitchRadians: number | null;
	valid: boolean
}[]): CalibrationObservation
{
	const valid = samples.filter(
		value => value.valid && value.yawRadians !== null && value.pitchRadians !== null && Number.isFinite(
			value.yawRadians) && Number.isFinite(value.pitchRadians));
	return {
		targetX,
		targetY,
		yawRadians: median(valid.map(value => value.yawRadians!)),
		pitchRadians: median(valid.map(value => value.pitchRadians!))
	};
}

export function validationError(model: CalibrationModel, observations: readonly CalibrationObservation[]):
	{
		mean: number;
		median: number;
		p95: number
	}
{
	const errors = observations.map(value =>
	{
		const point = predict(model, value.yawRadians, value.pitchRadians);
		return Math.hypot(point.x - value.targetX, point.y - value.targetY);
	}).sort((a, b) => a - b);
	if (!errors.length || errors.some(x => !Number.isFinite(x)))
	{
		return {
			mean: Infinity,
			median: Infinity,
			p95: Infinity
		};
	}
	return {
		mean: errors.reduce((a, b) => a + b, 0) / Math.max(1, errors.length),
		median: median(errors),
		p95: errors[Math.min(errors.length - 1, Math.floor(errors.length * .95))] ?? Infinity
	};
}

function features(yaw: number, pitch: number, polynomial: boolean): number[]
{
	return polynomial ? [1, yaw, pitch, yaw * yaw, yaw * pitch, pitch * pitch] : [1, yaw, pitch];
}
function dot(a: readonly number[], b: readonly number[]): number
{
	return a.reduce((sum, value, index) => sum + value * b[index], 0);
}
function clamp(value: number): number
{
	return Math.max(0, Math.min(1, value));
}
function median(values: readonly number[]): number
{
	const sorted = [...values].sort((a, b) => a - b);
	if (!sorted.length)
	{
		return 0;
	}
	const i = Math.floor(sorted.length / 2);
	return sorted.length % 2 ? sorted[i] : (sorted[i - 1] + sorted[i]) / 2;
}
function standardDeviation(values: readonly number[]): number
{
	if (values.length < 2)
	{
		return values.length ? 0 : Infinity;
	}
	const mean = values.reduce((a, b) => a + b, 0) / values.length;
	return Math.sqrt(values.reduce((sum, value) => sum + (value - mean) ** 2, 0) / (values.length - 1));
}
function leastSquares(rows: readonly number[][], target: readonly number[]): number[]
{
	const n = rows[0].length, matrix = Array.from({ length: n }, () => Array(n).fill(0)), right = Array(n).fill(0);
	for (let r = 0; r < rows.length; r++)
		for (let a = 0; a < n; a++)
		{
			right[a] += rows[r][a] * target[r];
			for (let b = 0; b < n; b++)
				matrix[a][b] += rows[r][a] * rows[r][b];
		}
	for (let i = 0; i < n; i++)
		matrix[i][i] += 1e-8;
	for (let p = 0; p < n; p++)
	{
		let selected = p;
		for (let r = p + 1; r < n; r++)
			if (Math.abs(matrix[r][p]) > Math.abs(matrix[selected][p]))
			{
				selected = r;
			}
		[matrix[p], matrix[selected]] = [matrix[selected], matrix[p]];
		[right[p], right[selected]] = [right[selected], right[p]];
		const d = matrix[p][p];
		if (Math.abs(d) < 1e-12)
		{
			throw new Error("Calibration observations are rank deficient.");
		}
		for (let c = p; c < n; c++)
			matrix[p][c] /= d;
		right[p] /= d;
		for (let r = 0; r < n; r++)
		{
			if (r === p)
			{
				continue;
			}
			const f = matrix[r][p];
			for (let c = p; c < n; c++)
				matrix[r][c] -= f * matrix[p][c];
			right[r] -= f * right[p];
		}
	}
	return right;
}

// Protocol thresholds in normalized viewport units, not claims about device accuracy.
export function acceptsValidation(metrics: {
	mean: number;
	p95: number
}, points: number): boolean
{
	return points === 5 && Number.isFinite(metrics.mean) && Number.isFinite(metrics.p95)
		&& metrics.mean <= 0.15 && metrics.p95 <= 0.25;
}

// Select complexity using training points only. Independent validation remains untouched.
export function selectCalibration(observations: readonly CalibrationObservation[]): CalibrationModel
{
	const affine = fitCalibration(observations);
	if (observations.length < 9)
	{
		return affine;
	}
	const score = (polynomial: boolean): number =>
	{
		try
		{
			const errors = observations.map((point, index) => validationError(
				fitCalibration(observations.filter((_, i) => i !== index), polynomial), [point]).mean);
			return errors.every(Number.isFinite) ? Math.sqrt(errors.reduce((sum, e) => sum + e * e, 0) / errors.length) : Infinity;
		}
		catch
		{
			return Infinity;
		}
	};
	const linearError = score(false), curvedError = score(true);
	// Demand a meaningful improvement; near ties retain the simpler model.
	return curvedError < linearError * .8 && linearError - curvedError > .01
		? fitCalibration(observations, true) : affine;
}
