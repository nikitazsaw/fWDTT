package com.wdtt.plus

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

class ProtocolLinksTest {
    private fun encrypt(plaintext: String, keyText: String): String {
        val key = MessageDigest.getInstance("SHA-256").digest(keyText.toByteArray(Charsets.UTF_8))
        val nonce = ByteArray(12).also { SecureRandom().nextBytes(it) }
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
        val envelope = nonce + cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))
        return Base64.getUrlEncoder().withoutPadding().encodeToString(envelope)
    }

    private fun base64Url(text: String): String =
        Base64.getUrlEncoder().withoutPadding().encodeToString(text.toByteArray(Charsets.UTF_8))

    @Test
    fun csqttPlainConnectParsesHashes() {
        val link = "csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=secret&hashes=0123456789abcdef+fedcba9876543210"
        val parsed = ProtocolLinks.tryParse(link)
        assertNotNull(parsed)
        assertEquals("csqtt", parsed!!.protocol)
        assertEquals("vpn.example.org", parsed.host)
        assertEquals(7001, parsed.port)
        assertEquals(listOf("0123456789abcdef", "fedcba9876543210"), parsed.hashes)
        assertEquals(link, parsed.rawLink)
    }

    @Test
    fun csqttEncryptedLinkDecrypts() {
        val plain = "csqtt://connect?v=2&host=encrypted.example.org&peer=7002&password=pw&hashes=0123456789abcdef"
        val parsed = ProtocolLinks.tryParse("csqtt://" + encrypt(plain, "csqtt-chiper-key"))
        assertNotNull(parsed)
        assertEquals("encrypted.example.org", parsed!!.host)
        assertEquals(7002, parsed.port)
    }

    @Test
    fun rejectsInvalidCsqttVariants() {
        assertNull(ProtocolLinks.tryParse("csqtt://connect?v=1&host=vpn.example.org&peer=7001&password=x"))
        assertNull(ProtocolLinks.tryParse("csqtt://connect?v=2&host=127.0.0.1&peer=7001&password=x"))
        assertNull(ProtocolLinks.tryParse("csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=x&hashes=short"))
        assertNull(ProtocolLinks.tryParse("csqtt://connect?v=2&host=vpn.example.org&peer=7001&password=x&hashes=0123456789abcdef&token=abc"))
        assertNull(ProtocolLinks.tryParse("https://example.org"))
    }

    @Test
    fun rovsPlainConnectParsesAsRovs() {
        val parsed = ProtocolLinks.tryParse("rovs://connect?v=2&host=rovs.example.org&peer=8001&password=pw")
        assertNotNull(parsed)
        assertEquals("rovs", parsed!!.protocol)
        assertEquals(8001, parsed.port)
    }

    @Test
    fun joreyLinkValidatesJsonConfig() {
        val json = "{\"version\":1,\"wss\":\"wss://jorey.example.org/ws\",\"https\":\"https://jorey.example.org\"," +
            "\"seed\":\"s\",\"tlsName\":\"jorey.example.org\"," +
            "\"caPem\":\"-----BEGIN CERTIFICATE-----\\nMIIB\\n-----END CERTIFICATE-----\",\"psk\":\"" + "a".repeat(64) + "\"}"
        val parsed = ProtocolLinks.tryParse("jorey://" + base64Url(json))
        assertNotNull(parsed)
        assertEquals("jorey", parsed!!.protocol)
        assertEquals("wss://jorey.example.org/ws", parsed.host)
        assertNull(ProtocolLinks.tryParse("jorey://" + base64Url(json.replace("a".repeat(64), "xyz"))))
    }

    @Test
    fun mrttEncryptedLinkParsesBindingAndSubscription() {
        val plain = "connect?v=3&name=MyMRTT&host=mrtt.example.org&peer=9001&password=pw&workers=18&binding=%7B%22provider%22%3A%22vk%22%7D"
        val link = "mrtt://" + encrypt(plain, "mrtt-chiper-key")
        val parsed = ProtocolLinks.tryParse(link)
        assertNotNull(parsed)
        assertEquals("mrtt", parsed!!.protocol)
        assertEquals(9001, parsed!!.port)
        assertEquals(18, parsed.workers)
        assertTrue(parsed.binding.contains("\"provider\""))

        val subscription = "{\"v\":1,\"name\":\"Sub\",\"links\":[{\"name\":\"One\",\"link\":\"$link\"}]}"
        val items = ProtocolLinks.tryParseMrttSubscription("mrttsub://" + encrypt(subscription, "mrtt-chiper-key"))
        assertNotNull(items)
        assertEquals(1, items!!.size)
        assertEquals("One", items[0].name)
        assertEquals("mrtt.example.org", ProtocolLinks.tryParse("mrttsub://" + encrypt(subscription, "mrtt-chiper-key"))!!.host)
    }

    @Test
    fun totsLinkValidatesPeerAndVersion() {
        val json = "{\"version\":1,\"peer\":\"wss://tots.example.org/chat\",\"password\":\"pw\"}"
        val parsed = ProtocolLinks.tryParse("tots://" + base64Url(json))
        assertNotNull(parsed)
        assertEquals("tots", parsed!!.protocol)
        assertEquals(json, parsed!!.configJson)
        assertNull(ProtocolLinks.tryParse("tots://" + base64Url("{\"version\":1}")))
        assertNull(ProtocolLinks.tryParse("tots://" + base64Url("{\"version\":2,\"peer\":\"x\"}")))
    }

    @Test
    fun protocolIdsNormalize() {
        assertEquals("wdtt", ProtocolLinks.normalizeProtocolId(""))
        assertEquals("wdtt", ProtocolLinks.normalizeProtocolId(null))
        assertEquals("csqtt", ProtocolLinks.normalizeProtocolId("CSQTTR"))
        assertEquals("rovs", ProtocolLinks.normalizeProtocolId("rovs"))
        assertEquals("", ProtocolLinks.normalizeProtocolId("bogus"))
        assertEquals("mrtt", ProtocolLinks.detect("mrttsub://AAAA"))
    }
}
