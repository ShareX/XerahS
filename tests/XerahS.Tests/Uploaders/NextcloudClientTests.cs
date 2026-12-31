#region License Information (GPL v3)

/*
    XerahS - The Avalonia UI implementation of ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation; either version 2 of the License, or
    (at your option) any later version.
*/

#endregion License Information (GPL v3)

using NUnit.Framework;
using ShareX.Nextcloud.Plugin;

namespace XerahS.Tests.Uploaders;

[TestFixture]
public sealed class NextcloudClientTests
{
    [TestCase("cloud.example.com", "https://cloud.example.com")]
    [TestCase("https://cloud.example.com/", "https://cloud.example.com")]
    [TestCase("https://cloud.example.com/nextcloud/", "https://cloud.example.com/nextcloud")]
    [TestCase("https://cloud.example.com/nextcloud/?preview=true#files", "https://cloud.example.com/nextcloud")]
    [TestCase("cloud.example.com/nextcloud/?preview=true#files", "https://cloud.example.com/nextcloud")]
    public void NormalizeServerUrl_RemovesTrailingSlashQueryAndFragment(string input, string expected)
    {
        string actual = NextcloudClient.NormalizeServerUrl(input);

        Assert.That(actual, Is.EqualTo(expected));
    }

    [Test]
    public void CombineRelativePath_RemovesTraversalSegments()
    {
        string actual = NextcloudClient.CombineRelativePath("ShareX/../Screenshots", "./capture.png");

        Assert.That(actual, Is.EqualTo("ShareX/Screenshots/capture.png"));
    }

    [TestCase(200)]
    [TestCase(201)]
    [TestCase(299)]
    public void ParsePublicShareResponse_AcceptsOcsV2SuccessCodes(int statusCode)
    {
        string body = $$"""
            {
              "ocs": {
                "meta": { "status": "ok", "statuscode": {{statusCode}}, "message": "OK" },
                "data": { "url": "https://cloud.example.com/s/abc123", "token": "abc123" }
              }
            }
            """;

        NextcloudShareInfo? share = NextcloudClient.ParsePublicShareResponse(body);

        Assert.That(share, Is.Not.Null);
        Assert.That(share!.Url, Is.EqualTo("https://cloud.example.com/s/abc123"));
        Assert.That(share.Token, Is.EqualTo("abc123"));
    }

    [TestCase("""{"ocs":{"meta":{"status":"ok"},"data":{"url":"https://cloud.example.com/s/abc123"}}}""")]
    [TestCase("""{"ocs":{"meta":{"status":"ok","statuscode":null},"data":{"url":"https://cloud.example.com/s/abc123"}}}""")]
    [TestCase("""{"ocs":{"data":{"url":"https://cloud.example.com/s/abc123"}}}""")]
    [TestCase("{}")]
    [TestCase("")]
    public void ParsePublicShareResponse_RejectsMissingStatusCode(string body)
    {
        Assert.That(
            () => NextcloudClient.ParsePublicShareResponse(body),
            Throws.InvalidOperationException.With.Message.EqualTo("Unknown Nextcloud share creation error."));
    }

    [TestCase(100)]
    [TestCase(199)]
    [TestCase(300)]
    [TestCase(403)]
    [TestCase(997)]
    public void ParsePublicShareResponse_RejectsOtherCodesWithServerMessage(int statusCode)
    {
        string body = $$"""
            {
              "ocs": {
                "meta": { "status": "failure", "statuscode": {{statusCode}}, "message": "Public upload is disabled" },
                "data": { "url": "https://cloud.example.com/s/abc123" }
              }
            }
            """;

        Assert.That(
            () => NextcloudClient.ParsePublicShareResponse(body),
            Throws.InvalidOperationException.With.Message.EqualTo("Public upload is disabled"));
    }

    [Test]
    public void ParsePublicShareResponse_ReturnsNullWhenSuccessHasNoUrl()
    {
        const string body = """{"ocs":{"meta":{"status":"ok","statuscode":200,"message":"OK"},"data":{"token":"abc123"}}}""";

        Assert.That(NextcloudClient.ParsePublicShareResponse(body), Is.Null);
    }
}
