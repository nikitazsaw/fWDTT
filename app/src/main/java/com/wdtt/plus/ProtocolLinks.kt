package com.wdtt.plus

import org.json.JSONArray
import org.json.JSONObject
import java.net.URLDecoder
import java.security.GeneralSecurityException
import java.security.MessageDigest
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * Разобранная ссылка протокола туннеля. [protocol] — тип протокола
 * (wdtt/csqutt/rovs/jorey/mrtt/tots), отдельно от транспортного выбора
 * udp/tcp в поле protocol профиля. [rawLink] — исходная ссылка целиком.
 */
internal data class ParsedProtocolLink(
    val protocol: String,
    val host: String = "",
    val port: Int = 0,
    val password: String = "",
    val hashes: List<String> = emptyList(),
    val token: String = "",
    val name: String = "",
    val binding: String = "",
    val configJson: String = "",
    val workers: Int = 9,
    val clientPort: Int = 9000,
    val rawLink: String = "",
)

internal object ProtocolLinks {
    const val WDTT = "wdtt"
    const val CSQTT = "csqtt"
    const val ROVS = "rovs"
    const val JOREY = "jorey"
    const val MRTT = "mrtt"
    const val TOTS = "tots"

    private val SCHEMES = listOf(
        "wdtt://" to WDTT,
        "csqtt://" to CSQTT,
        "csqttr://" to CSQTT,
        "rovs://" to ROVS,
        "jorey://" to JOREY,
        "mrtt://" to MRTT,
        "mrttsub://" to MRTT,
        "tots://" to TOTS,
    )

    fun normalizeProtocolId(value: String?): String = when (value?.trim()?.lowercase()) {
        null, "", WDTT, "wdttr" -> WDTT
        CSQTT, "csqttr" -> CSQTT
        ROVS -> ROVS
        JOREY -> JOREY
        MRTT -> MRTT
        TOTS -> TOTS
        else -> ""
    }

    fun detect(link: String?): String? {
        val text = link?.trim().orEmpty()
        if (text.isEmpty()) return null
        return SCHEMES.firstOrNull { text.startsWith(it.first, ignoreCase = true) }?.second
    }

    fun tryParse(link: String?): ParsedProtocolLink? {
        val text = link?.trim().orEmpty()
        return try {
            when (detect(text) ?: return null) {
                WDTT -> parseWdtt(text)
                CSQTT -> parseCsqtt(text, CSQTT)
                ROVS -> parseCsqtt(text, ROVS)
                JOREY -> parseJorey(text)
                MRTT -> parseMrtt(text)
                TOTS -> parseTots(text)
                else -> null
            }
        } catch (_: ProtocolLinkException) {
            null
        }
    }

    /** Returns null when the pair is valid; otherwise a user-facing error. */
    fun parseProtocolMismatch(protocolId: String, sourceLink: String): String? {
        val expected = normalizeProtocolId(protocolId)
        if (expected.isEmpty()) return "не указан тип протокола"
        if (expected == WDTT) {
            if (detect(sourceLink) != null) return "ссылка содержит другой протокол, чем ожидается в профиле"
            return null
        }
        val parsed = tryParse(sourceLink) ?: return "ссылка не подходит для профиля"
        return if (parsed.protocol == expected) null else "ссылка относится к ${parsed.protocol.uppercase()}, а профиль — к ${expected.uppercase()}"
    }

    fun tryParseMrttSubscription(link: String?): List<ParsedProtocolLink>? {
        val text = link?.trim().orEmpty()
        if (!text.startsWith("mrttsub://", ignoreCase = true) || text.length > 512_000) return null
        return try {
            val root = JSONObject(decryptPayload(text.substring("mrttsub://".length), "mrtt-chiper-key"))
            if (root.optInt("v", -1) != 1) return null
            val links = root.optJSONArray("links") ?: return null
            if (links.length() !in 1..1000) return null
            val parsed = ArrayList<ParsedProtocolLink>()
            for (i in 0 until links.length()) {
                val item = links.optJSONObject(i) ?: continue
                val itemLink = item.optString("link").takeIf { it.isNotEmpty() } ?: continue
                val one = tryParse(itemLink) ?: continue
                val itemName = item.optString("name").trim().takeIf { it.isNotEmpty() }
                parsed += if (itemName == null) one else one.copy(name = itemName.take(100))
            }
            parsed.ifEmpty { null }
        } catch (_: Exception) {
            null
        }
    }

