using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Fwdtt.Protocol;

/// <summary>
/// Разобранная ссылка протокола туннеля. Поле <see cref="Protocol"/> — тип
/// протокола (wdtt, csqtt, rovs, jorey, mrtt, tots); оно не связано с
/// транспортным выбором udp/tcp. <see cref="RawLink"/> — исходная ссылка
/// целиком, сохраняется в профиле без изменений.
/// </summary>
public sealed record ParsedProtocolLink(
    string Protocol,
    string Host,
    int Port,
    string Password,
    IReadOnlyList<string> Hashes,
    string Token,
    string Name,
    string Binding,
    string ConfigJson,
    int Workers,
    int ClientPort,
    string RawLink);

public static class ProtocolLinks
{
    public const string Wdtt = "wdtt";
    public const string Csqtt = "csqtt";
    public const string RovS = "rovs";
    public const string Jorey = "jorey";
    public const string Mrtt = "mrtt";
    public const string Tots = "tots";

    private static readonly string[] Schemes =
        ["wdtt://", "csqtt://", "csqttr://", "rovs://", "jorey://", "mrtt://", "mrttsub://", "tots://"];

    public static string NormalizeProtocolId(string? value)
    {
        var id = (value ?? "").Trim().ToLowerInvariant();
        return id switch
        {
            "" or Wdtt or "wdttr" => Wdtt,
            Csqtt or "csqttr" => Csqtt,
            RovS => RovS,
            Jorey => Jorey,
            Mrtt => Mrtt,
            Tots => Tots,
            _ => ""
        };
    }

    public static string? Detect(string? link)
    {
        if (string.IsNullOrWhiteSpace(link)) return null;
        var text = link.Trim();
        foreach (var scheme in Schemes)
        {
            if (!text.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) continue;
            return scheme switch
            {
                "wdtt://" => Wdtt,
                "csqtt://" or "csqttr://" => Csqtt,
                "rovs://" => RovS,
                "jorey://" => Jorey,
                "mrtt://" or "mrttsub://" => Mrtt,
                "tots://" => Tots,
                _ => null
            };
        }
        return null;
    }

