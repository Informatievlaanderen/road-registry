namespace RoadRegistry.BackOffice.Bff.Configuration;

using System;
using System.Collections.Generic;
using Microsoft.Extensions.Options;

// A missing setting must stop the BFF at startup with a message that names it, not surface later as a login that
// fails for a reason nobody can see.
internal sealed class PortalOptionsValidator : IValidateOptions<PortalOptions>
{
    public ValidateOptionsResult Validate(string? name, PortalOptions options)
    {
        var errors = new List<string>();
        Require.AbsoluteUrl(errors, options.BaseUrl, "Portal:BaseUrl");
        Require.RelativePath(errors, options.DefaultReturnPath, "Portal:DefaultReturnPath");
        Require.RelativePath(errors, options.LoginFailedPath, "Portal:LoginFailedPath");
        return Require.Result(errors);
    }
}

internal sealed class BffOptionsValidator : IValidateOptions<BffOptions>
{
    public ValidateOptionsResult Validate(string? name, BffOptions options)
    {
        var errors = new List<string>();
        if (!string.IsNullOrWhiteSpace(options.PublicBaseUrl))
        {
            Require.AbsoluteUrl(errors, options.PublicBaseUrl, "Bff:PublicBaseUrl");
        }

        return Require.Result(errors);
    }
}

internal sealed class IdentityProviderOptionsValidator : IValidateOptions<IdentityProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityProviderOptions options)
    {
        var errors = new List<string>();
        Require.AbsoluteUrl(errors, options.Authority, "IdentityProvider:Authority");
        Require.Value(errors, options.ClientId, "IdentityProvider:ClientId");
        Require.Value(errors, options.ClientSecret, "IdentityProvider:ClientSecret");
        if (Array.IndexOf(options.Scopes, "openid") < 0)
        {
            errors.Add("IdentityProvider:Scopes must contain 'openid'.");
        }

        return Require.Result(errors);
    }
}

internal sealed class SessionOptionsValidator : IValidateOptions<BffSessionOptions>
{
    public ValidateOptionsResult Validate(string? name, BffSessionOptions options)
    {
        var errors = new List<string>();
        Require.Value(errors, options.CookieName, "Session:CookieName");
        if (options.LifetimeInMinutes <= 0)
        {
            errors.Add("Session:LifetimeInMinutes must be greater than 0.");
        }

        if (options.Store == SessionStoreType.DynamoDb)
        {
            Require.Value(errors, options.DynamoDb.TableName, "Session:DynamoDb:TableName");
        }

        return Require.Result(errors);
    }
}

internal sealed class ApiTokenOptionsValidator : IValidateOptions<ApiTokenOptions>
{
    public ValidateOptionsResult Validate(string? name, ApiTokenOptions options)
    {
        var errors = new List<string>();
        switch (options.Mode)
        {
            case ApiTokenMode.RoadRegistryJwt:
                Require.Value(errors, options.RoadRegistryJwt.SharedSigningKey, "ApiToken:RoadRegistryJwt:SharedSigningKey");
                // HMAC-SHA256 takes a key of at least 256 bits. Said here at startup instead of at the first call of a user.
                if (System.Text.Encoding.UTF8.GetByteCount(options.RoadRegistryJwt.SharedSigningKey ?? string.Empty) is > 0 and < 32)
                {
                    errors.Add("ApiToken:RoadRegistryJwt:SharedSigningKey must be at least 32 bytes long.");
                }
                Require.Value(errors, options.RoadRegistryJwt.Issuer, "ApiToken:RoadRegistryJwt:Issuer");
                Require.Value(errors, options.RoadRegistryJwt.Audience, "ApiToken:RoadRegistryJwt:Audience");
                if (options.RoadRegistryJwt.ExpiresInMinutes <= 0)
                {
                    errors.Add("ApiToken:RoadRegistryJwt:ExpiresInMinutes must be greater than 0.");
                }

                break;
            case ApiTokenMode.TokenExchange:
                var hasAudience = !string.IsNullOrWhiteSpace(options.TokenExchange.Audience);
                var hasResource = !string.IsNullOrWhiteSpace(options.TokenExchange.Resource);
                if (hasAudience == hasResource)
                {
                    errors.Add("Exactly one of ApiToken:TokenExchange:Audience and ApiToken:TokenExchange:Resource must be set.");
                }

                break;
            default:
                errors.Add($"ApiToken:Mode '{options.Mode}' is not supported.");
                break;
        }

        return Require.Result(errors);
    }
}

internal sealed class PublicApiOptionsValidator : IValidateOptions<PublicApiOptions>
{
    public ValidateOptionsResult Validate(string? name, PublicApiOptions options)
    {
        var errors = new List<string>();
        Require.AbsoluteUrl(errors, options.BaseUrl, "PublicApi:BaseUrl");
        if (options.AllowedPathPrefixes.Length == 0)
        {
            errors.Add("PublicApi:AllowedPathPrefixes must contain at least one path.");
        }

        foreach (var prefix in options.AllowedPathPrefixes)
        {
            if (string.IsNullOrWhiteSpace(prefix) || !prefix.StartsWith('/') || prefix.Length < 2 || prefix.EndsWith('/'))
            {
                errors.Add($"PublicApi:AllowedPathPrefixes '{prefix}' must start with '/', name at least one segment and not end with '/'.");
            }
        }

        if (options.MaxRequestBodySizeInBytes <= 0)
        {
            errors.Add("PublicApi:MaxRequestBodySizeInBytes must be greater than 0.");
        }

        return Require.Result(errors);
    }
}

internal static class Require
{
    public static void Value(List<string> errors, string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{key} is required.");
        }
    }

    public static void AbsoluteUrl(List<string> errors, string? value, string key)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            errors.Add($"{key} must be an absolute http(s) url.");
        }
    }

    public static void RelativePath(List<string> errors, string? value, string key)
    {
        if (!Authentication.ReturnPath.IsSafe(value))
        {
            errors.Add($"{key} must be a path that starts with a single '/'.");
        }
    }

    public static ValidateOptionsResult Result(List<string> errors)
    {
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
