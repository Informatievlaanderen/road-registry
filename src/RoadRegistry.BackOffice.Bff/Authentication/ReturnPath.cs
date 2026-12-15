namespace RoadRegistry.BackOffice.Bff.Authentication;

using System;

/// <summary>
/// Where the portal wants the user back after logging in. It comes from the query string, so from anyone who can make
/// a link: only a path inside the portal is accepted, never something a browser could read as another site.
/// </summary>
public static class ReturnPath
{
    public static bool IsSafe(string? path)
    {
        if (string.IsNullOrEmpty(path) || path[0] != '/')
        {
            return false;
        }

        // "//host" and "/\host" are both read by browsers as the start of another site.
        if (path.Length > 1 && (path[1] == '/' || path[1] == '\\'))
        {
            return false;
        }

        foreach (var character in path)
        {
            // A backslash is treated as a slash by browsers, and control characters (tab, newline) are dropped by
            // them before the address is read - either can turn a harmless looking path into "//host".
            if (character == '\\' || char.IsControl(character))
            {
                return false;
            }
        }

        return true;
    }

    public static string OrDefault(string? path, string defaultPath)
    {
        return IsSafe(path) ? path! : defaultPath;
    }

    public static string Combine(string portalBaseUrl, string path)
    {
        return portalBaseUrl.TrimEnd('/') + path;
    }
}
