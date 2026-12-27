using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BlazorApp.Api.Utils;
using Xunit;

namespace Api.Tests;

public class LinkPreviewServiceTests
{
    [Fact]
    public async Task ExtractsMetadataAndResolvesRelativeUrlsAfterRedirect()
    {
        var service = CreateService(request => request.RequestUri.AbsolutePath == "/start"
            ? Redirect("/routes/42")
            : Html("""
                <html><head>
                <title>Fallback</title>
                <meta property="og:title" content="Tour &amp; More">
                <meta property="og:description" content="A &quot;great&quot; ride">
                <meta property="og:image" content="../image.jpg">
                <link rel="alternate canonical" href="/canonical">
                </head></html>
                """));

        var preview = await service.GetLinkDataAsync(new Uri("https://example.com/start"));

        Assert.True(preview.Success);
        Assert.Equal("Tour & More", preview.Title);
        Assert.Equal("A \"great\" ride", preview.Description);
        Assert.Equal("https://example.com/routes/42", preview.Url.ToString());
        Assert.Equal("https://example.com/image.jpg", preview.ImageUrl.ToString());
        Assert.Equal("https://example.com/canonical", preview.CanoncialUrl.ToString());
    }

    [Fact]
    public async Task UsesFallbackMetadataAndBaseUrl()
    {
        var service = CreateService(_ => Html("""
            <html><head><base href="https://images.example.com/assets/">
            <title>  Page title  </title>
            <meta name="description" content="Description">
            <meta name="twitter:image" content="photo.jpg">
            </head></html>
            """));

        var preview = await service.GetLinkDataAsync(new Uri("https://example.com/page"));

        Assert.Equal("Page title", preview.Title);
        Assert.Equal("Description", preview.Description);
        Assert.Equal("https://images.example.com/assets/photo.jpg", preview.ImageUrl.ToString());
    }

    [Fact]
    public async Task HonorsHttpCharset()
    {
        var service = CreateService(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<title>Radtour für alle</title>", System.Text.Encoding.Latin1, "text/html")
        });

        var preview = await service.GetLinkDataAsync(new Uri("https://example.com/"));

