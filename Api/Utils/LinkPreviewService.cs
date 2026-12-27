using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Html.Parser;
using AngleSharp.Text;
using BlazorApp.Shared;
using Microsoft.AspNetCore.WebUtilities;

namespace BlazorApp.Api.Utils
{
    public sealed class LinkPreviewService
    {
        private const int MaxBytes = 1024 * 1024;
        private const int MaxRedirects = 5;
        private static readonly TimeSpan ConnectionAttemptTimeout = TimeSpan.FromSeconds(2);
        private readonly HttpClient _client;

        static LinkPreviewService() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        public LinkPreviewService(HttpClient client) => _client = client;

        public static HttpClient CreateHttpClient()
        {
            var client = new HttpClient(CreateHttpHandler());
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MeetUpRoutes-LinkPreview/1.0");
            return client;
        }

        internal static SocketsHttpHandler CreateHttpHandler() =>
            new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.All,
                ConnectCallback = ConnectPublicAddressAsync
            };

        public async Task<LinkPreview> GetLinkDataAsync(Uri url, CancellationToken cancellationToken = default)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var current = url;

            for (var redirects = 0; ; redirects++)
            {
                ValidateUrl(current);
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect
                    or HttpStatusCode.RedirectMethod or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    if (redirects >= MaxRedirects || response.Headers.Location == null)
                        throw new HttpRequestException("The link has too many redirects or an invalid redirect.");
                    current = new Uri(current, response.Headers.Location);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType != null && !mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase)
                    && !mediaType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The link does not point to an HTML page.");
                if (response.Content.Headers.ContentLength > MaxBytes)
                    throw new InvalidDataException("The HTML page is too large.");

                using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
                using var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int count;
                while ((count = await input.ReadAsync(chunk, timeout.Token)) > 0)
                {
                    if (buffer.Length + count > MaxBytes)
                        throw new InvalidDataException("The HTML page is too large.");
                    buffer.Write(chunk, 0, count);
                }
                buffer.Position = 0;
                var charset = response.Content.Headers.ContentType?.CharSet?.Trim('"');
                var encoding = string.IsNullOrEmpty(charset) ? null : TextEncoding.Resolve(charset);
                var document = await new HtmlParser().ParseDocumentAsync(buffer, HtmlStreamSourceMode.Buffered, encoding, timeout.Token);

                string Meta(string name) => document.QuerySelectorAll("meta")
                    .Where(element => string.Equals(element.GetAttribute("property"), name, StringComparison.OrdinalIgnoreCase)
                                   || string.Equals(element.GetAttribute("name"), name, StringComparison.OrdinalIgnoreCase))
                    .Select(element => element.GetAttribute("content")?.Trim())
                    .FirstOrDefault(value => !string.IsNullOrEmpty(value));
                var baseUrl = ResolveUrl(current, document.QuerySelector("base[href]")?.GetAttribute("href")) ?? current;
                var canonical = document.QuerySelectorAll("link[rel][href]")
                    .FirstOrDefault(element => element.GetAttribute("rel").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Contains("canonical", StringComparer.OrdinalIgnoreCase))?.GetAttribute("href");
                var image = Meta("og:image:secure_url") ?? Meta("og:image") ?? Meta("twitter:image");

                return new LinkPreview
                {
                    Url = current,
                    CanoncialUrl = ResolveUrl(baseUrl, canonical ?? Meta("og:url")),
                    Title = Meta("og:title") ?? Meta("twitter:title") ?? document.Title?.Trim(),
                    Description = Meta("og:description") ?? Meta("twitter:description") ?? Meta("description"),
                    ImageUrl = GetKomootImage(url) ?? ResolveUrl(baseUrl, image),
                    Success = true
                };
            }
        }

        private static Uri ResolveUrl(Uri baseUrl, string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(baseUrl, value.Trim(), out var result)
                || (result.Scheme != Uri.UriSchemeHttp && result.Scheme != Uri.UriSchemeHttps))
                return null;
            return result;
        }

        private static Uri GetKomootImage(Uri url)
        {
            var host = url.IdnHost;
            if (!(host.Equals("komoot.de", StringComparison.OrdinalIgnoreCase)
                  || host.EndsWith(".komoot.de", StringComparison.OrdinalIgnoreCase)
                  || host.Equals("komoot.com", StringComparison.OrdinalIgnoreCase)
                  || host.EndsWith(".komoot.com", StringComparison.OrdinalIgnoreCase))
                || QueryHelpers.ParseQuery(url.Query).ContainsKey("share_token"))
                return null;

            var segments = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i + 1 < segments.Length; i++)
                if (segments[i].Equals("tour", StringComparison.OrdinalIgnoreCase))
                    return new Uri($"https://www.komoot.de/tour/{Uri.EscapeDataString(Uri.UnescapeDataString(segments[i + 1]))}/embed?image=1&hm=true&width=800&height=700");
            return null;
        }

        private static void ValidateUrl(Uri url)
        {
            if (url == null || !url.IsAbsoluteUri
                || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
                || !string.IsNullOrEmpty(url.UserInfo))
                throw new ArgumentException("Only absolute HTTP or HTTPS URLs without credentials are allowed.");
            if (IPAddress.TryParse(url.Host, out var address) && !IsPublicAddress(address))
                throw new ArgumentException("The link must point to a public address.");
        }

        internal static bool IsPublicAddress(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            var bytes = address.GetAddressBytes();
            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                return bytes[0] != 0 && bytes[0] != 10 && bytes[0] != 127 && bytes[0] < 224
                    && !(bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
                    && !(bytes[0] == 169 && bytes[1] == 254)
                    && !(bytes[0] == 168 && bytes[1] == 63 && bytes[2] == 129 && bytes[3] == 16)
                    && !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                    && !(bytes[0] == 192 && bytes[1] == 168)
                    && !(bytes[0] == 192 && bytes[1] == 0 && (bytes[2] == 0 || bytes[2] == 2))
                    && !(bytes[0] == 192 && bytes[1] == 88 && bytes[2] == 99)
                    && !(bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19))
                    && !(bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100)
                    && !(bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
            }
            return address.AddressFamily == AddressFamily.InterNetworkV6
                && (bytes[0] & 0xe0) == 0x20
                && !(bytes[0] == 0x20 && bytes[1] == 0x02)
                && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] < 0x02)
                && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8);
        }

        private static async ValueTask<Stream> ConnectPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            return await ConnectPublicAddressesAsync(addresses, context.DnsEndPoint.Port,
                ConnectionAttemptTimeout, ConnectSocketAsync, cancellationToken);
        }

        internal static async ValueTask<Stream> ConnectPublicAddressesAsync(
            IPAddress[] addresses, int port, TimeSpan attemptTimeout,
            Func<IPAddress, int, CancellationToken, ValueTask<Stream>> connect, CancellationToken cancellationToken)
        {
            if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address)))
                throw new HttpRequestException("The link must resolve only to public addresses.");

            Exception lastError = null;
            foreach (var address in addresses)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attempt.CancelAfter(attemptTimeout);
                try
                {
                    return await connect(address, port, attempt.Token);
                }
                catch (SocketException ex)
                {
                    lastError = ex;
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    lastError = new TimeoutException("Connection attempt timed out.", ex);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            throw new HttpRequestException("Unable to connect to the link.", lastError);
        }

        private static async ValueTask<Stream> ConnectSocketAsync(IPAddress address, int port, CancellationToken cancellationToken)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    }
}