    private class ProtocolLinkException(message: String) : Exception(message)

    private fun parseWdtt(text: String): ParsedProtocolLink? {
        val parts = WdttDeepLink.validate(text, allowMissingHashes = true, ignoreHashes = true).parts ?: return null
        return ParsedProtocolLink(
            protocol = WDTT,
            host = parts.host,
            port = parts.dtlsPort,
            password = parts.password,
            hashes = parts.hashes.split(',').map { it.trim() }.filter { it.isNotEmpty() },
            name = parts.profileName,
            workers = if (parts.maxWorkers > 0) parts.maxWorkers else 9,
            clientPort = parts.localPort,
            rawLink = text,
        )
    }

    // CSQTT (и RoVS с тем же телом): открытая connect?... или зашифрованная
    // base64url(IV(12) || AES-256-GCM), ключ SHA-256("csqtt-chiper-key").
    private fun parseCsqtt(text: String, protocol: String): ParsedProtocolLink {
        val body = text.substringAfter("://").trim()
        if (body.isEmpty()) throw ProtocolLinkException("Ссылка пустая.")
        if (body.length > 16_384) throw ProtocolLinkException("Ссылка слишком длинная.")
        val query = if (body.startsWith("connect?", ignoreCase = true)) {
            body.substring("connect?".length)
        } else {
            extractCsqttQuery(decryptPayload(body, "csqtt-chiper-key"))
        }
        val fields = splitQuery(query, requireAllFields = false)
        if (fields["v"]?.trim() != "2") throw ProtocolLinkException("Неподдерживаемая версия ссылки CSQTT (нужна v=2).")
        val host = fields["host"]?.trim()?.trim('[', ']') ?: ""
        if (
            host.isEmpty() || host == "0.0.0.0" || host == "127.0.0.1" || host == "::1" ||
            host.equals("localhost", ignoreCase = true) || host.any { it.isWhitespace() }
        ) throw ProtocolLinkException("Некорректный адрес сервера в ссылке.")
        val port = fields["peer"]?.trim()?.toIntOrNull()
        if (port == null || port !in 1..65535) throw ProtocolLinkException("Некорректный порт сервера в ссылке.")
        val password = fields["password"] ?: ""
        if (password.any { it.isWhitespace() }) throw ProtocolLinkException("Пароль в ссылке содержит пробелы.")
        val hashes = fields["hashes"]
            ?.split('+')
            ?.map { decodeQueryPart(it).trim() }
            ?.filter { it.isNotEmpty() }
            ?: emptyList()
        if (
            hashes.size > 6 ||
            hashes.any { it.length < 16 || it.any { c -> c.isWhitespace() } } ||
            hashes.distinct().size != hashes.size
        ) throw ProtocolLinkException("Некорректные ВК-хеши в ссылке (нужно до 6 различных хешей длиной от 16 символов).")
        val token = decodeQueryPart(fields["token"] ?: "").trim()
        if (token.length > 4096 || token.any { it.isWhitespace() }) throw ProtocolLinkException("Некорректный токен ВК в ссылке.")
        if (hashes.isNotEmpty() && token.isNotEmpty()) throw ProtocolLinkException("В ссылке указаны и ВК-хеши, и токен; выберите одно.")
        val name = decodeQueryPart(fields["name"] ?: "").trim()
            .ifEmpty { "${if (protocol == ROVS) "RoVS" else "CSQTT"} $host" }
        return ParsedProtocolLink(
            protocol = protocol,
            host = host,
            port = port,
            password = password,
            hashes = hashes,
            token = token,
            name = name.take(100),
            rawLink = text,
        )
    }

