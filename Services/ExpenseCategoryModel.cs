using System.Text.RegularExpressions;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace GastoGuru.Services;

public class NoteRow
{
    [LoadColumn(0)] public string Note { get; set; } = string.Empty;
    [LoadColumn(1)] public string Category { get; set; } = string.Empty;
    [LoadColumn(2)] public string Item { get; set; } = string.Empty; // base item, only used for the split
}

public class NotePrediction
{
    [ColumnName("PredictedLabel")] public string Category { get; set; } = string.Empty;
    public float[] Score { get; set; } = Array.Empty<float>();
}

// A text classifier TRAINED with ML.NET on MLData/expense_training.csv.
// Pipeline: text -> word and character n-gram features -> SDCA Maximum Entropy (multiclass logistic regression).
// It is trained once when the app starts and does not call any outside AI service.
public class ExpenseCategoryModel
{
    private readonly MLContext _ml = new MLContext(seed: 7);
    private readonly object _lock = new object();
    private readonly ILogger<ExpenseCategoryModel> _logger;
    private PredictionEngine<NoteRow, NotePrediction>? _engine;
    private string[] _labels = Array.Empty<string>();

    public ExpenseCategoryModel(ILogger<ExpenseCategoryModel> logger)
    {
        _logger = logger;
    }

    public double Accuracy { get; private set; }       // micro accuracy on 20% of items held out from training
    public double MacroAccuracy { get; private set; }
    public double LogLoss { get; private set; }
    public int TrainingRows { get; private set; }
    public DateTime? TrainedAt { get; private set; }

    public static string DataPath => Path.Combine(AppContext.BaseDirectory, "MLData", "expense_training.csv");

    public void EnsureTrained()
    {
        lock (_lock)
        {
            if (_engine == null)
            {
                Train();
            }
        }
    }

    private void Train()
    {
        IDataView data = _ml.Data.LoadFromTextFile<NoteRow>(DataPath, hasHeader: true, separatorChar: ',', allowQuoting: true);

        var pipeline = _ml.Transforms.Conversion.MapValueToKey("Label", nameof(NoteRow.Category))
            .Append(_ml.Transforms.Text.FeaturizeText("Features", nameof(NoteRow.Note)))
            .Append(_ml.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features"))
            .Append(_ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        // 1. Evaluate on ITEMS the model has not seen. All variants of one item ("jeep", "paid jeep today")
        //    stay on the same side, otherwise the test set would contain near-copies of training rows
        //    and the accuracy would look better than it really is.
        var split = _ml.Data.TrainTestSplit(data, testFraction: 0.2, samplingKeyColumnName: nameof(NoteRow.Item), seed: 7);
        var testModel = pipeline.Fit(split.TrainSet);
        var metrics = _ml.MulticlassClassification.Evaluate(testModel.Transform(split.TestSet));
        Accuracy = metrics.MicroAccuracy;
        MacroAccuracy = metrics.MacroAccuracy;
        LogLoss = metrics.LogLoss;

        // 2. Final model trained on all rows
        ITransformer model = pipeline.Fit(data);
        _engine = _ml.Model.CreatePredictionEngine<NoteRow, NotePrediction>(model);

        VBuffer<ReadOnlyMemory<char>> names = default;
        _engine.OutputSchema["Score"].GetSlotNames(ref names);
        _labels = names.DenseValues().Select(n => n.ToString()).ToArray();

        TrainingRows = _ml.Data.CreateEnumerable<NoteRow>(data, reuseRowObject: false).Count();
        TrainedAt = DateTime.Now;
        _logger.LogInformation("Expense model trained on {Rows} rows. Accuracy {Acc:P1}", TrainingRows, Accuracy);
    }

    // Returns every category with its probability, highest first.
    public List<KeyValuePair<string, float>> Predict(string note)
    {
        EnsureTrained();
        lock (_lock)
        {
            NotePrediction p = _engine!.Predict(new NoteRow { Note = Clean(note) });
            var result = new List<KeyValuePair<string, float>>();
            for (int i = 0; i < p.Score.Length && i < _labels.Length; i++)
            {
                result.Add(new KeyValuePair<string, float>(_labels[i], p.Score[i]));
            }
            return result.OrderByDescending(r => r.Value).ToList();
        }
    }

    // "Jollibee lunch PHP 120" -> "jollibee lunch". Amounts are not useful for the category.
    public static string Clean(string? note)
    {
        string text = (note ?? string.Empty).ToLowerInvariant();
        text = Regex.Replace(text, @"(?:php|₱)?\s*\d+(?:[.,]\d+)?", " ");
        text = Regex.Replace(text, @"\s+", " ");
        return text.Trim();
    }
}