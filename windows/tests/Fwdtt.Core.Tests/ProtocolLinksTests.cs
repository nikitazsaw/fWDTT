using System.Security.Cryptography;
using System.Text;
using Fwdtt.Protocol;

namespace Fwdtt.Core.Tests;

public sealed class ProtocolLinksTests
{
    private static string Encrypt(string plaintext, string keyText)
    {
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(keyText));
        var nonce = new byte[12];
        RandomNumberGenerator.Fill(nonce);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        var envelope = nonce.Concat(cipher).Concat(tag).ToArray();
        return Convert.ToBase64String(envelope).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string Base64Url(string text) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void CsqttPlainConnectParsesHashes()
    {
        var link = "csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=secret&hashes=0123456789abcdef+fedcba9876543210";
        Assert.True(ProtocolLinks.TryParse(link, out var parsed, out var error), error);
        Assert.Equal("csqtt", parsed!.Protocol);
        Assert.Equal("vpn.example.org", parsed.Host);
        Assert.Equal(7001, parsed.Port);
        Assert.Equal("secret", parsed.Password);
        Assert.Equal(new[] { "0123456789abcdef", "fedcba9876543210" }, parsed.Hashes);
        Assert.Equal(link, parsed.RawLink);
    }

    [Fact]
    public void CsqttEncryptedLinkDecrypts()
    {
        var plain = "csqtt://connect?v=2&host=encrypted.example.org&peer=7002&password=pw&hashes=0123456789abcdef";
        var link = "csqtt://" + Encrypt(plain, "csqtt-chiper-key");
        Assert.True(ProtocolLinks.TryParse(link, out var parsed, out var error), error);
        Assert.Equal("encrypted.example.org", parsed!.Host);
        Assert.Equal(7002, parsed.Port);
    }

    [Fact]
    public void CsqttRejectsInvalidVariants()
    {
        Assert.False(ProtocolLinks.TryParse("csqtt://connect?v=1&host=vpn.example.org&peer=7001&password=x", out _, out _));
        Assert.False(ProtocolLinks.TryParse("csqtt://connect?v=2&host=127.0.0.1&peer=7001&password=x", out _, out _));
        Assert.False(ProtocolLinks.TryParse("csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=x&hashes=short", out _, out _));
        Assert.False(ProtocolLinks.TryParse("csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=x&hashes=0123456789abcdef&token=abc", out _, out _));
        Assert.False(ProtocolLinks.TryParse("csqtt://AAAA", out _, out _));
        Assert.False(ProtocolLinks.TryParse("https://example.org", out _, out _));
    }

    [Fact]
    public void RovSPlainConnectParsesAsRovs()
    {
        var link = "rovs://connect?v=2&host=rovs.example.org&peer=8001&password=pw";
        Assert.True(ProtocolLinks.TryParse(link, out var parsed, out var error), error);
        Assert.Equal("rovs", parsed!.Protocol);
        Assert.Equal("rovs.example.org", parsed.Host);
        Assert.Equal(8001, parsed.Port);
    }

    [Fact]
    public void JoreyLinkValidatesJsonConfig()
    {
        var json = "{\"version\":1,\"wss\":\"wss://jorey.example.org/ws\",\"https\":\"https://jorey.example.org\",\"seed\":\"s\",\"tlsName\":\"jorey.example.org\",\"caPem\":\"-----BEGIN CERTIFICATE-----\\nMIIB\\n-----END CERTIFICATE-----\",\"psk\":\"" + new string('a', 64) + "\"}";
        Assert.True(ProtocolLinks.TryParse("jorey://" + Base64Url(json), out var parsed, out var error), error);
        Assert.Equal("jorey", parsed!.Protocol);
        Assert.Equal("wss://jorey.example.org/ws", parsed.Host);
        var bad = json.Replace(new string('a', 64), "xyz");
        Assert.False(ProtocolLinks.TryParse("jorey://" + Base64Url(bad), out _, out _));
    }

    [Fact]
    public void MrttEncryptedLinkParsesBindingAndSubscription()
    {
        var plain = "connect?v=3&name=MyMRTT&host=mrtt.example.org&peer=9001&password=pw&workers=18&binding=%7B%22provider%22%3A%22vk%22%7D";
        var link = "mrtt://" + Encrypt(plain, "mrtt-chiper-key");
        Assert.True(ProtocolLinks.TryParse(link, out var parsed, out var error), error);
        Assert.Equal("mrtt", parsed!.Protocol);
        Assert.Equal("mrtt.example.org", parsed.Host);
        Assert.Equal(9001, parsed.Port);
        Assert.Equal(18, parsed.Workers);
        Assert.Contains("\"provider\"", parsed.Binding);
        Assert.Equal("MyMRTT", parsed.Name);

        var subscription = "{\"v\":1,\"name\":\"Sub\",\"links\":[{\"name\":\"One\",\"link\":\"" + link + "\"}]}";
        var subLink = "mrttsub://" + Encrypt(subscription, "mrtt-chiper-key");
        Assert.True(ProtocolLinks.TryParseMrttSubscription(subLink, out var items, out var subName, out var subError), subError);
        Assert.Equal("Sub", subName);
        Assert.Single(items);
        Assert.Equal("One", items[0].Name);
        Assert.True(ProtocolLinks.TryParse(subLink, out var first, out _));
        Assert.Equal("mrtt.example.org", first!.Host);
    }

    [Fact]
    public void TotsLinkValidatesPeerAndVersion()
    {
        var json = "{\"version\":1,\"peer\":\"wss://tots.example.org/chat\",\"password\":\"pw\"}";
        Assert.True(ProtocolLinks.TryParse("tots://" + Base64Url(json), out var parsed, out var error), error);
        Assert.Equal("tots", parsed!.Protocol);
        Assert.Equal("wss://tots.example.org/chat", parsed.Host);
        Assert.Equal(json, parsed.ConfigJson);
        Assert.False(ProtocolLinks.TryParse("tots://" + Base64Url("{\"version\":1}"), out _, out _));
        Assert.False(ProtocolLinks.TryParse("tots://" + Base64Url("{\"version\":2,\"peer\":\"x\"}"), out _, out _));
    }

    [Fact]
    public void WdttLinkStillParses()
    {
        var link = "wdtt://connect?v=1&host=vpn.example.org&password=synthetic&dtls=56000&wg=56001&local=9000";
        Assert.True(ProtocolLinks.TryParse(link, out var parsed, out var error), error);
        Assert.Equal("wdtt", parsed!.Protocol);
        Assert.Equal("vpn.example.org", parsed.Host);
        Assert.Equal(56000, parsed.Port);
    }

    [Fact]
    public void ProfileStoreAcceptsNonWdttLinkAndRejectsMismatch()
    {
        var store = new ProfileStore();
        store.Profiles[0].Protocol = "csqtt";
        store.Profiles[0].SourceLink = "csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=pw&hashes=0123456789abcdef";
        store.Validate();
        store.Profiles[0].Protocol = "mrtt";
        Assert.Throws<System.IO.InvalidDataException>(() => store.Validate());
    }

    [Fact]
    public void StartValidationAcceptsNonWdttAndRejectsBadLink()
    {
        var request = new StartRequest
        {
            Slot = 0, Protocol = "csqtt", Workers = 18, DeviceId = Guid.NewGuid().ToString("D"),
            SourceLink = "csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=pw&hashes=0123456789abcdef"
        };
        StartValidation.Validate(request);
        request.SourceLink = "csqtt://connect?v=2&host=127.0.0.1&peer=7001&password=pw";
        Assert.Throws<ArgumentException>(() => StartValidation.Validate(request));
    }
}
