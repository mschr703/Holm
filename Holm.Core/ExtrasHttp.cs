using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace WinNotch;

/// <summary>Bounded text responses from the fixed weather and lyrics endpoints. No cookies or redirects.</summary>
internal static class ExtrasHttp
{
    internal const int MaxBytes = 512 * 1024;
    static readonly HttpClient Client = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            MaxResponseContentBufferSize = MaxBytes,
            Timeout = TimeSpan.FromSeconds(12),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HolmLocal/2.10 (+https://github.com/mschr703/Holm)");
        return client;
    }

    internal static async Task<string?> GetAsync(string url, CancellationToken token, bool missingOk = false)
    {
        token.ThrowIfCancellationRequested();
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);
        if (missingOk && response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    }
}