    private fun extractCsqttQuery(plaintext: String): String {
        val trimmed = plaintext.trim()
        return when {
            trimmed.startsWith("csqtt://connect?", ignoreCase = true) -> trimmed.substringAfter('?')
            trimmed.startsWith("connect?", ignoreCase = true) -> trimmed.substring("connect?".length)
            trimmed.startsWith("csqtt://", ignoreCase = true) -> {
                val rest = trimmed.substring("csqtt://".length)
                rest.substringAfter('?', rest)
            }
            else -> throw ProtocolLinkException("Расшифрованная строка не является ссылкой CSQTT.")
        }
    }

    // MRTT: base64url(nonce(12) || AES-256-GCM), ключ SHA-256("mrtt-chiper-key");
    // внутри connect?v=2|3&host&peer&password&client&workers&dk&sa&name[&binding].
    private fun parseMrtt(text: String): ParsedProtocolLink {
        if (text.length > 16_384) throw ProtocolLinkException("Ссылка MRTT слишком длинная.")
        if (text.startsWith("mrttsub://", ignoreCase = true)) {
            return tryParseMrttSubscription(text)?.firstOrNull()
                ?: throw ProtocolLinkException("Некорректная подписка MRTT.")
        }
        val plain = decryptPayload(text.substring("mrtt://".length), "mrtt-chiper-key")
        val query = plain.trim().removePrefix("connect?").replace("&amp;", "&")
        val fields = splitQuery(query, requireAllFields = true)
        val version = fields["v"]?.trim() ?: throw ProtocolLinkException("В ссылке MRTT нет версии.")
        if (version != "2" && version != "3") throw ProtocolLinkException("Неподдерживаемая версия ссылки MRTT.")
        val host = fields["host"]?.trim()?.trim('[', ']') ?: ""
        if (host.isEmpty() || host.any { it.isWhitespace() }) throw ProtocolLinkException("В ссылке MRTT нет адреса сервера.")
        val port = fields["peer"]?.trim()?.toIntOrNull()
        if (port == null || port !in 1..65535) throw ProtocolLinkException("Некорректный порт сервера MRTT.")
        val password = fields["password"] ?: ""
        if (password.length > 256 || password.any { it.isISOControl() || it == '|' }) {
            throw ProtocolLinkException("Некорректный пароль в ссылке MRTT.")
        }
        var binding = ""
        if (version == "3") {
            if (password.isEmpty()) throw ProtocolLinkException("Ссылка MRTT с привязкой должна содержать пароль.")
            binding = fields["binding"]?.trim().orEmpty()
            if (binding.length > 8192) throw ProtocolLinkException("Привязка TURN в ссылке MRTT слишком длинная.")
        }
        val name = decodeQueryPart(fields["name"] ?: "").trim().ifEmpty { "MRTT $host" }
        val workers = fields["workers"]?.trim()?.toIntOrNull()?.coerceIn(1, 162) ?: 9
        val clientPort = fields["client"]?.trim()?.toIntOrNull()?.takeIf { it in 1..65535 } ?: 9000
        val displayHost = if (host.contains(':')) "[$host]" else host
        return ParsedProtocolLink(
            protocol = MRTT,
            host = displayHost,
            port = port,
            password = password,
            name = name.take(100),
            binding = binding,
            workers = workers,
            clientPort = clientPort,
            rawLink = text,
        )
    }

    // Jorey: jorey://<base64url(JSON)>; version=1, wss/https/seed/tlsName/caPem
    // непустые, psk — 64 hex символа.
    private fun parseJorey(text: String): ParsedProtocolLink {
        val encoded = text.substring("jorey://".length).trim()
        if (encoded.isEmpty() || encoded.length > 32_768) throw ProtocolLinkException("Некорректный размер ссылки Jorey.")
        val json = try {
            String(base64UrlDecode(encoded), Charsets.UTF_8)
        } catch (_: IllegalArgumentException) {
            throw ProtocolLinkException("Ссылка Jorey не является корректной base64url.")
        }
        val root = try {
            JSONObject(json)
        } catch (_: Exception) {
            throw ProtocolLinkException("Ссылка Jorey не содержит корректный JSON.")
        }
        val psk = root.optString("psk")
        if (
            root.optInt("version", -1) != 1 ||
            root.optString("wss").isEmpty() ||
            listOf("https", "seed", "tlsName", "caPem").any { root.optString(it).isEmpty() } ||
            psk.length != 64 || psk.any { it !in '0'..'9' && it !in 'a'..'f' && it !in 'A'..'F' }
        ) throw ProtocolLinkException("Некорректная конфигурация Jorey в ссылке.")
        val wss = root.optString("wss")
        return ParsedProtocolLink(
            protocol = JOREY,
            host = wss,
            name = wss,
            configJson = json,
            rawLink = text,
        )
    }

