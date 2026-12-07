public abstract class SnowConsoleProfile
{
    private static readonly float[] DefaultWeights = { 1f, 1f, 1f, 1f, 1f };

    private readonly float[] answer;
    private readonly float[] weights;
    public float[] Values { get; }
    public bool Edited { get; private set; }

    protected SnowConsoleProfile(
        float density, float moisture, float compaction, float crystalSize, float temperature,
        float[] weights = null)
    {
        answer = new[] { density, moisture, compaction, crystalSize, temperature };
        this.weights = (weights != null && weights.Length == answer.Length) ? weights : DefaultWeights;
        Values = new float[answer.Length];
    }

    public float AnswerAt(int index) => answer[index];

    public float ErrorAt(int index) => System.Math.Abs(Values[index] - answer[index]);

    public float WeightAt(int index) => weights[index];

    /// <summary>
    /// Compute weighted RMS match in [0, 1] using per-profile acoustic weights and optional tolerance.
    /// </summary>
    public float ComputeScore(float tolerance = 0f)
    {
        float clampedTolerance = tolerance < 0f ? 0f : (tolerance >= 1f ? 0.999f : tolerance);
        float denom = 1f - clampedTolerance;
        float weightedSqError = 0f;
        float totalWeight = 0f;

        for (int i = 0; i < answer.Length; i++)
        {
            float w = weights[i] > 0f ? weights[i] : 0f;
            if (w <= 0f) continue;

            float rawError = ErrorAt(i);
            float err = rawError <= clampedTolerance ? 0f : (rawError - clampedTolerance) / denom;
            weightedSqError += w * err * err;
            totalWeight += w;
        }

        if (totalWeight <= 0f) return 1f;
        float rms = (float)System.Math.Sqrt(weightedSqError / totalWeight);
        float score = 1f - rms;
        return score < 0f ? 0f : (score > 1f ? 1f : score);
    }

    public void Adjust(int index, float value)
    {
        Values[index] = value;
        Edited = true;
    }
}