    public static bool TryParse(string? link, out ParsedProtocolLink? result, out string error)
    {
        result = null;
        error = "";
        var text = (link ?? "").Trim();
        var protocol = Detect(text);
        if (protocol == null)
        {
            error = "Ссылка должна начинаться с wdtt://, csqtt://, rovs://, jorey://, mrtt:// или tots://.";
            return false;
        }
        try
        {
            result = protocol switch
            {
                Wdtt => ParseWdtt(text),
                Csqtt => ParseCsqtt(text, Csqtt),
                RovS => ParseCsqtt(text, RovS),
                Jorey => ParseJorey(text),
                Mrtt => ParseMrtt(text),
                Tots => ParseTots(text),
                _ => null
            };
            if (result == null)
            {
                error = "Не удалось разобрать ссылку.";
                return false;
            }
            return true;
        }
        catch (ProtocolLinkException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // mrttsub:// — подписка: JSON {v:1,name,links:[{name,link}]}; возвращает
    // разобранные ссылки первого уровня (обычно mrtt://).
    public static bool TryParseMrttSubscription(string? link, out IReadOnlyList<ParsedProtocolLink> results, out string name, out string error)
    {
        results = [];
        name = "";
        error = "";
        var text = (link ?? "").Trim();
        if (!text.StartsWith("mrttsub://", StringComparison.OrdinalIgnoreCase) || text.Length > 512_000)
        {
            error = "Это не ссылка mrttsub://.";
            return false;
        }
        try
        {
            var json = DecryptPayload(text["mrttsub://".Length..], "mrtt-chiper-key");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("v", out var v) == false || v.GetInt32() != 1 ||
                root.TryGetProperty("links", out var links) == false || links.ValueKind != JsonValueKind.Array ||
                links.GetArrayLength() is < 1 or > 1000)
            {
                error = "Некорректная подписка MRTT.";
                return false;
            }
            name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? (n.GetString() ?? "")[..Math.Min(100, (n.GetString() ?? "").Length)] : "";
            var parsed = new List<ParsedProtocolLink>();
            foreach (var item in links.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var itemLink = item.TryGetProperty("link", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                if (itemLink == null || !TryParse(itemLink, out var one, out _) || one == null) continue;
                var itemName = item.TryGetProperty("name", out var ln) && ln.ValueKind == JsonValueKind.String ? ln.GetString() : null;
                parsed.Add(string.IsNullOrWhiteSpace(itemName) ? one : one with { Name = itemName![..Math.Min(100, itemName.Length)] });
            }
            if (parsed.Count == 0)
            {
                error = "В подписке MRTT нет ни одной рабочей ссылки.";
                return false;
            }
            results = parsed;
            return true;
        }
        catch (Exception ex) when (ex is ProtocolLinkException or JsonException or InvalidOperationException or FormatException)
        {
            error = "Подписку MRTT не удалось расшифровать или разобрать.";
            return false;
        }
    }

    private sealed class ProtocolLinkException(string message) : Exception(message);

    private static ParsedProtocolLink? ParseWdtt(string text)
    {
        ConnectionSettings parts;
        try { parts = ConnectionLink.Parse(text, allowMissingHashes: true); }
        catch (FormatException) { return null; }
        return new ParsedProtocolLink(Wdtt, parts.Host, parts.DtlsPort, parts.Password,
            parts.Hashes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            "", parts.Name, "", "", parts.MaxWorkers > 0 ? parts.MaxWorkers : 9, parts.LocalPort, text);
    }

    // CSQTT (и RoVS с тем же телом ссылки): открытая форма
    // connect?v=2&host=...&peer=...&password=...&hashes=H1+H2 или
    // зашифрованная: base64url(IV(12) || AES-256-GCM), ключ SHA-256("csqtt-chiper-key").
    private static ParsedProtocolLink? ParseCsqtt(string text, string protocol)
    {
        var body = text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..].Trim();
        if (body.Length == 0) throw new ProtocolLinkException("Ссылка пустая.");
        if (body.Length > 16_384) throw new ProtocolLinkException("Ссылка слишком длинная.");
        var query = body.StartsWith("connect?", StringComparison.OrdinalIgnoreCase)
            ? body["connect?".Length..]
            : ExtractCsqttQuery(DecryptPayload(body, "csqtt-chiper-key"));
        var fields = SplitQuery(query, requireAllFields: false);
        if (!fields.TryGetValue("v", out var version) || version != "2")
            throw new ProtocolLinkException("Неподдерживаемая версия ссылки CSQTT (нужна v=2).");
        var host = (fields.GetValueOrDefault("host") ?? "").Trim().Trim('[', ']');
        if (host.Length == 0 || host is "0.0.0.0" or "127.0.0.1" or "::1" || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.Any(char.IsWhiteSpace))
            throw new ProtocolLinkException("Некорректный адрес сервера в ссылке.");
        if (!int.TryParse(fields.GetValueOrDefault("peer"), out var port) || port is < 1 or > 65535)
            throw new ProtocolLinkException("Некорректный порт сервера в ссылке.");
        var password = fields.GetValueOrDefault("password") ?? "";
        if (password.Any(char.IsWhiteSpace))
            throw new ProtocolLinkException("Пароль в ссылке содержит пробелы.");
        var hashes = new List<string>();
        if (fields.TryGetValue("hashes", out var rawHashes))
        {
            foreach (var piece in rawHashes.Split('+'))
            {
                var hash = piece.Trim();
                if (hash.Length > 0) hashes.Add(hash);
            }
        }
        if (hashes.Count > 6 || hashes.Any(h => h.Length < 16 || h.Any(char.IsWhiteSpace)) || hashes.Distinct().Count() != hashes.Count)
            throw new ProtocolLinkException("Некорректные ВК-хеши в ссылке (нужно до 6 различных хешей длиной от 16 символов).");
        var token = (fields.GetValueOrDefault("token") ?? "").Trim();
        if (token.Length > 4096 || token.Any(char.IsWhiteSpace))
            throw new ProtocolLinkException("Некорректный токен ВК в ссылке.");
        if (hashes.Count > 0 && token.Length > 0)
            throw new ProtocolLinkException("В ссылке указаны и ВК-хеши, и токен; выберите одно.");
        var name = (fields.GetValueOrDefault("name") ?? "").Trim();
        if (name.Length == 0) name = $"{(protocol == RovS ? "RoVS" : "CSQTT")} {host}";
        return new ParsedProtocolLink(protocol, host, port, password, hashes, token, name[..Math.Min(100, name.Length)], "", "", 9, 9000, text);
    }

    private static string ExtractCsqttQuery(string plaintext)
    {
        var trimmed = plaintext.Trim();
        if (trimmed.StartsWith("csqtt://connect?", StringComparison.OrdinalIgnoreCase))
            return trimmed[(trimmed.IndexOf('?') + 1)..];
        if (trimmed.StartsWith("connect?", StringComparison.OrdinalIgnoreCase))
            return trimmed["connect?".Length..];
        if (trimmed.StartsWith("csqtt://", StringComparison.OrdinalIgnoreCase))
        {
            var rest = trimmed["csqtt://".Length..];
            var q = rest.IndexOf('?');
            return q >= 0 ? rest[(q + 1)..] : rest;
        }
        throw new ProtocolLinkException("Расшифрованная строка не является ссылкой CSQTT.");
    }

    // MRTT: base64url( nonce(12) || AES-256-GCM ), ключ SHA-256("mrtt-chiper-key");
    // внутри query connect?v=2|3&host&peer(порт)&password&client&workers&dk&sa&name[&binding].
    private static ParsedProtocolLink? ParseMrtt(string text)
    {
        if (text.Length > 16_384) throw new ProtocolLinkException("Ссылка MRTT слишком длинная.");
        if (text.StartsWith("mrttsub://", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParseMrttSubscription(text, out var list, out _, out var subError))
                throw new ProtocolLinkException(subError);
            return list[0];
        }
        var plain = DecryptPayload(text["mrtt://".Length..], "mrtt-chiper-key");
        var query = plain.Trim().Removeprefix("connect?").Replace("&amp;", "&", StringComparison.Ordinal);
        var fields = SplitQuery(query, requireAllFields: true);
        var version = fields.GetValueOrDefault("v") ?? throw new ProtocolLinkException("В ссылке MRTT нет версии.");
        if (version is not ("2" or "3")) throw new ProtocolLinkException("Неподдерживаемая версия ссылки MRTT.");
        var host = (fields.GetValueOrDefault("host") ?? "").Trim().Trim('[', ']');
        if (host.Length == 0 || host.Any(char.IsWhiteSpace))
            throw new ProtocolLinkException("В ссылке MRTT нет адреса сервера.");
        if (!int.TryParse(fields.GetValueOrDefault("peer"), out var port) || port is < 1 or > 65535)
            throw new ProtocolLinkException("Некорректный порт сервера MRTT.");
        var password = fields.GetValueOrDefault("password") ?? "";
        if (password.Length > 256 || password.Any(c => char.IsControl(c) || c == '|'))
            throw new ProtocolLinkException("Некорректный пароль в ссылке MRTT.");
        var binding = "";
        if (version == "3")
        {
            if (password.Length == 0) throw new ProtocolLinkException("Ссылка MRTT с привязкой должна содержать пароль.");
            binding = (fields.GetValueOrDefault("binding") ?? "").Trim();
            if (binding.Length > 8192) throw new ProtocolLinkException("Привязка TURN в ссылке MRTT слишком длинная.");
        }
        var name = (fields.GetValueOrDefault("name") ?? "").Trim();
        if (name.Length == 0) name = $"MRTT {host}";
        var workers = int.TryParse(fields.GetValueOrDefault("workers"), out var w) ? Math.Clamp(w, 1, 162) : 9;
        var clientPort = int.TryParse(fields.GetValueOrDefault("client"), out var cp) && cp is >= 1 and <= 65535 ? cp : 9000;
        var displayHost = host.Contains(':') ? $"[{host}]" : host;
        return new ParsedProtocolLink(Mrtt, displayHost, port, password, [], "",
            name[..Math.Min(100, name.Length)], binding, "", workers, clientPort, text);
    }

    // Jorey: jorey://<base64url(JSON)>; JSON: version=1, wss, https, seed,
    // tlsName, caPem — непустые строки, psk — 64 hex символа.
    private static ParsedProtocolLink? ParseJorey(string text)
    {
        var encoded = text["jorey://".Length..].Trim();
        if (encoded.Length is < 1 or > 32_768) throw new ProtocolLinkException("Некорректный размер ссылки Jorey.");
        string json;
        try { json = Encoding.UTF8.GetString(Base64UrlDecode(encoded)); }
        catch (FormatException) { throw new ProtocolLinkException("Ссылка Jorey не является корректной base64url."); }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string Field(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var psk = Field("psk");
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.Number || ver.GetInt32() != 1 ||
                Field("wss").Length == 0 || new[] { "https", "seed", "tlsName", "caPem" }.Any(k => Field(k).Length == 0) ||
                psk.Length != 64 || psk.Any(c => !Uri.IsHexDigit(c)))
                throw new ProtocolLinkException("Некорректная конфигурация Jorey в ссылке.");
            var wss = Field("wss");
            return new ParsedProtocolLink(Jorey, wss, 0, "", [], "", wss, "", json, 9, 9000, text);
        }
        catch (JsonException) { throw new ProtocolLinkException("Ссылка Jorey не содержит корректный JSON."); }
    }