    // ToTS: tots://<base64url(JSON)>; version=1, peer обязателен.
    private fun parseTots(text: String): ParsedProtocolLink {
        val encoded = text.substring("tots://".length).trim()
        if (encoded.isEmpty()) throw ProtocolLinkException("Пустая ссылка ToTS.")
        val json = try {
            String(base64UrlDecode(encoded), Charsets.UTF_8)
        } catch (_: IllegalArgumentException) {
            throw ProtocolLinkException("Ссылка ToTS не является корректной base64url.")
        }
        val root = try {
            JSONObject(json)
        } catch (_: Exception) {
            throw ProtocolLinkException("Ссылка ToTS не содержит корректный JSON.")
        }
        val peer = root.optString("peer").trim()
        if (peer.isEmpty()) throw ProtocolLinkException("В конфигурации ToTS нет адреса сервера (peer).")
        if (root.optInt("version", -1) != 1) throw ProtocolLinkException("Неподдерживаемая версия ссылки ToTS.")
        return ParsedProtocolLink(
            protocol = TOTS,
            host = peer,
            password = root.optString("password"),
            name = "ToTS · $peer",
            configJson = json,
            rawLink = text,
        )
    }

    private fun splitQuery(query: String, requireAllFields: Boolean): Map<String, String> {
        val fields = LinkedHashMap<String, String>()
        for (field in query.split('&', ';')) {
            if (field.isEmpty()) continue
            val separator = field.indexOf('=')
            if (separator <= 0) {
                if (requireAllFields) throw ProtocolLinkException("Некорректное поле в зашифрованной ссылке.")
                continue
            }
            val key = decodeQueryPart(field.substring(0, separator))
            if (key.isEmpty()) continue
            val value = field.substring(separator + 1)
            if (fields.containsKey(key)) {
                if (requireAllFields) throw ProtocolLinkException("Поле $key повторяется в ссылке.")
                continue
            }
            fields[key] = value
        }
        return fields
    }

    private fun decodeQueryPart(value: String): String = try {
        URLDecoder.decode(value.replace("+", "%2B"), "UTF-8")
    } catch (_: Exception) {
        value
    }

    private fun base64UrlDecode(payload: String): ByteArray {
        val compact = payload.filterNot { it.isWhitespace() }
        var standard = compact.replace('-', '+').replace('_', '/')
        while (standard.length % 4 != 0) standard += "="
        return Base64.getDecoder().decode(standard)
    }

    // AES-256-GCM: nonce(12) || ciphertext || tag(16); ключ — SHA-256 от строки.
    private fun decryptPayload(payload: String, keyText: String): String {
        val envelope = try {
            base64UrlDecode(payload)
        } catch (_: IllegalArgumentException) {
            throw ProtocolLinkException("Зашифрованная ссылка повреждена (base64).")
        }
        if (envelope.size < 28) throw ProtocolLinkException("Зашифрованная ссылка слишком короткая.")
        val key = MessageDigest.getInstance("SHA-256").digest(keyText.toByteArray(Charsets.UTF_8))
        return try {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(
                Cipher.DECRYPT_MODE,
                SecretKeySpec(key, "AES"),
                GCMParameterSpec(128, envelope.copyOfRange(0, 12)),
            )
            String(cipher.doFinal(envelope, 12, envelope.size - 12), Charsets.UTF_8)
        } catch (_: GeneralSecurityException) {
            throw ProtocolLinkException("Зашифрованную ссылку не удалось расшифровать (неверный ключ или ссылка повреждена).")
        }
    }
}
