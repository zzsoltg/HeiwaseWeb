namespace Heiwase.App.Shared.Models;

public static class PublicMediaUrl
{
    public static bool IsAllowedForMetadata(string? value)
    {
        return IsAllowed(value)
            && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }

    public static bool IsAllowed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.IdnHost, "heiwasemedia.blob.core.windows.net", StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        return path.StartsWith("/public-media/", StringComparison.Ordinal)
            && !path.Contains('\\')
            && !path.Split('/').Any(segment => segment is "." or "..");
    }
}
