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

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ShareX.GitHubGist.Plugin;
using ShareX.Imgur.Plugin;
using XerahS.Uploaders.PluginSystem;

namespace XerahS.Tests.Uploaders;

[TestFixture]
public sealed class SecretMigrationTests
{
    private const string LegacySettings =
        """{"SecretKey":"key","OAuth2Info":{"Client_ID":"id","Client_Secret":"client","Token":{"access_token":"token"}}}""";

    private static IEnumerable<IInstanceSecretMigrator> Providers()
    {
        yield return new ImgurProvider();
        yield return new GitHubGistProvider();
    }

    [TestCaseSource(nameof(Providers))]
    public void TryMigrateSecrets_KeepsLegacyBlock_WhenOneSecretCannotBeStored(IInstanceSecretMigrator provider)
    {
        var store = new FakeSecretStore { FailingName = "oauthToken" };

        provider.TryMigrateSecrets(LegacySettings, store, out string updatedJson, out _);

        Assert.That(JObject.Parse(updatedJson).SelectToken("OAuth2Info.Token.access_token")?.Value<string>(), Is.EqualTo("token"));
    }

    [TestCaseSource(nameof(Providers))]
    public void TryMigrateSecrets_RemovesLegacyBlock_WhenEverySecretIsStored(IInstanceSecretMigrator provider)
    {
        var store = new FakeSecretStore();

        bool changed = provider.TryMigrateSecrets(LegacySettings, store, out string updatedJson, out _);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(JObject.Parse(updatedJson)["OAuth2Info"], Is.Null);
            Assert.That(store.Names, Does.Contain("clientSecret").And.Contain("oauthToken"));
        });
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = new();

        public string? FailingName { get; init; }

        public IReadOnlyCollection<string> Names => _values.Keys;

        public string? GetSecret(string providerId, string secretKey, string name) => _values.GetValueOrDefault(name);

        public void SetSecret(string providerId, string secretKey, string name, string value)
        {
            if (name == FailingName)
            {
                throw new IOException("Secret store unavailable.");
            }

            _values[name] = value;
        }

        public void DeleteSecret(string providerId, string secretKey, string name) => _values.Remove(name);

        public bool HasSecret(string providerId, string secretKey, string name) => _values.ContainsKey(name);
    }
}
