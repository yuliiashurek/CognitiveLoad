# Analytics

`IntegralWorkloadIndex` calculates the frozen seven or eight metric workload estimate.
It has no database or web dependencies. Infrastructure supplies the dataset row,
camera policy, calibration status and completion status.

Model parameters and the model version remain unchanged by this package move.
NASA-TLX is only used for reporting the prediction residual, never as a prediction input.
Missing measurements return an explicit status instead of a zero score.
