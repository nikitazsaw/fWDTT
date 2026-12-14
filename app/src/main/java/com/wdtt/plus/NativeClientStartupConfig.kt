package com.wdtt.plus

import org.json.JSONObject
import java.util.Base64

private const val NATIVE_STARTUP_CONFIG_PREFIX = "START_CONFIG|"

internal data class NativeClientStartupSecrets(
    val linkProtocol: String = "",
    val sourceLink: String = "",
    val vkHashes: String,
    val connectionPassword: String = "",
    val customVkClientId: String = "",
    val customVkClientSecret: String = "",
    val socksUsername: String = "",
    val socksPassword: String = "",
    val teamsStore: String = "",
    val teamsKey: String = "",
    val teamsRetryPending: Boolean = false,
)

internal fun nativeClientStartupConfigLine(secrets: NativeClientStartupSecrets): String {
    val json = JSONObject()
        .put("link_protocol", secrets.linkProtocol)
        .put("source_link", secrets.sourceLink)
        .put("vk_hashes", secrets.vkHashes)
        .put("connection_password", secrets.connectionPassword)
        .put("custom_vk_client_id", secrets.customVkClientId)
        .put("custom_vk_client_secret", secrets.customVkClientSecret)
        .put("socks_username", secrets.socksUsername)
        .put("socks_password", secrets.socksPassword)
        .put("teams_store", secrets.teamsStore)
        .put("teams_key", secrets.teamsKey)
        .put("teams_retry_pending", secrets.teamsRetryPending)
        .toString()
    val encoded = Base64.getUrlEncoder()
        .withoutPadding()
        .encodeToString(json.toString().toByteArray(Charsets.UTF_8))
    return NATIVE_STARTUP_CONFIG_PREFIX + encoded
}

internal val NativeClientStartupConfigDecoder = { line: String ->
    val json = JSONObject(String(Base64.getUrlDecoder().decode(line.substring(NATIVE_STARTUP_CONFIG_PREFIX.length))))
    NativeClientStartupSecrets(
        linkProtocol = ProtocolLinks.normalizeProtocolId(json.optString("link_protocol")),
        sourceLink = json.optString("source_link"),
        vkHashes = json.optString("vk_hashes"),
        connectionPassword = json.optString("connection_password"),
        customVkClientId = json.optString("custom_vk_client_id"),
        customVkClientSecret = json.optString("custom_vk_client_secret"),
        socksUsername = json.optString("socks_username"),
        socksPassword = json.optString("socks_password"),
        teamsStore = json.optString("teams_store"),
        teamsKey = json.optString("teams_key"),
        teamsRetryPending = json.optBoolean("teams_retry_pending", false),
    )
}
