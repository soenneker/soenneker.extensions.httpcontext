using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using System.Net;
using Soenneker.Tests.Unit;
using System.Threading;

namespace Soenneker.Extensions.HttpContext.Tests;

public class HttpContextExtensionTests : UnitTest
{
    [Test]
    public async System.Threading.Tasks.ValueTask SetUnauthorized_does_not_add_an_authorization_response_header(CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext();

        context.SetUnauthorized();

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(context.Response.Headers[HeaderNames.WWWAuthenticate].ToString()).IsEqualTo("Basic");
        await Assert.That(context.Response.Headers.ContainsKey(HeaderNames.Authorization)).IsFalse();
    }

    [Test]
    public async System.Threading.Tasks.ValueTask GetRequestIp_ignores_malformed_forwarding_headers(CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Headers["CF-Connecting-IP"] = "not-an-ip";
        context.Request.Headers["X-Forwarded-For"] = "also-not-an-ip";

        await Assert.That(context.GetRequestIp()).IsEqualTo(IPAddress.Loopback.ToString());
    }

    [Test]
    public async System.Threading.Tasks.ValueTask GetRequestIp_returns_the_first_forwarded_address(CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.10, 10.0.0.4";

        await Assert.That(context.GetRequestIp()).IsEqualTo("203.0.113.10");
    }

    [Test]
    public void Request_ip_normalizes_short_forms_and_trims_forwarded_addresses()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["CF-Connecting-IP"] = "127.1";
        if (context.GetRequestIp() != "127.0.0.1")
            throw new System.InvalidOperationException();

        context.Request.Headers.Remove("CF-Connecting-IP");
        context.Request.Headers["X-Forwarded-For"] = " 192.0.2.1 , 192.0.2.2";
        if (context.GetRequestIp() != "192.0.2.1")
            throw new System.InvalidOperationException();
    }

    [Test]
    public async System.Threading.Tasks.Task Forwarded_addresses_match_runtime_normalization()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        foreach (string input in new[] { "0.0.0.0", "255.255.255.255", "256.1.1.1", "000.0.0.0", "010.0.0.1",
                                         "0x7f.0.0.1", "1.2..4", "127.1", "127.0.0.1.", "2001:db8::1" })
        {
            context.Request.Headers["X-Forwarded-For"] = " " + input + ", 192.0.2.1";
            string expected = IPAddress.TryParse(input, out var ip) ? ip.ToString() : "127.0.0.1";
            await Assert.That(context.GetRequestIp()).IsEqualTo(expected);
        }
    }
}
