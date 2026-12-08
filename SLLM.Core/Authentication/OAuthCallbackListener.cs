using System.Net;
using System.Text;

namespace SLLM.Core.Authentication;

public sealed class OAuthCallbackListener : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Uri _redirectUri;

    public OAuthCallbackListener(string redirectUri)
    {
        _redirectUri = new Uri(redirectUri);

        if (_redirectUri.Scheme != "http" ||
            _redirectUri.Host != "127.0.0.1")
        {
            throw new ArgumentException(
                "A loopback HTTP redirect URI is required.");
        }

        _listener.Prefixes.Add(
            $"{_redirectUri.GetLeftPart(UriPartial.Authority)}/");
    }

    public void Start()
    {
        _listener.Start();
    }

    public async Task<Dictionary<string, string>> WaitForCallbackAsync(
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var context = await _listener
                .GetContextAsync()
                .WaitAsync(cancellationToken);

            if (context.Request.HttpMethod != "GET" ||
                context.Request.Url?.AbsolutePath !=
                    _redirectUri.AbsolutePath)
            {
                context.Response.StatusCode = 404;
                context.Response.Close();

                continue;
            }

            var parameters = new Dictionary<string, string>();

            foreach (string? key in context.Request.QueryString.AllKeys)
            {
                if (key == null)
                    continue;

                var values = context.Request.QueryString.GetValues(key);

                if (values?.Length != 1)
                {
                    context.Response.StatusCode = 400;
                    context.Response.Close();

                    throw new InvalidOperationException(
                        "Invalid OAuth callback parameters.");
                }

                parameters.Add(key, values[0]);
            }

            byte[] body = Encoding.UTF8.GetBytes(
                "Callback received. Return to SLLM.");

            context.Response.ContentType =
                "text/plain; charset=utf-8";

            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.ContentLength64 = body.Length;

            try
            {
                await context.Response.OutputStream.WriteAsync(
                    body, cancellationToken);
            }
            finally
            {
                context.Response.Close();
            }

            return parameters;
        }
    }

    public void Dispose()
    {
        _listener.Close();
    }
}