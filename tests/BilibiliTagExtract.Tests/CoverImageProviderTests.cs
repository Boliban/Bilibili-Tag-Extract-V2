using System.Net;
using BilibiliTagExtract.Infrastructure.Llm;
using SkiaSharp;

namespace BilibiliTagExtract.Tests;

public sealed class CoverImageProviderTests
{
    [Fact]
    public async Task Converts_cover_to_bounded_jpeg_data_url()
    {
        using var bitmap = new SKBitmap(1024, 512);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(25, 120, 180));
        }

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var httpClient = new HttpClient(new StubHandler(data.ToArray()));
        var provider = new CoverImageProvider(httpClient);

        CoverImage? cover = await provider.GetAsync("http://example.test/cover.png", TestContext.Current.CancellationToken);

        Assert.NotNull(cover);
        Assert.Equal(0xFF, cover.JpegBytes[0]);
        Assert.Equal(0xD8, cover.JpegBytes[1]);
        Assert.StartsWith("data:image/jpeg;base64,", cover.DataUrl);
        Assert.Equal(64, cover.Sha256.Length);
        using SKBitmap processed = SKBitmap.Decode(cover.JpegBytes);
        Assert.NotNull(processed);
        Assert.Equal(512, processed.Width);
        Assert.Equal(256, processed.Height);
    }

    private sealed class StubHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body),
            });
    }
}