    // ToTS: tots://<base64url(JSON)>; JSON: version=1, peer — обязателен.
    private static ParsedProtocolLink? ParseTots(string text)
    {
        var encoded = text["tots://".Length..].Trim();
        if (encoded.Length == 0) throw new ProtocolLinkException("Пустая ссылка ToTS.");
        string json;
        try { json = Encoding.UTF8.GetString(Base64UrlDecode(encoded)); }
        catch (FormatException) { throw new ProtocolLinkException("Ссылка ToTS не является корректной base64url."); }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string Field(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var peer = Field("peer").Trim();
            if (root.ValueKind != JsonValueKind.Object || peer.Length == 0)
                throw new ProtocolLinkException("В конфигурации ToTS нет адреса сервера (peer).");
            if (!root.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.Number || ver.GetInt32() != 1)
                throw new ProtocolLinkException("Неподдерживаемая версия ссылки ToTS.");
            return new ParsedProtocolLink(Tots, peer, 0, Field("password"), [], "", $"ToTS · {peer}", "", json, 9, 9000, text);
        }
        catch (JsonException) { throw new ProtocolLinkException("Ссылка ToTS не содержит корректный JSON."); }
    }

    private static Dictionary<string, string> SplitQuery(string query, bool requireAllFields)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in query.Split(['&', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = field.IndexOf('=');
            if (separator <= 0)
            {
                if (requireAllFields) throw new ProtocolLinkException("Некорректное поле в зашифрованной ссылке.");
                continue;
            }
            var key = DecodeQueryPart(field[..separator]);
            if (key.Length == 0) continue;
            // Значения декодируются сразу (как в эталонных парсерах): '+'
            // при этом остаётся буквальным плюсом, а не пробелом.
            var value = DecodeQueryPart(field[(separator + 1)..]);
            if (!fields.TryAdd(key, value))
            {
                if (requireAllFields) throw new ProtocolLinkException($"Поле {key} повторяется в ссылке.");
            }
        }
        return fields;
    }

