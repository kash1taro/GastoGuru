using System.Text.RegularExpressions;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace GastoGuru.Services;

public class IntentRow
{
    [LoadColumn(0)] public string Question { get; set; } = string.Empty;
    [LoadColumn(1)] public string Intent { get; set; } = string.Empty;
    [LoadColumn(2)] public string Group { get; set; } = string.Empty; // base phrasing, only used for the split
}

public class IntentPrediction
{
    [ColumnName("PredictedLabel")] public string Intent { get; set; } = string.Empty;
    public float[] Score { get; set; } = Array.Empty<float>();
}

// Decides WHAT the user is asking (allowance left, can I afford, goal progress, ...).
// Same family of model as the expense categorizer: text features + SDCA Maximum Entropy, trained at startup.
// It never writes the answer. The numbers come from the database, calculated in C#.
public class IntentModel
{
    private readonly MLContext _ml = new MLContext(seed: 11);
    private readonly object _lock = new object();
    private readonly ILogger<IntentModel> _logger;
    private PredictionEngine<IntentRow, IntentPrediction>? _engine;
    private string[] _labels = Array.Empty<string>();

    public IntentModel(ILogger<IntentModel> logger)
    {
        _logger = logger;
    }

    public double Accuracy { get; private set; }      // on phrasings held out from training
    public int TrainingRows { get; private set; }
    public int Intents => _labels.Length;

    public static string DataPath => Path.Combine(AppContext.BaseDirectory, "MLData", "intent_training.csv");

    public void EnsureTrained()
    {
        lock (_lock)
        {
            if (_engine == null) Train();
        }
    }

    private void Train()
    {
        IDataView data = _ml.Data.LoadFromTextFile<IntentRow>(DataPath, hasHeader: true, separatorChar: ',', allowQuoting: true);

        var pipeline = _ml.Transforms.Conversion.MapValueToKey("Label", nameof(IntentRow.Intent))
            .Append(_ml.Transforms.Text.FeaturizeText("Features", nameof(IntentRow.Question)))
            .Append(_ml.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features"))
            .Append(_ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        // Test on phrasings the model has never seen: all variants of one phrasing share a Group
        var split = _ml.Data.TrainTestSplit(data, testFraction: 0.2, samplingKeyColumnName: nameof(IntentRow.Group), seed: 11);
        var testModel = pipeline.Fit(split.TrainSet);
        Accuracy = _ml.MulticlassClassification.Evaluate(testModel.Transform(split.TestSet)).MicroAccuracy;

        ITransformer model = pipeline.Fit(data);
        _engine = _ml.Model.CreatePredictionEngine<IntentRow, IntentPrediction>(model);

        VBuffer<ReadOnlyMemory<char>> names = default;
        _engine.OutputSchema["Score"].GetSlotNames(ref names);
        _labels = names.DenseValues().Select(n => n.ToString()).ToArray();

        TrainingRows = _ml.Data.CreateEnumerable<IntentRow>(data, reuseRowObject: false).Count();
        _logger.LogInformation("Intent model trained on {Rows} rows. Accuracy {Acc:P1}", TrainingRows, Accuracy);
    }

    public (string Intent, float Confidence) Predict(string question)
    {
        EnsureTrained();
        lock (_lock)
        {
            IntentPrediction p = _engine!.Predict(new IntentRow { Question = Clean(question) });
            int best = 0;
            for (int i = 1; i < p.Score.Length; i++)
            {
                if (p.Score[i] > p.Score[best]) best = i;
            }
            return (_labels[best], p.Score[best]);
        }
    }

    // Must match norm() in tools/generate_intent_data.py: amounts become "amt", punctuation is removed.
    public static string Clean(string? text)
    {
        string t = (text ?? string.Empty).ToLowerInvariant();
        t = Regex.Replace(t, @"(?:php|₱)?\s*\d[\d,]*(?:\.\d+)?\s*(?:k\b|thousand|libo)?", " amt ");
        t = Regex.Replace(t, @"[^\p{L}\p{N}_\s]", " ");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }
}