        Assert.Equal("Radtour für alle", preview.Title);
    }

    [Theory]
    [InlineData("https://www.komoot.de/tour/123", "https://www.komoot.de/tour/123/embed?image=1&hm=true&width=800&height=700")]
    [InlineData("https://www.komoot.de/tour/123?share_token=abc", "https://www.komoot.de/image.jpg")]
    [InlineData("https://www.komoot.de/tour/", "https://www.komoot.de/image.jpg")]
    [InlineData("https://notkomoot.de/tour/123", "https://notkomoot.de/image.jpg")]
    public async Task PreservesKomootPreviewRules(string url, string expectedImage)
    {
        var service = CreateService(_ => Html("<meta property='og:image' content='/image.jpg'>"));

        var preview = await service.GetLinkDataAsync(new Uri(url));

        Assert.Equal(expectedImage, preview.ImageUrl.ToString());
    }

    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://169.254.169.254/")]
    [InlineData("http://168.63.129.16/")]
    [InlineData("http://[::ffff:168.63.129.16]/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:password@example.com/")]
    public async Task RejectsUnsafeUrls(string url)
    {
        var service = CreateService(_ => throw new InvalidOperationException("Request should not be sent."));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetLinkDataAsync(new Uri(url)));
    }

    [Fact]
    public async Task RejectsRedirectToPrivateAddress()
    {
        var service = CreateService(_ => Redirect("http://10.0.0.1/"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetLinkDataAsync(new Uri("https://example.com/")));
    }

    [Fact]
    public async Task BlocksHostnamesResolvingToPrivateAddresses()
    {
        using var client = LinkPreviewService.CreateHttpClient();
        var service = new LinkPreviewService(client);

        await Assert.ThrowsAsync<HttpRequestException>(() => service.GetLinkDataAsync(new Uri("http://localhost/")));
    }

    [Fact]
    public async Task LimitsRedirectsAndResponseSize()
    {
        var redirects = CreateService(_ => Redirect("/again"));
        await Assert.ThrowsAsync<HttpRequestException>(() => redirects.GetLinkDataAsync(new Uri("https://example.com/")));

        var oversized = CreateService(_ => Html(new string('x', 1024 * 1024 + 1)));
        await Assert.ThrowsAsync<System.IO.InvalidDataException>(() => oversized.GetLinkDataAsync(new Uri("https://example.com/")));
    }

    [Fact]
    public async Task RejectsNonHtmlResponses()
    {
        var service = CreateService(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("not html", System.Text.Encoding.UTF8, "application/json")
        });
        await Assert.ThrowsAsync<System.IO.InvalidDataException>(() => service.GetLinkDataAsync(new Uri("https://example.com/")));
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("100.64.0.1", false)]
    [InlineData("168.63.129.16", false)]
    [InlineData("168.63.129.15", true)]
    [InlineData("::ffff:168.63.129.16", false)]
    [InlineData("172.31.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("fc00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2002:0a00:0001::1", false)]
    public void AllowsOnlyPublicAddresses(string address, bool expected) =>
        Assert.Equal(expected, LinkPreviewService.IsPublicAddress(IPAddress.Parse(address)));

    [Fact]
    public async Task TimesOutAnAddressAndTriesTheNext()
    {
        var addresses = new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("1.1.1.1") };
        var attempts = new List<IPAddress>();
        await using var stream = await LinkPreviewService.ConnectPublicAddressesAsync(
            addresses, 443, TimeSpan.FromMilliseconds(50),
            async (address, _, cancellationToken) =>
            {
                attempts.Add(address);
                if (address.Equals(addresses[0]))
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new MemoryStream();
            }, CancellationToken.None);

        Assert.Equal(addresses, attempts);
    }

    [Fact]
    public async Task ConnectionFallbackRespectsOverallCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var attempts = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await LinkPreviewService.ConnectPublicAddressesAsync(
                new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("1.1.1.1") },
                443, TimeSpan.FromSeconds(1),
                async (_, _, token) =>
                {
                    attempts++;
                    cancellation.Cancel();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return new MemoryStream();
                }, cancellation.Token));
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task ReportsFailureAfterEveryAddressTimesOut()
    {
        var exception = await Assert.ThrowsAsync<HttpRequestException>(async () =>
            await LinkPreviewService.ConnectPublicAddressesAsync(
                new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("1.1.1.1") },
                443, TimeSpan.FromMilliseconds(20),
                async (_, _, token) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return new MemoryStream();
                }, CancellationToken.None));

        Assert.IsType<TimeoutException>(exception.InnerException);
    }

    [Fact]
    public async Task RejectsMixedPublicAndInternalDnsResultsBeforeConnecting()
    {
        var connected = false;
        await Assert.ThrowsAsync<HttpRequestException>(async () =>
            await LinkPreviewService.ConnectPublicAddressesAsync(
                new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("168.63.129.16") },
                443, TimeSpan.FromSeconds(1),
                (_, _, _) =>
                {
                    connected = true;
                    return ValueTask.FromResult<Stream>(new MemoryStream());
                }, CancellationToken.None));
        Assert.False(connected);
    }

    [Fact]
    public async Task DoesNotSendCookiesFromPreviousPreviews()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            var receivedHeaders = new List<string>();
            var server = Task.Run(async () =>
            {
                for (var i = 0; i < 2; i++)
                {
                    using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                    await using var stream = connection.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                    string line;
                    while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(timeout.Token)))
                        receivedHeaders.Add(line);
                    var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nSet-Cookie: session=private; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(response, timeout.Token);
                }
            });

            using var handler = LinkPreviewService.CreateHttpHandler();
            handler.ConnectCallback = async (_, token) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(endpoint, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
            using var client = new HttpClient(handler);
            using var first = await client.GetAsync("http://preview.example/", timeout.Token);
            using var second = await client.GetAsync("http://preview.example/", timeout.Token);
            await server;

            Assert.DoesNotContain(receivedHeaders, header => header.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            listener.Stop();
        }
    }

    private static LinkPreviewService CreateService(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHandler(respond)));

    private static HttpResponseMessage Html(string html) =>
        new(HttpStatusCode.OK) { Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html") };

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        return response;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