    private static string DecodeQueryPart(string value) => Uri.UnescapeDataString(value);

    private static byte[] Base64UrlDecode(string payload)
    {
        var compact = new string(payload.Where(c => !char.IsWhiteSpace(c)).ToArray());
        var standard = compact.Replace('-', '+').Replace('_', '/');
        standard += new string('=', (4 - standard.Length % 4) % 4);
        return Convert.FromBase64String(standard);
    }

    // AES-256-GCM: nonce(12) || ciphertext || tag(16); ключ — SHA-256 от строки.
    private static string DecryptPayload(string payload, string keyText)
    {
        byte[] envelope;
        try { envelope = Base64UrlDecode(payload); }
        catch (FormatException) { throw new ProtocolLinkException("Зашифрованная ссылка повреждена (base64)."); }
        if (envelope.Length < 28) throw new ProtocolLinkException("Зашифрованная ссылка слишком короткая.");
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(keyText));
        try
        {
            var plain = new byte[envelope.Length - 12 - 16];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(envelope.AsSpan(0, 12), envelope.AsSpan(12, envelope.Length - 28),
                envelope.AsSpan(envelope.Length - 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException)
        {
            throw new ProtocolLinkException("Зашифрованную ссылку не удалось расшифровать (неверный ключ или ссылка повреждена).");
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}

internal static class ProtocolLinkStringExtensions
{
    public static string Removeprefix(this string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? value[prefix.Length..] : value;
}
