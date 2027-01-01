using BilibiliTagExtract.Core.Embeddings;

namespace BilibiliTagExtract.Tests;

public sealed class EmbeddingMapProjectorTests
{
    [Fact]
    public void Projects_separated_clusters_into_distinct_coordinates()
    {
        var vectors = new List<float[]>
        {
            new float[] { 10f, 0f, 0f },
            new float[] { 11f, 0.1f, 0f },
            new float[] { -10f, 0f, 0f },
            new float[] { -11f, -0.1f, 0f },
            new float[] { 0f, 10f, 0f },
            new float[] { 0.1f, 11f, 0f },
            new float[] { 0f, -10f, 0f },
            new float[] { -0.1f, -11f, 0f },
        };

        IReadOnlyList<EmbeddingMapCoordinate> coordinates =
            EmbeddingMapProjector.Project(vectors, TestContext.Current.CancellationToken);

        Assert.Equal(vectors.Count, coordinates.Count);
        Assert.All(coordinates, coordinate =>
        {
            Assert.InRange(coordinate.X, 0, 1);
            Assert.InRange(coordinate.Y, 0, 1);
        });
        Assert.True(Math.Abs(coordinates[0].X - coordinates[2].X) > 0.7, "first and second clusters should separate on X");
        Assert.True(Math.Abs(coordinates[4].Y - coordinates[6].Y) > 0.7, "third and fourth clusters should separate on Y");
        Assert.Equal(Enumerable.Range(0, vectors.Count), coordinates.Select(coordinate => coordinate.Index));
    }

    [Fact]
    public void Empty_single_and_constant_inputs_are_safe()
    {
        Assert.Empty(EmbeddingMapProjector.Project([], TestContext.Current.CancellationToken));

        EmbeddingMapCoordinate single = Assert.Single(
            EmbeddingMapProjector.Project([[1f, 2f]], TestContext.Current.CancellationToken));
        Assert.Equal(0.5, single.X);
        Assert.Equal(0.5, single.Y);

        IReadOnlyList<EmbeddingMapCoordinate> flat =
            EmbeddingMapProjector.Project([[1f, 1f], [1f, 1f], [1f, 1f]], TestContext.Current.CancellationToken);
        Assert.All(flat, coordinate => Assert.Equal((0.5, 0.5), (coordinate.X, coordinate.Y)));
    }

    [Fact]
    public void Rejects_vectors_with_inconsistent_dimensions()
    {
        Assert.Throws<ArgumentException>(
            () => EmbeddingMapProjector.Project([[1f, 2f], [1f]], TestContext.Current.CancellationToken));
    }
}
