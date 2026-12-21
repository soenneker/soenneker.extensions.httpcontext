using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using System;
using System.Diagnostics.Contracts;
using System.Net;
using Microsoft.Extensions.Primitives;

namespace Soenneker.Extensions.HttpContext;

/// <summary>
/// A collection of helpful HttpContext extension methods
/// </summary>
public static class HttpContextExtension
{
    private const string _cfConnectingIp = "CF-Connecting-IP";
    private const string _xForwardedFor = "X-Forwarded-For";

    /// <summary>
    /// Determines whether the request is coming from a local address.
    /// </summary>
    /// <param name="context">The HTTP context for the current request.</param>
    /// <returns>
    /// <c>true</c> if the request is local; otherwise, <c>false</c>. A request is considered local
    /// if the remote IP address is either not set, the same as the local IP address, or a loopback address.
    /// </returns>
    /// <remarks>
    /// This method checks the connection's remote IP address against the local IP address and loopback addresses
    /// to determine if the request originated from the same machine. It's particularly useful for scenarios
    /// where you want to apply logic only to requests made from the server itself or during development.
    /// </remarks>
    [Pure]
    public static bool IsLocalRequest(this Microsoft.AspNetCore.Http.HttpContext context)
    {
        IPAddress? remoteIp = context.Connection.RemoteIpAddress;
        IPAddress? localIp = context.Connection.LocalIpAddress;

        // If both RemoteIpAddress and LocalIpAddress are null, it's considered a local request
        // Otherwise, if RemoteIpAddress is null but LocalIpAddress is not, it's not a local request
        if (remoteIp is null)
            return localIp is null;

        // Check if the remote IP is the same as the local IP or is a loopback address
        return remoteIp.Equals(localIp) || IPAddress.IsLoopback(remoteIp);
    }

    /// <summary>
    /// Sets the response to indicate that the request is unauthorized.
    /// </summary>
    /// <param name="context">The HTTP context for the current request.</param> 
    /// <remarks>
    /// This method updates the response to indicate that the request requires authentication.
    /// It sets the WWW-Authenticate header to "Basic", prompting clients to provide credentials.
    /// The method ensures that it does not overwrite any existing WWW-Authenticate header.
    /// Use this method to challenge clients for authentication when accessing protected resources.
    /// Note: The Authorization header is typically used in requests rather than responses; thus,
    /// this method does not set the Authorization header in the response.
    /// </remarks>
    public static void SetUnauthorized(this Microsoft.AspNetCore.Http.HttpContext context)
    {
        IHeaderDictionary headers = context.Response.Headers;

        if (!headers.ContainsKey(HeaderNames.WWWAuthenticate))
            headers[HeaderNames.WWWAuthenticate] = "Basic";

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }

    /// <summary>
    /// Retrieves a client IP from Cloudflare or standard proxy headers, falling back to the connection address.
    /// </summary>
    /// <remarks>Forwarding headers must only be trusted when a trusted proxy replaces values supplied by clients.</remarks>
    /// <returns>The first valid configured header address, the remote connection address, or <c>null</c>.</returns>
    [Pure]
    public static string? GetRequestIp(this Microsoft.AspNetCore.Http.HttpContext context)
    {
        if (context is null)
            return null;

        IHeaderDictionary headers = context.Request.Headers;

        if (headers.TryGetValue(_cfConnectingIp, out StringValues cfIp))
        {
            string? parsed = GetFirstIp(cfIp, splitCommaSeparatedValues: false);

            if (parsed is not null)
                return parsed;
        }

        if (headers.TryGetValue(_xForwardedFor, out StringValues xff))
        {
            string? parsed = GetFirstIp(xff, splitCommaSeparatedValues: true);

            if (parsed is not null)
                return parsed;
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }

    private static string? GetFirstIp(StringValues values, bool splitCommaSeparatedValues)
    {
        foreach (string? value in values)
        {
            if (string.IsNullOrEmpty(value))
                continue;

            ReadOnlySpan<char> candidate = value.AsSpan();

            if (splitCommaSeparatedValues)
            {
                int commaIndex = candidate.IndexOf(',');

                if (commaIndex >= 0)
                    candidate = candidate[..commaIndex];
            }

            candidate = candidate.Trim();

            if (IsCanonicalIPv4(candidate))
                return candidate.Length == value.Length ? value : candidate.ToString();

            if (!candidate.IsEmpty && IPAddress.TryParse(candidate, out IPAddress? address))
            {
                if (candidate.Length == value.Length && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    return FormatIPv4(address, value);

                return address.ToString();
            }
        }

        return null;
    }

    // Only bypass IPAddress when the input is already in canonical dotted decimal form.
    private static bool IsCanonicalIPv4(ReadOnlySpan<char> value)
    {
        if (value.Length is < 7 or > 15)
            return false;

        int dots = 0;
        int octet = -1;
        foreach (char c in value)
        {
            if (c == '.')
            {
                if (octet < 0 || ++dots > 3)
                    return false;

                octet = -1;
                continue;
            }

            if (!char.IsAsciiDigit(c) || octet == 0)
                return false;

            octet = octet < 0 ? c - '0' : octet * 10 + (c - '0');
            if (octet > 255)
                return false;
        }

        return dots == 3 && octet >= 0;
    }

    private static string FormatIPv4(IPAddress address, string original)
    {
        Span<char> buffer = stackalloc char[15];
        address.TryFormat(buffer, out int written);
        ReadOnlySpan<char> formatted = buffer[..written];
        return formatted.SequenceEqual(original) ? original : formatted.ToString();
    }
}
