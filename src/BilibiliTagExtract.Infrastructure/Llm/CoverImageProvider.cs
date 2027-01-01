using System.Security.Cryptography;
using SkiaSharp;

namespace BilibiliTagExtract.Infrastructure.Llm;

public sealed class CoverImageProvider(HttpClient httpClient, int maxCoverBytes = 10 * 1024 * 1024) : ICoverImageProvider
{
    private const int MaxEdge = 512;

    public async Task<CoverImage?> GetAsync(string? coverUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(coverUrl) || !Uri.TryCreate(coverUrl.Trim(), UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 BilibiliTagExtractV2/0.3");
            request.Headers.Referrer = new Uri("https://www.bilibili.com/");
            using HttpResponseMessage response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            if (response.Content.Headers.ContentLength > maxCoverBytes)
            {
                return null;
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > maxCoverBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            using SKBitmap? decoded = SKBitmap.Decode(buffer.ToArray());
            if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0)
            {
                return null;
            }

            int scale = Math.Max(1, (int)Math.Ceiling(Math.Max(decoded.Width, decoded.Height) / (double)MaxEdge));
            int targetWidth = Math.Max(1, decoded.Width / scale);
            int targetHeight = Math.Max(1, decoded.Height / scale);
            using SKBitmap finalBitmap = scale == 1
                ? decoded.Copy()
                : decoded.Resize(
                    new SKImageInfo(targetWidth, targetHeight, decoded.ColorType, decoded.AlphaType),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None))
                  ?? decoded.Copy();
            using SKImage image = SKImage.FromBitmap(finalBitmap);
            using SKData data = image.Encode(SKEncodedImageFormat.Jpeg, 82);
            if (data is null || data.Size == 0)
            {
                return null;
            }

            byte[] jpeg = data.ToArray();
            string hash = Convert.ToHexString(SHA256.HashData(jpeg)).ToLowerInvariant();
            return new CoverImage(jpeg, hash, "data:image/jpeg;base64," + Convert.ToBase64String(jpeg));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
