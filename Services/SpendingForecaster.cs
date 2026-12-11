using Microsoft.ML;
using Microsoft.ML.Transforms.TimeSeries;

namespace GastoGuru.Services;

public class DailyPoint
{
    public float Amount { get; set; }
}

public class SsaOutput
{
    public float[] Forecast { get; set; } = Array.Empty<float>();
    public float[] Lower { get; set; } = Array.Empty<float>();
    public float[] Upper { get; set; } = Array.Empty<float>();
}

public record SeriesForecast(decimal Total, decimal UpperTotal, string Method);

// Forecasts future spending from a list of daily totals.
// With 21+ days of history it fits an ML.NET Singular Spectrum Analysis (SSA) model,
// which learns weekly patterns (for example more food spending on school days).
public class SpendingForecaster
{
    public const int MinDaysForSsa = 21;

    public SeriesForecast Forecast(IReadOnlyList<decimal> daily, int horizon)
    {
        if (daily.Count == 0 || daily.All(d => d == 0))
        {
            return new SeriesForecast(0, 0, "No history yet");
        }

        if (daily.Count < MinDaysForSsa)
        {
            return MovingAverage(daily, horizon);
        }

        try
        {
            var ml = new MLContext(seed: 7);
            IDataView view = ml.Data.LoadFromEnumerable(daily.Select(d => new DailyPoint { Amount = (float)d }));

            var pipeline = ml.Forecasting.ForecastBySsa(
                outputColumnName: nameof(SsaOutput.Forecast),
                inputColumnName: nameof(DailyPoint.Amount),
                windowSize: 7,
                seriesLength: Math.Min(daily.Count, 56),
                trainSize: daily.Count,
                horizon: horizon,
                confidenceLevel: 0.80f,
                confidenceLowerBoundColumn: nameof(SsaOutput.Lower),
                confidenceUpperBoundColumn: nameof(SsaOutput.Upper));

            var model = pipeline.Fit(view);
            var engine = model.CreateTimeSeriesEngine<DailyPoint, SsaOutput>(ml);
            SsaOutput result = engine.Predict();

            decimal total = result.Forecast.Sum(v => (decimal)Math.Max(0f, v));
            decimal upper = result.Upper.Sum(v => (decimal)Math.Max(0f, v));
            return new SeriesForecast(Math.Round(total, 2), Math.Round(Math.Max(total, upper), 2), "SSA time-series model");
        }
        catch
        {
            return MovingAverage(daily, horizon);
        }
    }

    private static SeriesForecast MovingAverage(IReadOnlyList<decimal> daily, int horizon)
    {
        var recent = daily.Skip(Math.Max(0, daily.Count - 7)).ToList();
        decimal avg = recent.Average();
        return new SeriesForecast(Math.Round(avg * horizon, 2), Math.Round(avg * horizon * 1.2m, 2), "7-day moving average");
    }
}
