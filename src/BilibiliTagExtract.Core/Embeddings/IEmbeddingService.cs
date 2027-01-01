namespace BilibiliTagExtract.Core.Embeddings;

public interface IEmbeddingService
{
    string ModelId { get; }

    int Dimension { get; }

    float[][] Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}
