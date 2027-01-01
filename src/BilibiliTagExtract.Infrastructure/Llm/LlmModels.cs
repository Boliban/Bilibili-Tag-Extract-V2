namespace BilibiliTagExtract.Infrastructure.Llm;

public sealed record LlmRunOptions(
    string BaseUrl,
    string Model,
    string ApiKey,
    int BatchSize,
    string ExtraPrompt);

public sealed record LlmUserPart(bool IsImage, string Text, string? ImageDataUrl)
{
    public static LlmUserPart TextPart(string text) => new(false, text, null);

    public static LlmUserPart ImagePart(string dataUrl) => new(true, string.Empty, dataUrl);
}

public sealed record LlmRequest(
    string BaseUrl,
    string Model,
    string ApiKey,
    string SystemPrompt,
    IReadOnlyList<LlmUserPart> UserParts);

public sealed record CoverImage(byte[] JpegBytes, string Sha256, string DataUrl);

public interface ILlmClient
{
    Task<string> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default);
}

public interface ICoverImageProvider
{
    Task<CoverImage?> GetAsync(string? coverUrl, CancellationToken cancellationToken = default);
}
