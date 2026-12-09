namespace Heiwase.App.Blazor.Configuration;

public sealed class SeoSettings
{
    public SeoSettings(string? canonicalBaseUrl)
    {
        if (!Uri.TryCreate(canonicalBaseUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException("Seo:CanonicalBaseUrl must be an absolute HTTPS origin.");
        }

        CanonicalBaseUrl = uri;
    }

    public Uri CanonicalBaseUrl { get; }
}
