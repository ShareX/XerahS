#region License Information (GPL v3)

/*
    XerahS - The Avalonia UI implementation of ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using XerahS.Uploaders;
using XerahS.Uploaders.CustomUploader;
using XerahS.Uploaders.PluginSystem;

namespace XerahS.Tests.Uploaders;

[TestFixture]
public sealed class CustomUploaderExecutorTests
{
    private const string Text = "ol\u00e1 \"XerahS\"\nline 2";
    private const string FileName = "note.txt";

    [Test]
    public async Task UploadAsync_TextWithFormDataAndNoFileFormName_SendsOnlyTheArguments()
    {
        // Shaped like pastefy.ga.sxcu in ShareX/CustomUploaders.
        using var server = CapturingServer.Start("{\"id\":\"abc123\"}");
        CustomUploaderItem item = NewUploader(server.Prefix + "create:paste", CustomUploaderBody.MultipartFormData);
        item.Arguments = new Dictionary<string, string> { ["content"] = "{input}", ["title"] = "{filename}" };
        item.URL = server.Prefix + "{json:id}";

        UploadOutcome outcome = await UploadAsync(item, UploaderCategory.Text);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Error);
            Assert.That(outcome.Url, Is.EqualTo(server.Prefix + "abc123"));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        });
        CapturedRequest request = server.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.ContentType, Does.StartWith("multipart/form-data"));
            Assert.That(request.Body, Does.Contain(FormField("content", Text)));
            Assert.That(request.Body, Does.Contain(FormField("title", FileName)));
            Assert.That(request.Body, Does.Not.Contain("filename="));
        });
    }

    [Test]
    public async Task UploadAsync_TextWithFileFormName_SendsTheTextAsAFile()
    {
        using var server = CapturingServer.Start("ok");
        CustomUploaderItem item = NewUploader(server.Prefix + "upload", CustomUploaderBody.MultipartFormData);
        item.FileFormName = "file";
        item.Arguments = new Dictionary<string, string> { ["Form1"] = "Value1" };

        UploadOutcome outcome = await UploadAsync(item, UploaderCategory.Text);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Error);
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        });
        CapturedRequest request = server.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.Body, Does.Contain(FormField("Form1", "Value1")));
            Assert.That(request.Body, Does.Contain(
                $"Content-Disposition: form-data; name=\"file\"; filename=\"{FileName}\"\r\nContent-Type: text/plain\r\n\r\n{Text}\r\n"));
        });
    }

    [TestCase(UploaderCategory.Image, CustomUploaderDestinationType.ImageUploader, "shot.png")]
    [TestCase(UploaderCategory.File, CustomUploaderDestinationType.FileUploader, "archive.zip")]
    [TestCase(UploaderCategory.Text, CustomUploaderDestinationType.FileUploader, FileName)]
    public async Task UploadAsync_FormDataWithoutFileFormName_StillFailsForImageAndFileUploaders(
        UploaderCategory category, CustomUploaderDestinationType destinationType, string fileName)
    {
        using var server = CapturingServer.Start("ok");
        CustomUploaderItem item = NewUploader(server.Prefix + "upload", CustomUploaderBody.MultipartFormData, destinationType);
        item.Arguments = new Dictionary<string, string> { ["title"] = "{filename}" };

        UploadOutcome outcome = await UploadAsync(item, category, fileName);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.False);
            Assert.That(outcome.Error, Does.Contain("File form name must be configured."));
            Assert.That(server.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task UploadAsync_TextWithJsonBody_PutsTheTextInTheBody()
    {
        // Shaped like glot.io (Anonymous).sxcu.
        using var server = CapturingServer.Start("{\"id\":\"abc123\"}");
        CustomUploaderItem item = NewUploader(server.Prefix + "snippets", CustomUploaderBody.JSON);
        item.Data = "{\"title\":\"{filename}\",\"content\":\"{input}\"}";
        item.URL = server.Prefix + "{json:id}";

        UploadOutcome outcome = await UploadAsync(item, UploaderCategory.Text);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Error);
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        });
        using JsonDocument json = JsonDocument.Parse(server.Requests.Single().Body);
        Assert.Multiple(() =>
        {
            Assert.That(json.RootElement.GetProperty("title").GetString(), Is.EqualTo(FileName));
            Assert.That(json.RootElement.GetProperty("content").GetString(), Is.EqualTo(Text));
        });
    }

    [Test]
    public async Task UploadAsync_TextWithUrlEncodedBody_PutsTheTextInTheArgument()
    {
        using var server = CapturingServer.Start("ok");
        CustomUploaderItem item = NewUploader(server.Prefix + "paste", CustomUploaderBody.FormURLEncoded);
        item.Arguments = new Dictionary<string, string> { ["content"] = "{input}" };

        UploadOutcome outcome = await UploadAsync(item, UploaderCategory.Text);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Error);
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        });
        Assert.That(WebUtility.UrlDecode(server.Requests.Single().Body), Is.EqualTo("content=" + Text));
    }

    [Test]
    public async Task UploadAsync_TextWithBinaryBody_SendsTheTextWithItsMimeType()
    {
        using var server = CapturingServer.Start("ok");
        CustomUploaderItem item = NewUploader(server.Prefix + "upload", CustomUploaderBody.Binary);

        UploadOutcome outcome = await UploadAsync(item, UploaderCategory.Text);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Error);
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        });
        CapturedRequest request = server.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.ContentType, Is.EqualTo("text/plain"));
            Assert.That(request.Body, Is.EqualTo(Text));
        });
    }

    private static CustomUploaderItem NewUploader(string requestUrl, CustomUploaderBody body,
        CustomUploaderDestinationType destinationType = CustomUploaderDestinationType.TextUploader)
    {
        CustomUploaderItem item = CustomUploaderItem.Init();
        item.DestinationType = destinationType;
        item.RequestURL = requestUrl;
        item.Body = body;
        return item;
    }

    private static async Task<UploadOutcome> UploadAsync(CustomUploaderItem item, UploaderCategory category, string fileName = FileName)
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(Text));
        var executor = new CustomUploaderExecutor(item);
        return await executor.UploadAsync(new UploadRequest { Content = content, FileName = fileName, Category = category });
    }

    private static string FormField(string name, string value) =>
        $"Content-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n";

    private sealed record CapturedRequest(string? ContentType, string Body);

    private sealed class CapturingServer : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly ConcurrentQueue<CapturedRequest> _requests = new();

        private CapturingServer(HttpListener listener, string prefix)
        {
            _listener = listener;
            Prefix = prefix;
        }

        public string Prefix { get; }

        public IReadOnlyCollection<CapturedRequest> Requests => _requests.ToArray();

        public static CapturingServer Start(string responseBody)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            string prefix = $"http://127.0.0.1:{port}/";
            var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();
            var server = new CapturingServer(listener, prefix);
            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await listener.GetContextAsync(); }
                    catch { return; }

                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                    {
                        server._requests.Enqueue(new CapturedRequest(context.Request.ContentType, await reader.ReadToEndAsync()));
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(responseBody);
                    context.Response.StatusCode = (int)HttpStatusCode.OK;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
            });
            return server;
        }

        public void Dispose() => _listener.Close();
    }
}
