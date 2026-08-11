namespace Agent.Similarity;

/// <summary>
/// Provides methods to calculate cosine similarity between vectors.
/// </summary>
public sealed class CosineSimilarityMetric : ISimilarityMetric
{
    /// <summary>
    /// Calculates cosine similarity between two vectors.
    /// </summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Similarity score between the two vectors.</returns>
    public double Compute(float[] vectorA, float[] vectorB)
    {
        if (vectorA.Length != vectorB.Length)
        {
            throw new ArgumentException("Vectors must have the same length.");
        }

        float dot = 0f;
        float magA = 0f;
        float magB = 0f;

        for (int i = 0; i < vectorA.Length; i++)
        {
            dot += vectorA[i] * vectorB[i];
            magA += vectorA[i] * vectorA[i];
            magB += vectorB[i] * vectorB[i];
        }

        if (magA == 0f || magB == 0f)
        {
            return 0d;
        }

        return dot / ((float)Math.Sqrt(magA) * (float)Math.Sqrt(magB));
    }
}
